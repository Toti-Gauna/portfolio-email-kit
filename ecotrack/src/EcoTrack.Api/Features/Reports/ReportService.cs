using EcoTrack.Api.Data;
using EcoTrack.Api.Domain;
using EcoTrack.Api.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace EcoTrack.Api.Features.Reports;

public sealed class ReportService(EcoTrackDbContext db, ITenantContext user, IReportAssistant assistant, TemplateReportAssistant fallback,
    IOptions<ReportOptions> options, ILogger<ReportService> log)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ReportDraft> GenerateAsync(DateOnly start, DateOnly end, Guid? facilityId, CancellationToken ct)
    {
        var opt = options.Value;
        var q = db.Manifests.AsNoTracking().Where(m => m.ManifestDate >= start && m.ManifestDate <= end && m.Status != ManifestStatus.Draft);
        string? facilityName = null;
        if (facilityId is { } fid)
        {
            facilityName = await db.Facilities.AsNoTracking().Where(f => f.Id == fid).Select(f => f.Name).FirstOrDefaultAsync(ct)
                ?? throw new ReportGenerationException("Facility not found.");
            q = q.Where(m => m.FacilityId == fid);
        }

        var count = await q.CountAsync(ct);
        var period = $"{start:yyyy-MM-dd} and {end:yyyy-MM-dd}";
        ReportContent content;
        string generator;

        if (count < opt.MinRecords)
        {
            // Refusal threshold: too little evidence to write anything meaningful, so say so instead of guessing.
            content = new ReportContent("", [], true, $"Only {count} submitted manifests exist in this period; at least {opt.MinRecords} are needed to draft a report.");
            generator = "none";
        }
        else
        {
            var input = await BuildInputAsync(q, period, facilityName, count, opt, ct);
            var allowed = input.Records.Select(r => r.ManifestNumber).ToHashSet();
            (content, generator) = await GenerateValidatedAsync(input, allowed, ct);
        }

        var report = new ReportDraft
        {
            Title = $"Compliance summary {start:yyyy-MM-dd} to {end:yyyy-MM-dd}" + (facilityName is null ? "" : $" - {facilityName}"),
            PeriodStart = start, PeriodEnd = end, FacilityId = facilityId,
            ContentJson = JsonSerializer.Serialize(content, Json), Generator = generator, CreatedBy = user.UserId,
        };
        db.Reports.Add(report);
        db.Audit(user, "report.generated", nameof(ReportDraft), report.Id, $"{generator}, {count} manifests");
        await db.SaveChangesAsync(ct);
        return report;
    }

    private async Task<(ReportContent, string)> GenerateValidatedAsync(ReportInput input, HashSet<string> allowed, CancellationToken ct)
    {
        try
        {
            var raw = await assistant.GenerateAsync(input, ct);
            var (valid, issues) = ReportValidator.Validate(raw, allowed);
            if (valid is not null)
                return (issues.Count == 0 ? valid : valid with { Notice = $"{issues.Count} unsupported statement(s) were removed automatically." }, assistant.Name);
            log.LogWarning("Report from {Assistant} failed validation: {Issues}", assistant.Name, string.Join(" | ", issues));
        }
        catch (Exception e) when (e is ReportGenerationException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning(e, "Report generator {Assistant} failed, using template fallback", assistant.Name);
        }

        var safe = await fallback.GenerateAsync(input, ct);
        var (content, _) = ReportValidator.Validate(safe, allowed);
        return (content! with { Notice = "The AI draft did not pass validation, so a rule-based draft was used instead." }, $"{fallback.Name}-fallback");
    }

    private static async Task<ReportInput> BuildInputAsync(IQueryable<WasteManifest> q, string period, string? facilityName, int count, ReportOptions opt, CancellationToken ct)
    {
        var total = await q.SumAsync(m => (decimal?)m.QuantityKg, ct) ?? 0m;
        var haz = await q.Where(m => m.HazardClass != "NonHazardous").SumAsync(m => (decimal?)m.QuantityKg, ct) ?? 0m;
        var byWaste = await q.GroupBy(m => m.WasteType).Select(g => new WasteStat(g.Key, g.Count(), g.Sum(x => x.QuantityKg))).ToListAsync(ct);
        var rejected = await q.CountAsync(m => m.Status == ManifestStatus.Rejected, ct);
        var pending = await q.CountAsync(m => m.Status == ManifestStatus.Submitted, ct);
        var breached = await q.CountAsync(m => m.Status == ManifestStatus.Submitted && m.SlaBreachedAt != null, ct);

        IQueryable<RecordRef> Refs(IQueryable<WasteManifest> s) => s.Select(m => new RecordRef(m.ManifestNumber, m.Facility!.Name, m.WasteType, m.HazardClass, m.QuantityKg, m.Status, m.ManifestDate, m.SlaBreachedAt != null && m.Status == ManifestStatus.Submitted));
        var records = new Dictionary<string, RecordRef>();
        foreach (var r in await Refs(q.OrderByDescending(m => m.QuantityKg).Take(opt.MaxRecordsForModel)).ToListAsync(ct)) records[r.ManifestNumber] = r;
        foreach (var r in await Refs(q.Where(m => m.Status == ManifestStatus.Rejected).Take(30)).ToListAsync(ct)) records[r.ManifestNumber] = r;
        foreach (var r in await Refs(q.Where(m => m.Status == ManifestStatus.Submitted && m.SlaBreachedAt != null).Take(20)).ToListAsync(ct)) records[r.ManifestNumber] = r;

        var stats = new ReportStats(count, total, haz, total == 0 ? 0 : (double)(haz / total), byWaste, rejected, pending, breached);
        return new ReportInput(period, facilityName, stats, records.Values.OrderBy(r => r.ManifestNumber).ToList());
    }
}
