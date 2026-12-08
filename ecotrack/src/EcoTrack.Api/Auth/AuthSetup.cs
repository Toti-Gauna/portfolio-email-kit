using System.Text;
using EcoTrack.Api.Domain;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace EcoTrack.Api.Auth;

public static class Policies
{
    public const string ManagerOrAbove = "ManagerOrAbove";
    public const string AdminOnly = "AdminOnly";
}

public static class DevTokens
{
    public const string Issuer = "ecotrack-dev";
    public const string Audience = "ecotrack-api";
    public static SymmetricSecurityKey Key(IConfiguration cfg)
    {
        var secret = cfg["Auth:DevSigningKey"];
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32) throw new InvalidOperationException("Auth:DevSigningKey must be at least 32 characters in Dev auth mode.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
    }
}

public static class AuthSetup
{
    /// <summary>
    /// Auth:Mode = "Entra" validates Microsoft Entra ID (OpenID Connect) access tokens: roles come from the "roles" claim (app roles)
    /// and the tenant from the "tid" claim. Auth:Mode = "Dev" accepts locally issued tokens and is refused outside Development.
    /// </summary>
    public static IServiceCollection AddEcoTrackAuth(this IServiceCollection services, IConfiguration cfg, IHostEnvironment env)
    {
        var mode = cfg["Auth:Mode"] ?? "Entra";
        if (mode == "Dev" && !env.IsDevelopment() && cfg["Auth:AllowDevMode"] != "true")
            throw new InvalidOperationException("Auth:Mode=Dev is only allowed in the Development environment.");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false; // keep the raw claim names: roles, tid, oid, sub
            o.TokenValidationParameters.RoleClaimType = "roles";
            o.TokenValidationParameters.NameClaimType = "name";
            o.TokenValidationParameters.ClockSkew = TimeSpan.FromMinutes(1);
            if (mode == "Dev")
            {
                o.TokenValidationParameters.ValidIssuer = DevTokens.Issuer;
                o.TokenValidationParameters.ValidAudience = DevTokens.Audience;
                o.TokenValidationParameters.IssuerSigningKey = DevTokens.Key(cfg);
            }
            else
            {
                o.Authority = cfg["Auth:Authority"] ?? throw new InvalidOperationException("Auth:Authority is required (https://login.microsoftonline.com/<tenant>/v2.0).");
                o.Audience = cfg["Auth:Audience"] ?? throw new InvalidOperationException("Auth:Audience is required.");
            }
        });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(Policies.ManagerOrAbove, p => p.RequireRole(Roles.Manager, Roles.Admin))
            .AddPolicy(Policies.AdminOnly, p => p.RequireRole(Roles.Admin));
        return services;
    }
}
