using System.Globalization;
using EcoTrack.Api.Domain;

namespace EcoTrack.Api.Features.Reports;

/// <summary>Deterministic generator: works without an API key and is the fallback when a model answer fails validation.</summary>
public sealed class TemplateReportAssistant : IReportAssistant
{
    public string Name => "template";
    private static string Kg(decimal v) => v.ToString("N0", CultureInfo.InvariantCulture) + " kg";

    public Task<ReportContent> GenerateAsync(ReportInput input, CancellationToken ct)
    {
        var s = input.Stats;
        var scope = input.FacilityName is null ? "all facilities" : input.FacilityName;
        var findings = new List<Finding>();

        var largest = input.Records.OrderByDescending(r => r.QuantityKg).Take(3).Select(r => r.ManifestNumber).ToList();
        findings.Add(new Finding($"{s.Count} manifests moved {Kg(s.TotalKg)} of waste in {scope} during the period. The three largest shipments are cited.", largest));

        var haz = input.Records.Where(r => r.HazardClass != "NonHazardous").OrderByDescending(r => r.QuantityKg).Take(5).Select(r => r.ManifestNumber).ToList();
        if (haz.Count > 0) findings.Add(new Finding($"Hazardous, universal or medical waste accounts for {Kg(s.HazardousKg)} ({s.HazardousShare:P0} of the total).", haz));

        if (s.ByWaste.Count > 0)
        {
            var top = s.ByWaste.OrderByDescending(w => w.QuantityKg).First();
            var cites = input.Records.Where(r => r.WasteType == top.WasteType).OrderByDescending(r => r.QuantityKg).Take(3).Select(r => r.ManifestNumber).ToList();
            if (cites.Count > 0) findings.Add(new Finding($"{top.WasteType} is the largest waste stream: {Kg(top.QuantityKg)} across {top.Count} manifests.", cites));
        }

        var rejected = input.Records.Where(r => r.Status == ManifestStatus.Rejected).Take(5).Select(r => r.ManifestNumber).ToList();
        if (rejected.Count > 0) findings.Add(new Finding($"{s.Rejected} manifests were rejected during review and need correction before they can be reported.", rejected));

        var breached = input.Records.Where(r => r.SlaBreached).Take(5).Select(r => r.ManifestNumber).ToList();
        if (breached.Count > 0) findings.Add(new Finding($"{s.SlaBreached} submitted manifests have waited beyond the review deadline.", breached));

        var summary = $"Between {input.Period}, {scope} registered {s.Count} manifests totalling {Kg(s.TotalKg)}. {s.Pending} are still awaiting review and {s.Rejected} were rejected. This draft was generated from the registered manifests only and must be reviewed and approved by a person.";
        return Task.FromResult(new ReportContent(summary, findings));
    }
}
