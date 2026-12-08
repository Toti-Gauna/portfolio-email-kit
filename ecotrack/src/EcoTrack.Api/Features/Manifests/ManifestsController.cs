using EcoTrack.Api.Auth;
using EcoTrack.Api.Data;
using EcoTrack.Api.Domain;
using EcoTrack.Api.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcoTrack.Api.Features.Manifests;

public record ManifestDto(Guid Id, string ManifestNumber, Guid FacilityId, string FacilityName, string WasteType, string HazardClass, decimal QuantityKg, string Carrier, DateOnly ManifestDate, ManifestStatus Status, string? ReviewerNote, bool SlaBreached, int Version, DateTime UpdatedAt);
public record ManifestQuery(ManifestStatus? Status, Guid? FacilityId, string? WasteType, DateOnly? From, DateOnly? To, string? Search, string? Sort, int Page = 1, int PageSize = 25);
public record ReviewRequest(string? Note);

[ApiController, Route("api/manifests")]
public class ManifestsController(EcoTrackDbContext db, ITenantContext user, TimeProvider clock) : ControllerBase
{
    private static IQueryable<ManifestDto> Project(IQueryable<WasteManifest> q) => q.Select(m => new ManifestDto(
        m.Id, m.ManifestNumber, m.FacilityId, m.Facility!.Name, m.WasteType, m.HazardClass, m.QuantityKg, m.Carrier, m.ManifestDate,
        m.Status, m.ReviewerNote, m.SlaBreachedAt != null && m.Status == ManifestStatus.Submitted, m.Version, m.UpdatedAt));

    [HttpGet]
    public async Task<ActionResult<PagedResult<ManifestDto>>> List([FromQuery] ManifestQuery q, CancellationToken ct)
    {
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, 100);
        var query = db.Manifests.AsNoTracking().AsQueryable();
        if (q.Status is { } s) query = query.Where(m => m.Status == s);
        if (q.FacilityId is { } f) query = query.Where(m => m.FacilityId == f);
        if (!string.IsNullOrWhiteSpace(q.WasteType)) query = query.Where(m => m.WasteType == q.WasteType);
        if (q.From is { } from) query = query.Where(m => m.ManifestDate >= from);
        if (q.To is { } to) query = query.Where(m => m.ManifestDate <= to);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim();
            query = query.Where(m => m.ManifestNumber.Contains(term) || m.Carrier.Contains(term));
        }
        var total = await query.CountAsync(ct);
        query = (q.Sort ?? "-date") switch
        {
            "date" => query.OrderBy(m => m.ManifestDate).ThenBy(m => m.ManifestNumber),
            "number" => query.OrderBy(m => m.ManifestNumber),
            "-number" => query.OrderByDescending(m => m.ManifestNumber),
            "quantity" => query.OrderBy(m => m.QuantityKg).ThenBy(m => m.ManifestNumber),
            "-quantity" => query.OrderByDescending(m => m.QuantityKg).ThenBy(m => m.ManifestNumber),
            _ => query.OrderByDescending(m => m.ManifestDate).ThenBy(m => m.ManifestNumber),
        };
        var items = await Project(query).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new PagedResult<ManifestDto>(items, total, page, size);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ManifestDto>> Get(Guid id, CancellationToken ct)
        => await Project(db.Manifests.AsNoTracking().Where(m => m.Id == id)).FirstOrDefaultAsync(ct) is { } dto ? dto : NotFound();

    [HttpPost, Authorize(Policy = Policies.ManagerOrAbove)]
    public async Task<ActionResult<ManifestDto>> Create(ManifestInput input, CancellationToken ct)
    {
        var errors = Validate(input);
        if (errors.Count > 0) return ValidationProblem(Problem(errors));
        var facility = await db.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == input.FacilityId && f.Active, ct);
        if (facility is null) return ValidationProblem(Problem(["Facility not found or inactive."]));
        var number = input.ManifestNumber!.Trim();
        if (await db.Manifests.AnyAsync(m => m.ManifestNumber == number, ct)) return Conflict(new ProblemDetails { Title = "Duplicate manifest number", Detail = $"Manifest {number} already exists." });

        var m = new WasteManifest
        {
            ManifestNumber = number, FacilityId = facility.Id,
            WasteType = ManifestRules.Canonical(input.WasteType!, WasteCatalog.WasteTypes), HazardClass = ManifestRules.Canonical(input.HazardClass!, WasteCatalog.HazardClasses),
            QuantityKg = input.QuantityKg, Carrier = input.Carrier!.Trim(), ManifestDate = input.ManifestDate,
        };
        db.Manifests.Add(m);
        db.Audit(user, "manifest.created", nameof(WasteManifest), m.Id, number);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = m.Id }, await Project(db.Manifests.AsNoTracking().Where(x => x.Id == m.Id)).FirstAsync(ct));
    }

    [HttpPut("{id:guid}"), Authorize(Policy = Policies.ManagerOrAbove)]
    public async Task<ActionResult<ManifestDto>> Update(Guid id, ManifestInput input, CancellationToken ct)
    {
        var errors = Validate(input);
        if (errors.Count > 0) return ValidationProblem(Problem(errors));
        var m = await db.Manifests.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null) return NotFound();
        if (m.Status is not (ManifestStatus.Draft or ManifestStatus.Rejected)) return Conflict(new ProblemDetails { Title = "Only draft or rejected manifests can be edited." });
        if (input.Version != m.Version) return Conflict(new ProblemDetails { Title = "The record was changed by someone else. Reload and try again." });
        if (!await db.Facilities.AnyAsync(f => f.Id == input.FacilityId && f.Active, ct)) return ValidationProblem(Problem(["Facility not found or inactive."]));
        var number = input.ManifestNumber!.Trim();
        if (await db.Manifests.AnyAsync(x => x.ManifestNumber == number && x.Id != id, ct)) return Conflict(new ProblemDetails { Title = "Duplicate manifest number" });

        db.Entry(m).Property(x => x.Version).OriginalValue = input.Version;
        m.ManifestNumber = number; m.FacilityId = input.FacilityId;
        m.WasteType = ManifestRules.Canonical(input.WasteType!, WasteCatalog.WasteTypes); m.HazardClass = ManifestRules.Canonical(input.HazardClass!, WasteCatalog.HazardClasses);
        m.QuantityKg = input.QuantityKg; m.Carrier = input.Carrier!.Trim(); m.ManifestDate = input.ManifestDate;
        if (m.Status == ManifestStatus.Rejected) { m.Status = ManifestStatus.Draft; m.ReviewerNote = null; }
        db.Audit(user, "manifest.updated", nameof(WasteManifest), m.Id, number);
        await db.SaveChangesAsync(ct);
        return await Project(db.Manifests.AsNoTracking().Where(x => x.Id == id)).FirstAsync(ct);
    }

    [HttpPost("{id:guid}/submit"), Authorize(Policy = Policies.ManagerOrAbove)]
    public Task<ActionResult<ManifestDto>> Submit(Guid id, CancellationToken ct) => Transition(id, ManifestStatus.Draft, ManifestStatus.Submitted, "manifest.submitted", null, ct);

    [HttpPost("{id:guid}/approve"), Authorize(Policy = Policies.AdminOnly)]
    public Task<ActionResult<ManifestDto>> Approve(Guid id, ReviewRequest? req, CancellationToken ct) => Transition(id, ManifestStatus.Submitted, ManifestStatus.Approved, "manifest.approved", req?.Note, ct);

    [HttpPost("{id:guid}/reject"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ManifestDto>> Reject(Guid id, ReviewRequest req, CancellationToken ct)
        => string.IsNullOrWhiteSpace(req.Note)
            ? ValidationProblem(Problem(["A note explaining the rejection is required."]))
            : await Transition(id, ManifestStatus.Submitted, ManifestStatus.Rejected, "manifest.rejected", req.Note, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var m = await db.Manifests.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null) return NotFound();
        if (m.Status != ManifestStatus.Draft) return Conflict(new ProblemDetails { Title = "Only draft manifests can be deleted." });
        db.Manifests.Remove(m);
        db.Audit(user, "manifest.deleted", nameof(WasteManifest), id, m.ManifestNumber);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<ActionResult<ManifestDto>> Transition(Guid id, ManifestStatus from, ManifestStatus to, string action, string? note, CancellationToken ct)
    {
        var m = await db.Manifests.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null) return NotFound();
        if (m.Status != from) return Conflict(new ProblemDetails { Title = $"Manifest must be {from} to become {to}.", Detail = $"Current status: {m.Status}." });
        m.Status = to;
        m.ReviewerNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(500, note.Trim().Length)];
        if (to == ManifestStatus.Submitted) { m.SubmittedAt = clock.GetUtcNow().UtcDateTime; m.SlaBreachedAt = null; }
        db.Audit(user, action, nameof(WasteManifest), m.Id, m.ReviewerNote is null ? m.ManifestNumber : $"{m.ManifestNumber}: {m.ReviewerNote}");
        await db.SaveChangesAsync(ct);
        return await Project(db.Manifests.AsNoTracking().Where(x => x.Id == id)).FirstAsync(ct);
    }

    private List<string> Validate(ManifestInput i) => ManifestRules.Validate(i.ManifestNumber, i.WasteType, i.HazardClass, i.QuantityKg, i.Carrier, i.ManifestDate, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));

    private static ValidationProblemDetails Problem(IEnumerable<string> errors) => new(new Dictionary<string, string[]> { ["manifest"] = errors.ToArray() });
}
