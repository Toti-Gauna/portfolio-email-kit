using System.Security.Claims;
using EcoTrack.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EcoTrack.Api.Tenancy;

public interface ITenantContext
{
    Guid? TenantId { get; }
    string UserId { get; }
    string? Role { get; }
}

public static class EcoClaims
{
    public const string TenantId = "ecotrack_tid";
}

/// <summary>Reads the current tenant from the authenticated user's claims (no tenant => no data).</summary>
public sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User;
    public Guid? TenantId => Guid.TryParse(User?.FindFirstValue(EcoClaims.TenantId), out var id) ? id : null;
    public string UserId => User?.FindFirstValue("oid") ?? User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? User?.FindFirstValue("sub") ?? "anonymous";
    public string? Role => User?.IsInRole(Domain.Roles.Admin) == true ? Domain.Roles.Admin
        : User?.IsInRole(Domain.Roles.Manager) == true ? Domain.Roles.Manager
        : User?.IsInRole(Domain.Roles.Viewer) == true ? Domain.Roles.Viewer : null;
}

/// <summary>Used by background jobs and seeders, which run outside any HTTP request.</summary>
public sealed class FixedTenantContext(Guid? tenantId, string userId = "system") : ITenantContext
{
    public Guid? TenantId { get; } = tenantId;
    public string UserId { get; } = userId;
    public string? Role => null;
}

/// <summary>
/// Maps a Microsoft Entra directory ("tid" claim) to an internal tenant by looking it up once and caching it.
/// Dev tokens already carry the internal tenant id, so they pass straight through.
/// </summary>
public sealed class TenantClaimsTransformation(IServiceProvider services, IMemoryCache cache) : IClaimsTransformation
{
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true || principal.HasClaim(c => c.Type == EcoClaims.TenantId))
            return principal;
        var external = principal.FindFirstValue("tid");
        if (string.IsNullOrEmpty(external)) return principal;

        var tenantId = await cache.GetOrCreateAsync($"tenant:{external}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<EcoTrackDbContext>();
            return await db.Tenants.AsNoTracking().Where(t => t.ExternalTenantId == external).Select(t => (Guid?)t.Id).FirstOrDefaultAsync();
        });
        if (tenantId is null) return principal;

        var clone = principal.Clone();
        ((ClaimsIdentity)clone.Identity!).AddClaim(new Claim(EcoClaims.TenantId, tenantId.Value.ToString()));
        return clone;
    }
}
