using EcoTrack.Api.Auth;
using EcoTrack.Api.Data;
using EcoTrack.Api.Domain;
using EcoTrack.Api.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcoTrack.Api.Features.Facilities;

public record FacilityDto(Guid Id, string Code, string Name, string? Address, bool Active);
public record FacilityInput(string? Code, string? Name, string? Address, bool Active = true);

[ApiController, Route("api/facilities")]
public class FacilitiesController(EcoTrackDbContext db, ITenantContext user) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<FacilityDto>> List(CancellationToken ct)
        => await db.Facilities.AsNoTracking().OrderBy(f => f.Code).Select(f => new FacilityDto(f.Id, f.Code, f.Name, f.Address, f.Active)).ToListAsync(ct);

    [HttpPost, Authorize(Policy = Policies.ManagerOrAbove)]
    public async Task<ActionResult<FacilityDto>> Create(FacilityInput i, CancellationToken ct)
    {
        if (Invalid(i) is { } problem) return ValidationProblem(problem);
        var code = i.Code!.Trim().ToUpperInvariant();
        if (await db.Facilities.AnyAsync(f => f.Code == code, ct)) return Conflict(new ProblemDetails { Title = "Duplicate facility code" });
        var f = new Facility { Code = code, Name = i.Name!.Trim(), Address = i.Address?.Trim(), Active = i.Active };
        db.Facilities.Add(f);
        db.Audit(user, "facility.created", nameof(Facility), f.Id, code);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(List), new FacilityDto(f.Id, f.Code, f.Name, f.Address, f.Active));
    }

    [HttpPut("{id:guid}"), Authorize(Policy = Policies.ManagerOrAbove)]
    public async Task<ActionResult<FacilityDto>> Update(Guid id, FacilityInput i, CancellationToken ct)
    {
        if (Invalid(i) is { } problem) return ValidationProblem(problem);
        var f = await db.Facilities.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (f is null) return NotFound();
        var code = i.Code!.Trim().ToUpperInvariant();
        if (await db.Facilities.AnyAsync(x => x.Code == code && x.Id != id, ct)) return Conflict(new ProblemDetails { Title = "Duplicate facility code" });
        f.Code = code; f.Name = i.Name!.Trim(); f.Address = i.Address?.Trim(); f.Active = i.Active;
        db.Audit(user, "facility.updated", nameof(Facility), f.Id, code);
        await db.SaveChangesAsync(ct);
        return new FacilityDto(f.Id, f.Code, f.Name, f.Address, f.Active);
    }

    private static ValidationProblemDetails? Invalid(FacilityInput i)
    {
        var e = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(i.Code) || i.Code.Trim().Length > 32) e["code"] = ["Code is required (max 32 characters)."];
        if (string.IsNullOrWhiteSpace(i.Name) || i.Name.Trim().Length > 200) e["name"] = ["Name is required (max 200 characters)."];
        if (i.Address is { Length: > 300 }) e["address"] = ["Address is too long (max 300 characters)."];
        return e.Count == 0 ? null : new ValidationProblemDetails(e);
    }
}
