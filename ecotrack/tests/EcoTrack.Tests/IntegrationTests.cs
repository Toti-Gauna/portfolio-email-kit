using System.Net;
using System.Net.Http.Json;
using EcoTrack.Api.Data;
using EcoTrack.Api.Domain;
using EcoTrack.Api.Features;
using EcoTrack.Api.Features.Dashboard;
using EcoTrack.Api.Features.Facilities;
using EcoTrack.Api.Features.Imports;
using EcoTrack.Api.Features.Manifests;
using EcoTrack.Api.Features.Reports;
using EcoTrack.Api.Jobs;
using EcoTrack.Api.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EcoTrack.Tests;

public class TenantIsolationTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Each_tenant_only_sees_its_own_manifests()
    {
        var verde = await (await (await f.ClientAs(ApiFactory.Verde, Roles.Viewer)).GetAsync("/api/manifests?pageSize=100")).Read<PagedResult<ManifestDto>>();
        var rio = await (await (await f.ClientAs(ApiFactory.Rio, Roles.Viewer)).GetAsync("/api/manifests?pageSize=100")).Read<PagedResult<ManifestDto>>();
        Assert.All(verde!.Items, m => Assert.StartsWith("VRD-", m.ManifestNumber));
        Assert.All(rio!.Items, m => Assert.StartsWith("RIO-", m.ManifestNumber));
        Assert.True(verde.Total > 0 && rio.Total > 0);
    }

    [Fact]
    public async Task A_record_id_from_another_tenant_is_simply_not_found()
    {
        var rioManifest = (await (await (await f.ClientAs(ApiFactory.Rio, Roles.Admin)).GetAsync("/api/manifests?pageSize=1")).Read<PagedResult<ManifestDto>>())!.Items[0];
        var verdeAdmin = await f.ClientAs(ApiFactory.Verde, Roles.Admin);
        Assert.Equal(HttpStatusCode.NotFound, (await verdeAdmin.GetAsync($"/api/manifests/{rioManifest.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await verdeAdmin.PostAsync($"/api/manifests/{rioManifest.Id}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await verdeAdmin.DeleteAsync($"/api/manifests/{rioManifest.Id}")).StatusCode);
    }

    [Fact]
    public async Task Cannot_attach_a_manifest_to_another_tenants_facility()
    {
        var rioFacility = (await (await (await f.ClientAs(ApiFactory.Rio, Roles.Viewer)).GetAsync("/api/facilities")).Read<List<FacilityDto>>())![0];
        var res = await (await f.ClientAs(ApiFactory.Verde, Roles.Manager)).PostJson("/api/manifests",
            new ManifestInput("ISO-1", rioFacility.Id, "Used oil", "Hazardous", 10, "Carrier", DateOnly.FromDateTime(DateTime.UtcNow)));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Dashboards_are_computed_per_tenant()
    {
        var verde = await (await (await f.ClientAs(ApiFactory.Verde, Roles.Viewer)).GetAsync("/api/dashboard?months=12")).Read<DashboardDto>();
        var rio = await (await (await f.ClientAs(ApiFactory.Rio, Roles.Viewer)).GetAsync("/api/dashboard?months=12")).Read<DashboardDto>();
        Assert.NotEqual(verde!.TotalKg, rio!.TotalKg);
        Assert.Equal(12, verde.ByMonth.Count);
        Assert.Equal(verde.TotalManifests, verde.ByStatus.Sum(s => s.Count));
    }

    [Fact]
    public async Task The_database_layer_blocks_cross_tenant_writes_even_if_a_controller_forgets_to_check()
    {
        var options = new DbContextOptionsBuilder<EcoTrackDbContext>().UseSqlite("DataSource=:memory:").Options;
        await using var db = new EcoTrackDbContext(options, new FixedTenantContext(ApiFactory.Verde));
        db.Database.OpenConnection(); await db.Database.EnsureCreatedAsync();
        db.Facilities.Add(new Facility { TenantId = ApiFactory.Rio, Code = "X", Name = "Foreign" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Without_a_tenant_nothing_is_visible()
    {
        var options = new DbContextOptionsBuilder<EcoTrackDbContext>().UseSqlite("DataSource=:memory:").Options;
        await using var db = new EcoTrackDbContext(options, new FixedTenantContext(null));
        db.Database.OpenConnection(); await db.Database.EnsureCreatedAsync();
        db.Facilities.Add(new Facility { TenantId = ApiFactory.Verde, Code = "A", Name = "A" }); await db.SaveChangesAsync();
        Assert.Empty(await db.Facilities.ToListAsync());
        Assert.Single(await db.Facilities.IgnoreQueryFilters().ToListAsync());
    }
}

public class AuthorizationTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private static ManifestInput NewManifest(Guid facility, string number) => new(number, facility, "Solvents", "Hazardous", 120.5m, "Eco Transportes SA", DateOnly.FromDateTime(DateTime.UtcNow));
    private static async Task<Guid> FirstFacility(HttpClient c) => (await (await c.GetAsync("/api/facilities")).Read<List<FacilityDto>>())![0].Id;

    [Theory, InlineData("/api/manifests"), InlineData("/api/dashboard"), InlineData("/api/facilities"), InlineData("/api/reports"), InlineData("/api/me"), InlineData("/api/imports")]
    public async Task Every_endpoint_requires_a_token(string url) => Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().GetAsync(url)).StatusCode);

    [Fact] public async Task A_forged_token_is_rejected() { var c = f.CreateClient(); c.DefaultRequestHeaders.Add("Authorization", "Bearer eyJhbGciOiJIUzI1NiJ9.eyJyb2xlcyI6WyJBZG1pbiJdfQ.AAAA"); Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/manifests")).StatusCode); }

    [Fact]
    public async Task Viewers_can_read_but_not_write()
    {
        var viewer = await f.ClientAs(ApiFactory.Verde, Roles.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/manifests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/manifests", NewManifest(await FirstFacility(viewer), "V-1"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/facilities", new FacilityInput("F", "Name", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync("/api/imports/manifests", new MultipartFormDataContent())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostJson("/api/reports/generate", new GenerateReportRequest(new(2026, 1, 1), new(2026, 12, 1), null))).StatusCode);
    }

    [Fact]
    public async Task Managers_can_write_but_only_admins_can_review_delete_and_approve_reports()
    {
        var manager = await f.ClientAs(ApiFactory.Verde, Roles.Manager);
        var created = await manager.PostJson("/api/manifests", NewManifest(await FirstFacility(manager), "MGR-1"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Read<ManifestDto>())!.Id;
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync($"/api/manifests/{id}/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsync($"/api/manifests/{id}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.DeleteAsync($"/api/manifests/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsync($"/api/reports/{Guid.NewGuid()}/approve", null)).StatusCode);
    }

    [Fact]
    public async Task Dev_tokens_reject_unknown_roles_and_tenants()
    {
        var c = f.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostJson("/api/dev/token", new { tenantId = ApiFactory.Verde, role = "Root" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostJson("/api/dev/token", new { tenantId = Guid.NewGuid(), role = "Admin" })).StatusCode);
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var res = await (await f.ClientAs(ApiFactory.Verde, Roles.Viewer)).GetAsync("/api/me");
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", res.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("default-src 'none'", res.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task Dev_sign_in_does_not_exist_when_running_in_entra_mode()
    {
        using var entra = new ApiFactory(new() { ["Auth:Mode"] = "Entra", ["Auth:Authority"] = "https://login.example.invalid/tenant/v2.0", ["Auth:Audience"] = "api://test" }, "Development");
        Assert.Equal(HttpStatusCode.NotFound, (await entra.CreateClient().GetAsync("/api/dev/tenants")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await entra.CreateClient().PostJson("/api/dev/token", new { tenantId = ApiFactory.Verde, role = "Admin" })).StatusCode);
    }

    [Fact]
    public void Dev_auth_mode_refuses_to_start_outside_development()
    {
        using var prod = new ApiFactory(new(), "Production");
        Assert.Throws<InvalidOperationException>(() => prod.CreateClient());
    }
}

public class ManifestWorkflowTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private static ManifestInput Input(Guid facility, string number, decimal qty = 100, int version = 0) => new(number, facility, "Batteries", "Universal", qty, "Recycla S.R.L.", DateOnly.FromDateTime(DateTime.UtcNow), version);
    private async Task<(HttpClient Admin, Guid Facility)> Admin() { var c = await f.ClientAs(ApiFactory.Verde, Roles.Admin); return (c, (await (await c.GetAsync("/api/facilities")).Read<List<FacilityDto>>())![0].Id); }

    [Fact]
    public async Task Draft_to_submitted_to_approved_and_the_audit_trail_records_it()
    {
        var (admin, facility) = await Admin();
        var m = (await (await admin.PostJson("/api/manifests", Input(facility, "FLOW-1"))).Read<ManifestDto>())!;
        Assert.Equal(ManifestStatus.Draft, m.Status);
        var submitted = (await (await admin.PostAsync($"/api/manifests/{m.Id}/submit", null)).Read<ManifestDto>())!;
        Assert.Equal(ManifestStatus.Submitted, submitted.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/manifests/{m.Id}/submit", null)).StatusCode); // cannot submit twice
        var approved = (await (await admin.PostJson($"/api/manifests/{m.Id}/approve", new ReviewRequest("Looks good"))).Read<ManifestDto>())!;
        Assert.Equal(ManifestStatus.Approved, approved.Status);
        var actions = await f.WithDb(db => db.AuditLog.IgnoreQueryFilters().Where(a => a.EntityId == m.Id.ToString()).OrderBy(a => a.At).Select(a => a.Action).ToListAsync());
        Assert.Equal(["manifest.created", "manifest.submitted", "manifest.approved"], actions.Where(a => a != "manifest.updated"));
    }

    [Fact]
    public async Task Rejection_needs_a_note_and_a_rejected_manifest_can_be_fixed_and_resubmitted()
    {
        var (admin, facility) = await Admin();
        var m = (await (await admin.PostJson("/api/manifests", Input(facility, "FLOW-2"))).Read<ManifestDto>())!;
        await admin.PostAsync($"/api/manifests/{m.Id}/submit", null);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJson($"/api/manifests/{m.Id}/reject", new ReviewRequest(" "))).StatusCode);
        var rejected = (await (await admin.PostJson($"/api/manifests/{m.Id}/reject", new ReviewRequest("Missing license"))).Read<ManifestDto>())!;
        Assert.Equal("Missing license", rejected.ReviewerNote);
        var fixedUp = (await (await admin.PutJson($"/api/manifests/{m.Id}", Input(facility, "FLOW-2", 150, rejected.Version))).Read<ManifestDto>())!;
        Assert.Equal(ManifestStatus.Draft, fixedUp.Status); Assert.Null(fixedUp.ReviewerNote);
    }

    [Fact]
    public async Task Stale_edits_are_refused_instead_of_silently_overwriting_a_colleague()
    {
        var (admin, facility) = await Admin();
        var m = (await (await admin.PostJson("/api/manifests", Input(facility, "FLOW-3"))).Read<ManifestDto>())!;
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson($"/api/manifests/{m.Id}", Input(facility, "FLOW-3", 200, m.Version))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutJson($"/api/manifests/{m.Id}", Input(facility, "FLOW-3", 300, m.Version))).StatusCode); // same, now outdated version
    }

    [Fact]
    public async Task Only_drafts_can_be_edited_or_deleted_and_numbers_stay_unique()
    {
        var (admin, facility) = await Admin();
        var a = (await (await admin.PostJson("/api/manifests", Input(facility, "FLOW-4"))).Read<ManifestDto>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostJson("/api/manifests", Input(facility, "FLOW-4"))).StatusCode);
        await admin.PostAsync($"/api/manifests/{a.Id}/submit", null);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutJson($"/api/manifests/{a.Id}", Input(facility, "FLOW-4", 5, a.Version + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/manifests/{a.Id}")).StatusCode);
        var d = (await (await admin.PostJson("/api/manifests", Input(facility, "FLOW-5"))).Read<ManifestDto>())!;
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/manifests/{d.Id}")).StatusCode);
    }

    [Fact]
    public async Task Invalid_input_is_a_400_with_the_reasons()
    {
        var (admin, facility) = await Admin();
        var res = await admin.PostJson("/api/manifests", new ManifestInput("bad number!", facility, "Plutonium", "Hazardous", -1, "", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30))));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.Contains("Quantity", body); Assert.Contains("Waste type", body); Assert.Contains("future", body);
    }

    [Fact]
    public async Task Listing_supports_filters_search_sorting_and_paging()
    {
        var (admin, _) = await Admin();
        var page1 = (await (await admin.GetAsync("/api/manifests?pageSize=10&sort=-quantity")).Read<PagedResult<ManifestDto>>())!;
        Assert.Equal(10, page1.Items.Count);
        Assert.Equal(page1.Items.OrderByDescending(i => i.QuantityKg).Select(i => i.Id), page1.Items.Select(i => i.Id));
        var page2 = (await (await admin.GetAsync("/api/manifests?pageSize=10&page=2&sort=-quantity")).Read<PagedResult<ManifestDto>>())!;
        Assert.Empty(page1.Items.Select(i => i.Id).Intersect(page2.Items.Select(i => i.Id)));
        var approved = (await (await admin.GetAsync("/api/manifests?status=Approved&pageSize=100")).Read<PagedResult<ManifestDto>>())!;
        Assert.All(approved.Items, i => Assert.Equal(ManifestStatus.Approved, i.Status));
        var search = (await (await admin.GetAsync($"/api/manifests?search={page1.Items[0].ManifestNumber}")).Read<PagedResult<ManifestDto>>())!;
        Assert.Contains(search.Items, i => i.Id == page1.Items[0].Id);
        Assert.Equal(100, (await (await admin.GetAsync("/api/manifests?pageSize=5000")).Read<PagedResult<ManifestDto>>())!.PageSize); // page size is capped
    }
}

public class ImportApiTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private const string Header = "manifest_number,facility_code,waste_type,hazard_class,quantity_kg,carrier,manifest_date\n";
    private static MultipartFormDataContent Csv(string content, string name = "data.csv") => new() { { new StringContent(content), "file", name } };
    private static async Task<int> Count(HttpClient c) => (await (await c.GetAsync("/api/manifests?pageSize=1&search=IMP-")).Read<PagedResult<ManifestDto>>())!.Total;
    private async Task<(HttpClient, string)> Manager() { var c = await f.ClientAs(ApiFactory.Verde, Roles.Manager); return (c, (await (await c.GetAsync("/api/facilities")).Read<List<FacilityDto>>())![0].Code); }

    [Fact]
    public async Task Dry_run_validates_without_touching_the_data_and_commit_loads_only_valid_rows()
    {
        var (c, code) = await Manager();
        var csv = Header + $"IMP-1,{code},Used oil,Hazardous,10.5,\"Eco, SA\",2026-12-01\nIMP-2,NOPE,Used oil,Hazardous,1,C,2026-12-01\nIMP-3,{code},Sludge,Hazardous,7,C,2026-12-02\n";
        var dry = (await (await c.PostAsync("/api/imports/manifests?dryRun=true", Csv(csv))).Read<ImportResultDto>())!;
        Assert.True(dry.DryRun); Assert.Equal(2, dry.ValidRows); Assert.Single(dry.Rejected); Assert.Equal(0, dry.ImportedRows);
        Assert.Equal(0, await Count(c));

        var commit = (await (await c.PostAsync("/api/imports/manifests?dryRun=false", Csv(csv))).Read<ImportResultDto>())!;
        Assert.Equal(2, commit.ImportedRows); Assert.Equal(2, await Count(c));
        var again = (await (await c.PostAsync("/api/imports/manifests?dryRun=false", Csv(csv))).Read<ImportResultDto>())!;
        Assert.Equal(0, again.ImportedRows); Assert.Equal(3, again.Rejected.Count); // idempotent: duplicates are reported, not inserted
        Assert.Equal(2, await Count(c));
        Assert.Equal(2, (await (await c.GetAsync("/api/imports")).Read<List<ImportBatchDto>>())!.Count(b => b.Mode == ImportMode.Committed));
    }

    [Fact]
    public async Task Imported_rows_belong_to_the_importing_tenant_only()
    {
        var (c, code) = await Manager();
        await c.PostAsync("/api/imports/manifests?dryRun=false", Csv(Header + $"IMP-ISO,{code},Used oil,Hazardous,10,C,2026-12-01\n"));
        var rio = await f.ClientAs(ApiFactory.Rio, Roles.Viewer);
        Assert.Equal(0, (await (await rio.GetAsync("/api/manifests?search=IMP-ISO")).Read<PagedResult<ManifestDto>>())!.Total);
    }

    [Theory, InlineData("data.txt", "x"), InlineData("data.csv", ""), InlineData("data.csv", "manifest_number,facility_code\nA,B"), InlineData("data.csv", "manifest_number,facility_code,waste_type,hazard_class,quantity_kg,carrier,manifest_date\n")]
    public async Task Bad_files_are_a_clear_400(string name, string content)
    {
        var (c, _) = await Manager();
        var res = await c.PostAsync("/api/imports/manifests", Csv(content, name));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact] public async Task The_template_downloads_as_csv() { var (c, _) = await Manager(); var res = await c.GetAsync("/api/imports/template"); Assert.Equal("text/csv", res.Content.Headers.ContentType!.MediaType); Assert.StartsWith("manifest_number", await res.Content.ReadAsStringAsync()); }
}

public class ReportApiTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private static GenerateReportRequest LastYear => new(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-365)), DateOnly.FromDateTime(DateTime.UtcNow), null);

    [Fact]
    public async Task A_generated_draft_cites_only_real_manifests_and_stays_a_draft_until_an_admin_approves_it()
    {
        var admin = await f.ClientAs(ApiFactory.Verde, Roles.Admin);
        var report = (await (await admin.PostJson("/api/reports/generate", LastYear)).Read<ReportDto>())!;
        Assert.Equal(ReportStatus.Draft, report.Status); Assert.False(report.Content.Insufficient); Assert.NotEmpty(report.Content.Findings);

        var real = (await (await admin.GetAsync("/api/manifests?pageSize=100&status=Approved")).Read<PagedResult<ManifestDto>>())!.Items.Select(i => i.ManifestNumber).ToHashSet();
        var all = await f.WithDb(db => db.Manifests.IgnoreQueryFilters().Where(m => m.TenantId == ApiFactory.Verde).Select(m => m.ManifestNumber).ToListAsync());
        Assert.All(report.Content.Findings.SelectMany(x => x.Citations), c => Assert.Contains(c, all));
        Assert.All(report.Content.Findings.SelectMany(x => x.Citations), c => Assert.StartsWith("VRD-", c));

        Assert.Contains("DRAFT", await (await admin.GetAsync($"/api/reports/{report.Id}/export")).Content.ReadAsStringAsync());
        var approved = (await (await admin.PostAsync($"/api/reports/{report.Id}/approve", null)).Read<ReportDto>())!;
        Assert.Equal(ReportStatus.Approved, approved.Status); Assert.NotNull(approved.ApprovedAt);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/reports/{report.Id}/approve", null)).StatusCode);
        Assert.Contains("Approved", await (await admin.GetAsync($"/api/reports/{report.Id}/export")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task With_too_little_evidence_the_system_refuses_instead_of_guessing()
    {
        var admin = await f.ClientAs(ApiFactory.Verde, Roles.Admin);
        var report = (await (await admin.PostJson("/api/reports/generate", new GenerateReportRequest(new(2001, 1, 1), new(2001, 1, 31), null))).Read<ReportDto>())!;
        Assert.True(report.Content.Insufficient); Assert.Equal("none", report.Generator); Assert.Empty(report.Content.Findings);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/reports/{report.Id}/approve", null)).StatusCode);
    }

    [Fact]
    public async Task Reports_are_private_to_their_tenant()
    {
        var report = (await (await (await f.ClientAs(ApiFactory.Verde, Roles.Admin)).PostJson("/api/reports/generate", LastYear)).Read<ReportDto>())!;
        var rio = await f.ClientAs(ApiFactory.Rio, Roles.Admin);
        Assert.Equal(HttpStatusCode.NotFound, (await rio.GetAsync($"/api/reports/{report.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await rio.PostAsync($"/api/reports/{report.Id}/approve", null)).StatusCode);
        Assert.DoesNotContain((await (await rio.GetAsync("/api/reports")).Read<List<ReportSummaryDto>>())!, r => r.Id == report.Id);
    }

    [Fact]
    public async Task Invalid_periods_are_rejected()
    {
        var admin = await f.ClientAs(ApiFactory.Verde, Roles.Admin);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJson("/api/reports/generate", new GenerateReportRequest(new(2026, 5, 1), new(2026, 4, 1), null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJson("/api/reports/generate", new GenerateReportRequest(new(2020, 1, 1), new(2026, 4, 1), null))).StatusCode);
    }

    private sealed class HallucinatingAssistant : IReportAssistant
    {
        public string Name => "hallucinator";
        public Task<ReportContent> GenerateAsync(ReportInput input, CancellationToken ct)
            => Task.FromResult(new ReportContent("Everything is fine.", [new("A fabricated violation was found.", ["FAKE-0001"]), new("Uncited claim.", [])]));
    }

    [Fact]
    public async Task When_the_model_invents_citations_the_draft_falls_back_to_the_rule_based_generator()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(b => b.ConfigureServices(s => s.AddScoped<IReportAssistant, HallucinatingAssistant>()));
        var res = await (await ClientFor(factory)).PostJson("/api/reports/generate", LastYear);
        var report = (await res!.Read<ReportDto>())!;
        Assert.Equal("template-fallback", report.Generator);
        Assert.Contains("did not pass validation", report.Content.Notice);
        Assert.DoesNotContain(report.Content.Findings, x => x.Citations.Contains("FAKE-0001"));
    }

    private static async Task<HttpClient> ClientFor(WebApplicationFactory<Program> factory)
    {
        var c = factory.CreateClient();
        var token = (await (await c.PostJson("/api/dev/token", new { tenantId = ApiFactory.Verde, role = "Admin" })).Read<EcoTrack.Api.Auth.DevTokenResponse>())!.AccessToken;
        c.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return c;
    }
}

public class SlaMonitorTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Flags_overdue_submissions_once_per_tenant_and_leaves_recent_ones_alone()
    {
        var now = DateTime.UtcNow;
        var (overdueId, recentId) = await f.WithDb(async db =>
        {
            var fac = await db.Facilities.IgnoreQueryFilters().FirstAsync(x => x.TenantId == ApiFactory.Rio);
            WasteManifest M(string n, int days) => new() { TenantId = ApiFactory.Rio, FacilityId = fac.Id, ManifestNumber = n, WasteType = "Sludge", HazardClass = "Hazardous", QuantityKg = 5, Carrier = "C", ManifestDate = DateOnly.FromDateTime(now), Status = ManifestStatus.Submitted, SubmittedAt = now.AddDays(-days) };
            var overdue = M("SLA-OLD", 10); var recent = M("SLA-NEW", 2);
            db.Manifests.AddRange(overdue, recent); await db.SaveChangesAsync();
            return (overdue.Id, recent.Id);
        });

        var flagged = await f.WithDb(db => SlaMonitor.RunOnceAsync(db, now, slaDays: 7));
        Assert.True(flagged >= 1);
        await f.WithDb(async db =>
        {
            Assert.NotNull((await db.Manifests.IgnoreQueryFilters().FirstAsync(m => m.Id == overdueId)).SlaBreachedAt);
            Assert.Null((await db.Manifests.IgnoreQueryFilters().FirstAsync(m => m.Id == recentId)).SlaBreachedAt);
            Assert.Equal(ApiFactory.Rio, (await db.AuditLog.IgnoreQueryFilters().SingleAsync(a => a.EntityId == overdueId.ToString() && a.Action == "manifest.sla_breached")).TenantId);
            return 0;
        });
        Assert.Equal(0, await f.WithDb(db => SlaMonitor.RunOnceAsync(db, now, slaDays: 7))); // idempotent

        var dash = (await (await (await f.ClientAs(ApiFactory.Rio, Roles.Viewer)).GetAsync("/api/dashboard")).Read<DashboardDto>())!;
        Assert.True(dash.SlaBreached >= 1);
        var verde = (await (await (await f.ClientAs(ApiFactory.Verde, Roles.Viewer)).GetAsync("/api/manifests?pageSize=100&search=SLA-")).Read<PagedResult<ManifestDto>>())!;
        Assert.Empty(verde.Items);
    }
}
