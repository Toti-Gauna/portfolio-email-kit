using EcoTrack.Api.Domain;

namespace EcoTrack.Api.Features.Reports;

public record Finding(string Text, List<string> Citations);
public record ReportContent(string Summary, List<Finding> Findings, bool Insufficient = false, string? Notice = null);

public record RecordRef(string ManifestNumber, string Facility, string WasteType, string HazardClass, decimal QuantityKg, ManifestStatus Status, DateOnly Date, bool SlaBreached);
public record WasteStat(string WasteType, int Count, decimal QuantityKg);
public record ReportStats(int Count, decimal TotalKg, decimal HazardousKg, double HazardousShare, IReadOnlyList<WasteStat> ByWaste, int Rejected, int Pending, int SlaBreached);
public record ReportInput(string Period, string? FacilityName, ReportStats Stats, IReadOnlyList<RecordRef> Records);

/// <summary>Drafts a report from precomputed statistics and a closed set of source records. Implementations are untrusted: output is always validated.</summary>
public interface IReportAssistant
{
    string Name { get; }
    Task<ReportContent> GenerateAsync(ReportInput input, CancellationToken ct);
}

public class ReportGenerationException(string message, Exception? inner = null) : Exception(message, inner);

public class ReportOptions
{
    /// <summary>Below this many manifests the system refuses to write a narrative instead of guessing.</summary>
    public int MinRecords { get; set; } = 5;
    public int MaxRecordsForModel { get; set; } = 150;
}

public class AnthropicOptions
{
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "claude-sonnet-5-5";
    public string BaseUrl { get; set; } = "https://api.anthropic.com";
}
