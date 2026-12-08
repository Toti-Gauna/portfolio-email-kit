using EcoTrack.Api.Data;
using EcoTrack.Api.Domain;
using EcoTrack.Api.Tenancy;

namespace EcoTrack.Api.Features;

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public static class AuditExtensions
{
    public static void Audit(this EcoTrackDbContext db, ITenantContext user, string action, string entity, object id, string? details = null)
        => db.AuditLog.Add(new AuditEntry { UserId = user.UserId, Action = action, Entity = entity, EntityId = id.ToString() ?? "", Details = details is { Length: > 1000 } ? details[..1000] : details });
}
