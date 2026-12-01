using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Core.Api.Infrastructure.Auth;
using Core.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace Core.IntegrationTests;

[Collection("Database")]
public class FinancePluginTests : IAsyncLifetime
{
    private const string AdminConnStr = "Host=localhost;Port=5432;Database=pmapp_dev;Username=postgres;Password=pmapp_dev_password";
    private const string AppConnStr = "Host=localhost;Port=5432;Database=pmapp_dev;Username=pmapp_app;Password=pmapp_app_password";

    private WebApplicationFactory<Program> _factory = null!;
    private string _superAdminEmail = "";

    public async Task InitializeAsync()
    {
        await DatabaseInitializer.InitializeAsync(AdminConnStr);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        _superAdminEmail = $"fin-super-{suffix}@pmapp.io";

        await using (var conn = new NpgsqlConnection(AdminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "INSERT INTO users (id, email, password_hash, full_name, is_super_admin) VALUES (@id, @email, @hash, 'Finance Super Admin', true)",
                conn);
            cmd.Parameters.AddWithValue("id", Guid.NewGuid());
            cmd.Parameters.AddWithValue("email", _superAdminEmail);
            cmd.Parameters.AddWithValue("hash", PasswordHasher.Hash("Super123!"));
            await cmd.ExecuteNonQueryAsync();
        }

        var financeDir = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "plugins", "pm-plugin-finance", "backend", "bin", "Debug", "net8.0"));
        Assert.True(Directory.Exists(financeDir), $"FinancePlugin output not found at {financeDir}");

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Admin", AdminConnStr);
            b.UseSetting("ConnectionStrings:Default", AppConnStr);
            b.UseSetting("Plugins:Directory", financeDir);
        });
    }

    public Task DisposeAsync()
    {
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Finance_Workflow_Estimate_To_Invoice_Payments_Expenses_And_RLS_Isolation()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var superClient = _factory.CreateClient();
        var clientA = _factory.CreateClient();
        var clientB = _factory.CreateClient();

        // 1. Login Super Admin & Register Tenants
        var saAuth = await (await superClient.PostAsJsonAsync("/api/v1/auth/login", new { email = _superAdminEmail, password = "Super123!" }))
            .Content.ReadFromJsonAsync<AuthRes>();
        superClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", saAuth!.AccessToken);

        var authA = await (await clientA.PostAsJsonAsync("/api/v1/auth/register-tenant", new
        {
            companyName = $"FinCo A {suffix}",
            fullName = "Fin A",
            email = $"fina-{suffix}@test.local",
            password = "Password123!"
        })).Content.ReadFromJsonAsync<AuthRes>();
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authA!.AccessToken);

        var authB = await (await clientB.PostAsJsonAsync("/api/v1/auth/register-tenant", new
        {
            companyName = $"FinCo B {suffix}",
            fullName = "Fin B",
            email = $"finb-{suffix}@test.local",
            password = "Password123!"
        })).Content.ReadFromJsonAsync<AuthRes>();
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authB!.AccessToken);

        // Tenant B without license -> 403 Forbidden
        Assert.Equal(HttpStatusCode.Forbidden, (await clientB.GetAsync("/api/v1/p/finance/summary")).StatusCode);

        // 2. License & Approve 'finance' for Tenant A
        var lic = await (await superClient.PostAsJsonAsync("/api/v1/platform/licenses/generate", new
        {
            pluginId = "finance",
            durationType = "OneYear",
            invoiceAmount = 199m
        })).Content.ReadFromJsonAsync<LicRes>();

        var redeem = await (await clientA.PostAsJsonAsync("/api/v1/tenant/plugins/redeem", new { licenseKey = lic!.LicenseKey }))
            .Content.ReadFromJsonAsync<RedeemRes>();
        await superClient.PostAsync($"/api/v1/platform/license-requests/{redeem!.Entitlement.Id}/approve", null);

        // 3. Create Tax (PPN 11%)
        var taxRes = await clientA.PostAsJsonAsync("/api/v1/p/finance/taxes", new { name = "PPN 11%", ratePercent = 11m });
        Assert.Equal(HttpStatusCode.Created, taxRes.StatusCode);

        // 4. Create Estimate (1,000,000 + 11% = 1,110,000) -> Accept -> Convert to Invoice
        var estRes = await clientA.PostAsJsonAsync("/api/v1/p/finance/estimates", new
        {
            taxRate = 11m,
            items = new[] { new { description = "Web Dev", quantity = 1m, unitPrice = 1_000_000m } }
        });
        Assert.Equal(HttpStatusCode.Created, estRes.StatusCode);
        var est = await estRes.Content.ReadFromJsonAsync<EstDto>();
        Assert.Equal(1_110_000m, est!.Total);

        await clientA.PatchAsJsonAsync($"/api/v1/p/finance/estimates/{est.Id}/status", new { status = "Accepted" });

        var convRes = await clientA.PostAsync($"/api/v1/p/finance/estimates/{est.Id}/convert-to-invoice", null);
        Assert.Equal(HttpStatusCode.Created, convRes.StatusCode);
        var inv = await convRes.Content.ReadFromJsonAsync<InvDto>();
        Assert.Equal(1_110_000m, inv!.TotalAmount);

        // 5. Partial Payment (500,000) -> PartiallyPaid; Remaining (610,000) -> Paid
        var pay1 = await (await clientA.PostAsJsonAsync($"/api/v1/p/finance/invoices/{inv.Id}/payments", new
        {
            amount = 500_000m,
            method = "BankTransfer"
        })).Content.ReadFromJsonAsync<PayDto>();
        Assert.Equal("PartiallyPaid", pay1!.Status);

        var pay2 = await (await clientA.PostAsJsonAsync($"/api/v1/p/finance/invoices/{inv.Id}/payments", new
        {
            amount = 610_000m,
            method = "QRIS"
        })).Content.ReadFromJsonAsync<PayDto>();
        Assert.Equal("Paid", pay2!.Status);

        // 6. Expense (300,000) -> Net Profit = 810,000
        var expRes = await clientA.PostAsJsonAsync("/api/v1/p/finance/expenses", new
        {
            category = "Cloud",
            title = "Server Hosting",
            amount = 300_000m
        });
        Assert.Equal(HttpStatusCode.Created, expRes.StatusCode);

        var summary = await clientA.GetFromJsonAsync<SummaryDto>("/api/v1/p/finance/summary");
        Assert.Equal(1_110_000m, summary!.TotalInvoiced);
        Assert.Equal(1_110_000m, summary.TotalCollected);
        Assert.Equal(300_000m, summary.TotalExpenses);
        Assert.Equal(810_000m, summary.NetProfit);

        // 7. Bundle served cleanly
        var bundleRes = await clientA.GetAsync("/plugins/finance/index.es.js");
        Assert.Equal(HttpStatusCode.OK, bundleRes.StatusCode);
    }

    private sealed record AuthRes(string AccessToken);
    private sealed record LicRes(Guid Id, string LicenseKey);
    private sealed record RedeemRes(EntDto Entitlement);
    private sealed record EntDto(Guid Id);
    private sealed record EstDto(Guid Id, decimal Total);
    private sealed record InvDto(Guid Id, decimal TotalAmount);
    private sealed record PayDto(string Status);
    private sealed record SummaryDto(decimal TotalInvoiced, decimal TotalCollected, decimal TotalExpenses, decimal NetProfit);
}
