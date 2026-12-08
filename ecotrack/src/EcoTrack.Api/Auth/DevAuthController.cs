using System.ComponentModel.DataAnnotations;
using EcoTrack.Api.Data;
using EcoTrack.Api.Domain;
using EcoTrack.Api.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EcoTrack.Api.Auth;

public record DevTokenRequest([Required] Guid TenantId, [Required] string Role, [StringLength(80)] string? Name);
public record DevTokenResponse(string AccessToken, DateTime ExpiresAt);

/// <summary>Local sign-in so the demo runs without an Entra tenant. Returns 404 unless Auth:Mode=Dev.</summary>
[ApiController, Route("api/dev"), AllowAnonymous, EnableRateLimiting("auth")]
public class DevAuthController(EcoTrackDbContext db, IConfiguration cfg) : ControllerBase
{
    private bool Enabled => cfg["Auth:Mode"] == "Dev";

    [HttpGet("tenants")]
    public async Task<IActionResult> Tenants(CancellationToken ct)
        => !Enabled ? NotFound() : Ok(await db.Tenants.AsNoTracking().OrderBy(t => t.Name).Select(t => new { t.Id, t.Name }).ToListAsync(ct));

    [HttpPost("token")]
    public async Task<IActionResult> Token(DevTokenRequest req, CancellationToken ct)
    {
        if (!Enabled) return NotFound();
        if (!Roles.All.Contains(req.Role)) return BadRequest(new ProblemDetails { Title = "Unknown role", Detail = $"Role must be one of {string.Join(", ", Roles.All)}." });
        if (!await db.Tenants.AnyAsync(t => t.Id == req.TenantId, ct)) return BadRequest(new ProblemDetails { Title = "Unknown tenant" });

        var name = string.IsNullOrWhiteSpace(req.Name) ? $"Demo {req.Role}" : req.Name.Trim();
        var expires = DateTime.UtcNow.AddHours(8);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = DevTokens.Issuer,
            Audience = DevTokens.Audience,
            Expires = expires,
            SigningCredentials = new SigningCredentials(DevTokens.Key(cfg), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = $"dev-{req.Role.ToLowerInvariant()}-{req.TenantId:N}",
                ["name"] = name,
                ["roles"] = new[] { req.Role },
                [EcoClaims.TenantId] = req.TenantId.ToString(),
            },
        });
        return Ok(new DevTokenResponse(token, expires));
    }
}
