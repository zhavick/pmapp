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
public class ReferencePluginE2ETests : IAsyncLifetime
{
    private const string AdminConnStr = "Host=localhost;Port=5432;Database=pmapp_dev;Username=postgres;Password=pmapp_dev_password";
    private const string AppConnStr = "Host=localhost;Port=5432;Database=pmapp_dev;Username=pmapp_app;Password=pmapp_app_password";

    private WebApplicationFactory<Program> _factory = null!;
    private string _superAdminEmail = "";

    public async Task InitializeAsync()
    {
        await DatabaseInitializer.InitializeAsync(AdminConnStr);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        _superAdminEmail = $"e2e-super-{suffix}@pmapp.io";

        await using (var conn = new NpgsqlConnection(AdminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "INSERT INTO users (id, email, password_hash, full_name, is_super_admin) VALUES (@id, @email, @hash, 'E2E Super Admin', true)",
                conn);
            cmd.Parameters.AddWithValue("id", Guid.NewGuid());
            cmd.Parameters.AddWithValue("email", _superAdminEmail);
            cmd.Parameters.AddWithValue("hash", PasswordHasher.Hash("Super123!"));
            await cmd.ExecuteNonQueryAsync();
        }

        var pluginDir = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "ReferencePlugin", "bin", "Debug", "net8.0"));

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Admin", AdminConnStr);
            b.UseSetting("ConnectionStrings:Default", AppConnStr);
            b.UseSetting("Plugins:Directory", pluginDir);
        });
    }

    public Task DisposeAsync()
    {
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task ReferencePlugin_TwoTenants_Isolated_ExpiredSoftLock_KillSwitch_And_Reject()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var superClient = _factory.CreateClient();
        var clientA = _factory.CreateClient();
        var clientB = _factory.CreateClient();

        // 1. Login Super Admin
        var saLogin = await superClient.PostAsJsonAsync("/api/v1/auth/login", new { email = _superAdminEmail, password = "Super123!" });
        var saAuth = await saLogin.Content.ReadFromJsonAsync<AuthRes>();
        superClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", saAuth!.AccessToken);

        // 2. Register Tenant A and Tenant B
        var regA = await clientA.PostAsJsonAsync("/api/v1/auth/register-tenant", new
        {
            companyName = $"E2E A {suffix}",
            fullName = "Admin A",
            email = $"e2ea-{suffix}@test.local",
            password = "Password123!"
        });
        var authA = await regA.Content.ReadFromJsonAsync<AuthRes>();
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authA!.AccessToken);

        var regB = await clientB.PostAsJsonAsync("/api/v1/auth/register-tenant", new
        {
            companyName = $"E2E B {suffix}",
            fullName = "Admin B",
            email = $"e2eb-{suffix}@test.local",
            password = "Password123!"
        });
        var authB = await regB.Content.ReadFromJsonAsync<AuthRes>();
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authB!.AccessToken);

        // 3. Grant & Approve 'ref' for both Tenant A and Tenant B via License Flow
        var entAId = await GenerateRedeemAndApproveAsync(superClient, clientA);
        var entBId = await GenerateRedeemAndApproveAsync(superClient, clientB);
        Assert.NotEqual(entAId, entBId);

        // 4. Both tenants create items in plugin_ref_items; verify PostgreSQL RLS isolates them
        await clientA.PostAsJsonAsync("/api/v1/p/ref/items", new { name = $"OnlyA-{suffix}" });
        await clientB.PostAsJsonAsync("/api/v1/p/ref/items", new { name = $"OnlyB-{suffix}" });

        var itemsA = await clientA.GetFromJsonAsync<List<RefItemDto>>("/api/v1/p/ref/items");
        var itemsB = await clientB.GetFromJsonAsync<List<RefItemDto>>("/api/v1/p/ref/items");
        Assert.Single(itemsA!);
        Assert.Equal($"OnlyA-{suffix}", itemsA![0].Name);
        Assert.Single(itemsB!);
        Assert.Equal($"OnlyB-{suffix}", itemsB![0].Name);

        // 5. Global Kill Switch blocks all tenants, then restores
        var killRes = await superClient.PatchAsJsonAsync("/api/v1/platform/plugins/ref/global-toggle", new { isGloballyEnabled = false });
        Assert.Equal(HttpStatusCode.OK, killRes.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await clientA.GetAsync("/api/v1/p/ref/items")).StatusCode);

        await superClient.PatchAsJsonAsync("/api/v1/platform/plugins/ref/global-toggle", new { isGloballyEnabled = true });
        Assert.Equal(HttpStatusCode.OK, (await clientA.GetAsync("/api/v1/p/ref/items")).StatusCode);

        // 6. Expired license soft-lock: set ExpiresAt in the past -> returns 403, data intact
        await using (var conn = new NpgsqlConnection(AdminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("UPDATE tenant_plugin_entitlements SET expires_at = now() - interval '1 day' WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("id", entBId);
            await cmd.ExecuteNonQueryAsync();
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await clientB.GetAsync("/api/v1/p/ref/items")).StatusCode);

        // 7. Reject flow requires reason
        var lic3 = await (await superClient.PostAsJsonAsync("/api/v1/platform/licenses/generate", new
        {
            pluginId = "ref",
            durationType = "OneMonth",
            invoiceAmount = 29m
        })).Content.ReadFromJsonAsync<LicRes>();

        var redeem3 = await (await clientB.PostAsJsonAsync("/api/v1/tenant/plugins/redeem", new { licenseKey = lic3!.LicenseKey }))
            .Content.ReadFromJsonAsync<RedeemRes>();

        var badReject = await superClient.PostAsJsonAsync($"/api/v1/platform/license-requests/{redeem3!.Entitlement.Id}/reject", new { reason = "" });
        Assert.Equal(HttpStatusCode.BadRequest, badReject.StatusCode);

        var okReject = await superClient.PostAsJsonAsync($"/api/v1/platform/license-requests/{redeem3.Entitlement.Id}/reject", new { reason = "Test rejection" });
        Assert.Equal(HttpStatusCode.OK, okReject.StatusCode);
    }

    private static async Task<Guid> GenerateRedeemAndApproveAsync(HttpClient superClient, HttpClient tenantClient)
    {
        var lic = await (await superClient.PostAsJsonAsync("/api/v1/platform/licenses/generate", new
        {
            pluginId = "ref",
            durationType = "OneYear",
            invoiceAmount = 99m
        })).Content.ReadFromJsonAsync<LicRes>();

        var redeem = await (await tenantClient.PostAsJsonAsync("/api/v1/tenant/plugins/redeem", new { licenseKey = lic!.LicenseKey }))
            .Content.ReadFromJsonAsync<RedeemRes>();

        var app = await superClient.PostAsync($"/api/v1/platform/license-requests/{redeem!.Entitlement.Id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, app.StatusCode);
        return redeem.Entitlement.Id;
    }

    private sealed record AuthRes(string AccessToken);
    private sealed record LicRes(Guid Id, string LicenseKey);
    private sealed record RedeemRes(EntDto Entitlement);
    private sealed record EntDto(Guid Id, string Status);
    private sealed record RefItemDto(Guid Id, Guid TenantId, string Name);
}
