using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using EcoTrack.Api.Auth;
using EcoTrack.Api.Data;
using EcoTrack.Api.Features.Reports;
using EcoTrack.Api.Infrastructure;
using EcoTrack.Api.Jobs;
using EcoTrack.Api.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

// --- Data: SQL Server in production, SQLite for the zero-setup demo and the integration tests ---
var provider = cfg["Database:Provider"] ?? "SqlServer";
builder.Services.AddDbContext<EcoTrackDbContext>(o =>
{
    var cs = cfg.GetConnectionString("Default") ?? throw new InvalidOperationException("ConnectionStrings:Default is required.");
    if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase)) o.UseSqlite(cs);
    else o.UseSqlServer(cs, sql => sql.EnableRetryOnFailure());
});

// --- Multi-tenancy + auth ---
builder.Services.AddHttpContextAccessor().AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();
builder.Services.AddTransient<IClaimsTransformation, TenantClaimsTransformation>();
builder.Services.AddEcoTrackAuth(cfg, builder.Environment);

// --- AI report assistant: Claude when a key is configured, rule-based otherwise ---
builder.Services.Configure<ReportOptions>(cfg.GetSection("Reports"));
builder.Services.Configure<AnthropicOptions>(cfg.GetSection("Anthropic"));
builder.Services.AddSingleton<TemplateReportAssistant>();
builder.Services.AddHttpClient<ClaudeReportAssistant>(c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddScoped<IReportAssistant>(sp => !string.IsNullOrWhiteSpace(cfg["Anthropic:ApiKey"])
    ? sp.GetRequiredService<ClaudeReportAssistant>() : sp.GetRequiredService<TemplateReportAssistant>());
builder.Services.AddScoped<ReportService>();

builder.Services.AddHostedService<SlaMonitorService>();

// --- API plumbing ---
builder.Services.AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails().AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(cfg.GetSection("Cors:Origins").Get<string[]>() ?? []).AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    static string Key(HttpContext c) => c.User.Identity?.IsAuthenticated == true ? $"u:{c.User.FindFirst("sub")?.Value}" : $"ip:{c.Connection.RemoteIpAddress}";
    FixedWindowRateLimiterOptions Win(int limit) => new() { PermitLimit = limit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 };
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c => RateLimitPartition.GetFixedWindowLimiter(Key(c), _ => Win(cfg.GetValue("RateLimit:PerMinute", 300))));
    o.AddPolicy("auth", c => RateLimitPartition.GetFixedWindowLimiter($"auth:{c.Connection.RemoteIpAddress}", _ => Win(cfg.GetValue("RateLimit:AuthPerMinute", 20))));
    o.AddPolicy("heavy", c => RateLimitPartition.GetFixedWindowLimiter($"heavy:{Key(c)}", _ => Win(cfg.GetValue("RateLimit:HeavyPerMinute", 10))));
});
builder.Services.AddEndpointsApiExplorer().AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo { Title = "EcoTrack API", Version = "v1" });
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" });
    o.AddSecurityRequirement(new OpenApiSecurityRequirement { [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = [] });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }
app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

// --- Database bootstrap ---
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<EcoTrackDbContext>();
    if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase)) await db.Database.EnsureCreatedAsync();
    else if (cfg.GetValue("Database:AutoMigrate", false)) await db.Database.MigrateAsync();
    if (cfg.GetValue("Seed:Demo", false)) await DemoSeeder.SeedAsync(db, DateOnly.FromDateTime(DateTime.UtcNow));
}

app.Run();

public sealed class DatabaseHealthCheck(EcoTrackDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
        => await db.Database.CanConnectAsync(ct) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Cannot reach the database.");
}

public partial class Program;
