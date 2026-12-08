using EcoTrack.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace EcoTrack.Api.Data;

/// <summary>Deterministic fictional data for two tenants, so the demo shows isolation, dashboards and the SLA job. No real companies.</summary>
public static class DemoSeeder
{
    public static readonly Guid VerdeTenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid RioTenantId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static async Task SeedAsync(EcoTrackDbContext db, DateOnly today, CancellationToken ct = default)
    {
        if (await db.Tenants.AnyAsync(ct)) return;
        db.Tenants.AddRange(new Tenant { Id = VerdeTenantId, Name = "Verde Servicios Ambientales" }, new Tenant { Id = RioTenantId, Name = "Rio Limpio Environmental" });
        await db.SaveChangesAsync(ct);

        await SeedTenantAsync(db, VerdeTenantId, "VRD", 42, today, [("PLANT-01", "Planta Rosario Norte", "Ruta 9 km 12"), ("PLANT-02", "Planta Pilar", "Parque Industrial Pilar"), ("DEPOT-01", "Depósito Córdoba", "Av. Circunvalación 1500")], ct);
        await SeedTenantAsync(db, RioTenantId, "RIO", 7, today, [("TX-01", "Houston Transfer Station", "1200 Industrial Blvd"), ("TX-02", "Dallas Recovery Center", "88 Commerce St")], ct);
    }

    private static async Task SeedTenantAsync(EcoTrackDbContext db, Guid tenantId, string prefix, int seed, DateOnly today, (string Code, string Name, string Address)[] sites, CancellationToken ct)
    {
        var rnd = new Random(seed);
        var facilities = sites.Select(s => new Facility { TenantId = tenantId, Code = s.Code, Name = s.Name, Address = s.Address }).ToList();
        db.Facilities.AddRange(facilities);

        string[] carriers = ["Eco Transportes SA", "Recycla S.R.L.", "Transporte Seguro", "GreenHaul Logistics", "Clean Route Co."];
        var weights = new Dictionary<string, double> { ["Used oil"] = 5, ["Solvents"] = 3, ["Batteries"] = 3, ["Sludge"] = 4, ["Contaminated soil"] = 2, ["Electronic waste"] = 2, ["Medical waste"] = 1, ["Construction debris"] = 5, ["Paint and coatings"] = 2, ["Fluorescent lamps"] = 1 };
        var hazard = new Dictionary<string, string> { ["Used oil"] = "Hazardous", ["Solvents"] = "Hazardous", ["Batteries"] = "Universal", ["Sludge"] = "Hazardous", ["Contaminated soil"] = "Hazardous", ["Electronic waste"] = "Universal", ["Medical waste"] = "Medical", ["Construction debris"] = "NonHazardous", ["Paint and coatings"] = "Hazardous", ["Fluorescent lamps"] = "Universal" };

        string Pick() { var r = rnd.NextDouble() * weights.Values.Sum(); foreach (var (k, w) in weights) { if ((r -= w) <= 0) return k; } return "Used oil"; }

        var now = DateTime.UtcNow;
        for (var i = 1; i <= 140; i++)
        {
            var waste = Pick();
            var daysAgo = rnd.Next(0, 270);
            var date = today.AddDays(-daysAgo);
            var roll = rnd.NextDouble();
            var status = daysAgo < 5 && roll < .5 ? ManifestStatus.Draft
                : roll < .72 ? ManifestStatus.Approved : roll < .85 ? ManifestStatus.Submitted : roll < .93 ? ManifestStatus.Rejected : ManifestStatus.Draft;
            var qty = waste == "Construction debris" || waste == "Contaminated soil" ? rnd.Next(2000, 18000) : rnd.Next(40, 2400) + Math.Round((decimal)rnd.NextDouble(), 1);
            db.Manifests.Add(new WasteManifest
            {
                TenantId = tenantId, ManifestNumber = $"{prefix}-{date:yyyy}-{i:0000}", FacilityId = facilities[rnd.Next(facilities.Count)].Id,
                WasteType = waste, HazardClass = hazard[waste], QuantityKg = qty, Carrier = carriers[rnd.Next(carriers.Length)], ManifestDate = date, Status = status,
                SubmittedAt = status == ManifestStatus.Draft ? null : now.AddDays(-Math.Min(daysAgo, status == ManifestStatus.Submitted ? rnd.Next(1, 20) : daysAgo)),
                ReviewerNote = status == ManifestStatus.Rejected ? "Carrier license number is missing. Please attach it and resubmit." : null,
                CreatedAt = now.AddDays(-daysAgo), UpdatedAt = now.AddDays(-daysAgo),
            });
        }
        await db.SaveChangesAsync(ct);
    }
}
