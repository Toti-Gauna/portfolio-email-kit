using EcoTrack.Api.Data;
using EcoTrack.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace EcoTrack.Api.Jobs;

public static class SlaMonitor
{
    /// <summary>
    /// Flags submitted manifests that have waited longer than the review deadline. Idempotent: a manifest is flagged once.
    /// Runs across all tenants, so it bypasses the tenant filter explicitly and writes each audit row with the owning tenant id.
    /// </summary>
    public static async Task<int> RunOnceAsync(EcoTrackDbContext db, DateTime nowUtc, int slaDays, CancellationToken ct = default)
    {
        var cutoff = nowUtc.AddDays(-slaDays);
        var overdue = await db.Manifests.IgnoreQueryFilters()
            .Where(m => m.Status == ManifestStatus.Submitted && m.SlaBreachedAt == null && m.SubmittedAt != null && m.SubmittedAt < cutoff)
            .ToListAsync(ct);
        foreach (var m in overdue)
        {
            m.SlaBreachedAt = nowUtc;
            db.AuditLog.Add(new AuditEntry { TenantId = m.TenantId, UserId = "system:sla-monitor", Action = "manifest.sla_breached", Entity = nameof(WasteManifest), EntityId = m.Id.ToString(), Details = m.ManifestNumber });
        }
        if (overdue.Count > 0) await db.SaveChangesAsync(ct);
        return overdue.Count;
    }
}

public sealed class SlaMonitorService(IServiceScopeFactory scopes, IConfiguration cfg, TimeProvider clock, ILogger<SlaMonitorService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (cfg.GetValue("Jobs:Enabled", true) == false) return;
        var interval = TimeSpan.FromMinutes(Math.Max(1, cfg.GetValue("Jobs:SlaIntervalMinutes", 15)));
        var slaDays = cfg.GetValue("Jobs:SlaDays", 7);
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var flagged = await SlaMonitor.RunOnceAsync(scope.ServiceProvider.GetRequiredService<EcoTrackDbContext>(), clock.GetUtcNow().UtcDateTime, slaDays, stop);
                if (flagged > 0) log.LogInformation("SLA monitor flagged {Count} manifests", flagged);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "SLA monitor run failed"); }
        } while (await WaitAsync(timer, stop));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer t, CancellationToken ct) { try { return await t.WaitForNextTickAsync(ct); } catch (OperationCanceledException) { return false; } }
}
