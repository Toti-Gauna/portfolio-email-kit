using System.Text;
using EcoTrack.Api.Auth;
using EcoTrack.Api.Data;
using EcoTrack.Api.Domain;
using EcoTrack.Api.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace EcoTrack.Api.Features.Imports;

public record ImportResultDto(Guid? BatchId, string FileName, bool DryRun, int TotalRows, int ValidRows, int ImportedRows, IReadOnlyList<RowError> Rejected);
public record ImportBatchDto(Guid Id, string FileName, int TotalRows, int ImportedRows, int RejectedRows, ImportMode Mode, string CreatedBy, DateTime CreatedAt);

/// <summary>ETL: extract (CSV upload), transform/validate (row rules, lookups, duplicates), load (transactional insert). Dry run by default.</summary>
[ApiController, Route("api/imports"), Authorize(Policy = Policies.ManagerOrAbove)]
public class ImportsController(EcoTrackDbContext db, ITenantContext user, TimeProvider clock) : ControllerBase
{
    private const long MaxBytes = 2_000_000;

    [HttpGet("template")]
    public IActionResult Template() => File(Encoding.UTF8.GetBytes(ManifestCsvValidator.Template), "text/csv", "manifests-template.csv");

    [HttpGet]
    public async Task<IReadOnlyList<ImportBatchDto>> History(CancellationToken ct)
        => await db.ImportBatches.AsNoTracking().OrderByDescending(b => b.CreatedAt).Take(50)
            .Select(b => new ImportBatchDto(b.Id, b.FileName, b.TotalRows, b.ImportedRows, b.RejectedRows, b.Mode, b.CreatedBy, b.CreatedAt)).ToListAsync(ct);

    [HttpPost("manifests"), RequestSizeLimit(MaxBytes), EnableRateLimiting("heavy")]
    public async Task<ActionResult<ImportResultDto>> ImportManifests(IFormFile file, [FromQuery] bool dryRun = true, CancellationToken ct = default)
    {
        if (file is null || file.Length == 0) return Bad("Upload a CSV file.");
        if (file.Length > MaxBytes) return Bad("The file is larger than 2 MB.");
        if (!file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) return Bad("Only .csv files are accepted.");

        string text;
        using (var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8, true)) text = await reader.ReadToEndAsync(ct);

        List<(int Line, string[] Fields)> rows;
        Dictionary<string, int> col;
        try
        {
            var all = CsvParser.Parse(text);
            if (all.Count == 0) return Bad("The file is empty.");
            col = ManifestCsvValidator.MapHeader(all[0].Fields);
            rows = all.Skip(1).ToList();
        }
        catch (CsvFormatException e) { return Bad(e.Message); }
        if (rows.Count == 0) return Bad("The file has a header but no data rows.");
        if (rows.Count > ManifestCsvValidator.MaxRows) return Bad($"The file has more than {ManifestCsvValidator.MaxRows} rows. Split it and import in parts.");

        var facilities = await db.Facilities.AsNoTracking().Where(f => f.Active).ToDictionaryAsync(f => f.Code.ToUpper(), f => f.Id, ct);
        var numbers = rows.Select(r => col["manifest_number"] < r.Fields.Length ? r.Fields[col["manifest_number"]].Trim() : "").Where(n => n.Length > 0).Distinct().ToList();
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in numbers.Chunk(500))
            existing.UnionWith(await db.Manifests.AsNoTracking().Where(m => chunk.Contains(m.ManifestNumber)).Select(m => m.ManifestNumber).ToListAsync(ct));

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var (valid, rejected) = ManifestCsvValidator.Validate(rows, col, facilities, existing, today);
        var fileName = Path.GetFileName(file.FileName);

        var batch = new ImportBatch
        {
            FileName = fileName.Length > 260 ? fileName[..260] : fileName, TotalRows = rows.Count, RejectedRows = rejected.Count,
            ImportedRows = dryRun ? 0 : valid.Count, Mode = dryRun ? ImportMode.DryRun : ImportMode.Committed, CreatedBy = user.UserId,
        };
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.ImportBatches.Add(batch);
        if (!dryRun) db.Manifests.AddRange(valid);
        db.Audit(user, dryRun ? "import.dry_run" : "import.committed", nameof(ImportBatch), batch.Id, $"{valid.Count} valid, {rejected.Count} rejected");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new ImportResultDto(batch.Id, batch.FileName, dryRun, rows.Count, valid.Count, batch.ImportedRows, rejected.Take(200).ToList());
    }

    private BadRequestObjectResult Bad(string message) => new(new ProblemDetails { Title = "Invalid import file", Detail = message, Status = 400 });
}
