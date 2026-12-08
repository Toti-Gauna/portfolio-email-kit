using EcoTrack.Api.Data;
using EcoTrack.Api.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcoTrack.Api.Features;

public record MeDto(string UserId, string? Name, string? Role, Guid? TenantId, string? TenantName);

[ApiController, Route("api/me")]
public class MeController(ITenantContext tenant, EcoTrackDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<MeDto>> Get(CancellationToken ct)
    {
        string? tenantName = tenant.TenantId is { } id ? await db.Tenants.AsNoTracking().Where(t => t.Id == id).Select(t => t.Name).FirstOrDefaultAsync(ct) : null;
        return new MeDto(tenant.UserId, User.FindFirst("name")?.Value, tenant.Role, tenant.TenantId, tenantName);
    }
}
