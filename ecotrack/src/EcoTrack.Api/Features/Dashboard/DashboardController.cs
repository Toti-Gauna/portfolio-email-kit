using EcoTrack.Api.Data;
using EcoTrack.Api.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcoTrack.Api.Features.Dashboard;

public record StatusCount(ManifestStatus Status, int Count, decimal QuantityKg);
public record WasteTotal(string WasteType, int Count, decimal QuantityKg);
public record MonthTotal(string Month, int Count, decimal QuantityKg);
public record FacilityTotal(string Facility, int Count, decimal QuantityKg);
public record DashboardDto(int Months, int TotalManifests, decimal TotalKg, decimal HazardousKg, double HazardousShare, int SlaBreached,
    IReadOnlyList<StatusCount> ByStatus, IReadOnlyList<WasteTotal> ByWasteType, IReadOnlyList<MonthTotal> ByMonth, IReadOnlyList<FacilityTotal> TopFacilities);

[ApiController, Route("api/dashboard")]
public class DashboardController(EcoTrackDbContext db, TimeProvider clock) : ControllerBase
{
    /// <summary>All aggregation happens in SQL (GROUP BY) over the tenant's date range; no rows are pulled into memory.</summary>
    [HttpGet]
    public async Task<ActionResult<DashboardDto>> Get([FromQuery] int months = 6, CancellationToken ct = default)
    {
        months = Math.Clamp(months, 1, 24);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var start = new DateOnly(today.Year, today.Month, 1).AddMonths(-(months - 1));
        var scope = db.Manifests.AsNoTracking().Where(m => m.ManifestDate >= start);

        var byStatus = await scope.GroupBy(m => m.Status).Select(g => new StatusCount(g.Key, g.Count(), g.Sum(x => x.QuantityKg))).ToListAsync(ct);
        var byWaste = await scope.GroupBy(m => m.WasteType).Select(g => new WasteTotal(g.Key, g.Count(), g.Sum(x => x.QuantityKg))).ToListAsync(ct);
        var rawMonths = await scope.GroupBy(m => new { m.ManifestDate.Year, m.ManifestDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count(), Kg = g.Sum(x => x.QuantityKg) }).ToListAsync(ct);
        var topFacilities = await scope.GroupBy(m => m.Facility!.Name).Select(g => new FacilityTotal(g.Key, g.Count(), g.Sum(x => x.QuantityKg))).ToListAsync(ct);
        var hazardousKg = await scope.Where(m => m.HazardClass != "NonHazardous").SumAsync(m => (decimal?)m.QuantityKg, ct) ?? 0m;
        var breached = await db.Manifests.CountAsync(m => m.Status == ManifestStatus.Submitted && m.SlaBreachedAt != null, ct);

        var totalKg = byStatus.Sum(s => s.QuantityKg);
        var monthRows = Enumerable.Range(0, months).Select(i => start.AddMonths(i)).Select(d =>
        {
            var hit = rawMonths.FirstOrDefault(r => r.Year == d.Year && r.Month == d.Month);
            return new MonthTotal($"{d.Year}-{d.Month:00}", hit?.Count ?? 0, hit?.Kg ?? 0m);
        }).ToList();

        return new DashboardDto(months, byStatus.Sum(s => s.Count), totalKg, hazardousKg, totalKg == 0 ? 0 : (double)(hazardousKg / totalKg), breached,
            byStatus.OrderBy(s => s.Status).ToList(), byWaste.OrderByDescending(w => w.QuantityKg).Take(8).ToList(), monthRows,
            topFacilities.OrderByDescending(f => f.QuantityKg).Take(5).ToList());
    }
}
