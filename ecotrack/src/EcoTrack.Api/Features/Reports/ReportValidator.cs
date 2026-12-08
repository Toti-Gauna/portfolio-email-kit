namespace EcoTrack.Api.Features.Reports;

/// <summary>
/// The guardrail between any generator (rules or LLM) and a human reader: every finding must cite at least one
/// manifest that really is in the source set. Unsupported findings are dropped; an empty result is rejected.
/// </summary>
public static class ReportValidator
{
    public const int MaxFindings = 8, MaxTextLength = 600, MaxSummaryLength = 1200;

    public static (ReportContent? Content, List<string> Issues) Validate(ReportContent? raw, ISet<string> allowedManifests)
    {
        var issues = new List<string>();
        if (raw is null || string.IsNullOrWhiteSpace(raw.Summary)) { issues.Add("The report has no summary."); return (null, issues); }

        var kept = new List<Finding>();
        foreach (var f in raw.Findings ?? [])
        {
            var text = f.Text?.Trim() ?? "";
            var cites = (f.Citations ?? []).Select(c => c.Trim()).Where(c => c.Length > 0).Distinct().ToList();
            if (text.Length == 0) { issues.Add("A finding was empty."); continue; }
            if (cites.Count == 0) { issues.Add($"Dropped a finding without citations: \"{Trim(text)}\""); continue; }
            var unknown = cites.Where(c => !allowedManifests.Contains(c)).ToList();
            if (unknown.Count > 0) { issues.Add($"Dropped a finding citing unknown manifests ({string.Join(", ", unknown)})."); continue; }
            kept.Add(new Finding(text.Length > MaxTextLength ? text[..MaxTextLength] : text, cites));
            if (kept.Count == MaxFindings) break;
        }
        if (kept.Count == 0) { issues.Add("No finding survived validation."); return (null, issues); }

        var summary = raw.Summary.Trim();
        return (new ReportContent(summary.Length > MaxSummaryLength ? summary[..MaxSummaryLength] : summary, kept), issues);
    }

    private static string Trim(string s) => s.Length > 80 ? s[..80] + "..." : s;
}
