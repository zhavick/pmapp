using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Core.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Core.IntegrationTests;

[Collection("Database")]
public class HardeningTests : IAsyncLifetime
{
    private const string AdminConnStr = "Host=localhost;Port=5432;Database=pmapp_dev;Username=postgres;Password=pmapp_dev_password";
    private const string AppConnStr = "Host=localhost;Port=5432;Database=pmapp_dev;Username=pmapp_app;Password=pmapp_app_password";

    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await DatabaseInitializer.InitializeAsync(AdminConnStr);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Admin", AdminConnStr);
            b.UseSetting("ConnectionStrings:Default", AppConnStr);
        });
    }

    public Task DisposeAsync()
    {
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Health_Returns_SecurityHeaders_And_DbConnected()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/api/v1/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").FirstOrDefault());
        Assert.Equal("DENY", res.Headers.GetValues("X-Frame-Options").FirstOrDefault());
    }

    [Fact]
    public async Task Unauthenticated_And_CrossTenant_DirectId_Requests_Are_Blocked()
    {
        var anon = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/clients")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/tenant/plugins")).StatusCode);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var clientA = _factory.CreateClient();
        var clientB = _factory.CreateClient();

        var regA = await (await clientA.PostAsJsonAsync("/api/v1/auth/register-tenant", new
        {
            companyName = $"SecA {suffix}",
            fullName = "Sec A",
            email = $"seca-{suffix}@test.local",
            password = "Password123!"
        })).Content.ReadFromJsonAsync<AuthRes>();

        var regB = await (await clientB.PostAsJsonAsync("/api/v1/auth/register-tenant", new
        {
            companyName = $"SecB {suffix}",
            fullName = "Sec B",
            email = $"secb-{suffix}@test.local",
            password = "Password123!"
        })).Content.ReadFromJsonAsync<AuthRes>();

        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", regA!.AccessToken);
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", regB!.AccessToken);

        var cRes = await (await clientA.PostAsJsonAsync("/api/v1/clients", new { companyName = "A Secret Client" }))
            .Content.ReadFromJsonAsync<IdDto>();
        var pRes = await (await clientA.PostAsJsonAsync("/api/v1/projects", new { title = "A Secret Project" }))
            .Content.ReadFromJsonAsync<IdDto>();

        // Tenant B attempting to access Tenant A's client or project by direct ID must get 404 NotFound
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/clients/{cRes!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/projects/{pRes!.Id}")).StatusCode);
    }

    private sealed record AuthRes(string AccessToken);
    private sealed record IdDto(Guid Id);
}
