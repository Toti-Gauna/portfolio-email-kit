using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EcoTrack.Api.Data;
using EcoTrack.Api.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace EcoTrack.Tests;

/// <summary>Boots the real API in-process on a throwaway in-memory SQLite database with the demo tenants seeded.</summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public static readonly Guid Verde = DemoSeeder.VerdeTenantId;
    public static readonly Guid Rio = DemoSeeder.RioTenantId;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly SqliteConnection keepAlive;
    private readonly string connectionString = $"DataSource=file:eco{Guid.NewGuid():N}?mode=memory&cache=shared";
    private readonly Dictionary<string, string> extra;
    private readonly string environment;

    public ApiFactory() : this(new(), "Development") { }
    internal ApiFactory(Dictionary<string, string> extra, string environment)
    {
        this.extra = extra; this.environment = environment;
        keepAlive = new SqliteConnection(connectionString); keepAlive.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder b)
    {
        b.UseEnvironment(environment);
        var settings = new Dictionary<string, string>
        {
            ["Database:Provider"] = "Sqlite", ["ConnectionStrings:Default"] = connectionString,
            ["Auth:Mode"] = "Dev", ["Auth:DevSigningKey"] = "test-signing-key-test-signing-key-123456",
            ["Seed:Demo"] = "true", ["Jobs:Enabled"] = "false",
            ["RateLimit:PerMinute"] = "100000", ["RateLimit:AuthPerMinute"] = "100000", ["RateLimit:HeavyPerMinute"] = "100000",
        };
        foreach (var (k, v) in extra) settings[k] = v;
        foreach (var (k, v) in settings) b.UseSetting(k, v);
    }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) keepAlive.Dispose(); }

    public async Task<HttpClient> ClientAs(Guid tenant, string role)
    {
        var client = CreateClient();
        var res = await client.PostAsJsonAsync("/api/dev/token", new { tenantId = tenant, role }, Json);
        res.EnsureSuccessStatusCode();
        var token = (await res.Content.ReadFromJsonAsync<DevTokenResponse>(Json))!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async Task<T> WithDb<T>(Func<EcoTrackDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<EcoTrackDbContext>());
    }
}

public static class HttpExtensions
{
    public static Task<T?> Read<T>(this HttpResponseMessage r) => r.Content.ReadFromJsonAsync<T>(ApiFactory.Json);
    public static Task<HttpResponseMessage> PostJson(this HttpClient c, string url, object body) => c.PostAsJsonAsync(url, body, ApiFactory.Json);
    public static Task<HttpResponseMessage> PutJson(this HttpClient c, string url, object body) => c.PutAsJsonAsync(url, body, ApiFactory.Json);
}
