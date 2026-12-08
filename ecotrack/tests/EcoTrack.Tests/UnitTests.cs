using EcoTrack.Api.Domain;
using EcoTrack.Api.Features.Imports;
using EcoTrack.Api.Features.Manifests;
using EcoTrack.Api.Features.Reports;
using Xunit;

namespace EcoTrack.Tests;

public class CsvParserTests
{
    [Fact]
    public void Parses_quoted_commas_escaped_quotes_and_multiline_fields()
    {
        var rows = CsvParser.Parse("a,b,c\r\n1,\"x, y\",\"he said \"\"hi\"\"\"\r\n2,\"line1\nline2\",z\r\n");
        Assert.Equal(3, rows.Count);
        Assert.Equal(["1", "x, y", "he said \"hi\""], rows[1].Fields);
        Assert.Equal("line1\nline2", rows[2].Fields[1]);
    }

    [Fact]
    public void Strips_bom_skips_blank_lines_and_reports_physical_line_numbers()
    {
        var rows = CsvParser.Parse("﻿h1,h2\n\nv1,v2\n\"a\nb\",c\nlast,row");
        Assert.Equal("h1", rows[0].Fields[0]);
        Assert.Equal([1, 3, 4, 6], rows.Select(r => r.Line));
    }

    [Fact] public void Unterminated_quote_is_rejected() => Assert.Throws<CsvFormatException>(() => CsvParser.Parse("a,b\n1,\"oops"));
    [Fact] public void Trims_unquoted_fields_but_keeps_quoted_whitespace() => Assert.Equal(["a", " b "], CsvParser.Parse("  a  ,\" b \"")[0].Fields);
}

public class ManifestRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static List<string> Check(string? number = "MAN-1", string? waste = "Used oil", string? hazard = "Hazardous", decimal qty = 10, string? carrier = "Carrier", DateOnly? date = null)
        => ManifestRules.Validate(number, waste, hazard, qty, carrier, date ?? Today, Today);

    [Fact] public void Valid_input_has_no_errors() => Assert.Empty(Check());
    [Fact] public void Waste_type_is_case_insensitive() => Assert.Empty(Check(waste: "used OIL"));
    [Theory, InlineData(0), InlineData(-5), InlineData(1_000_001)] public void Quantity_must_be_in_range(decimal q) => Assert.Contains(Check(qty: q), e => e.Contains("Quantity"));
    [Fact] public void Future_dates_are_rejected() => Assert.Contains(Check(date: Today.AddDays(5)), e => e.Contains("future"));
    [Fact] public void Tomorrow_is_tolerated_for_time_zone_differences() => Assert.Empty(Check(date: Today.AddDays(1)));
    [Theory, InlineData(""), InlineData("  "), InlineData("BAD NUMBER"), InlineData("DROP;TABLE")] public void Manifest_number_charset_is_enforced(string n) => Assert.Contains(Check(number: n), e => e.Contains("Manifest number"));
    [Fact] public void Unknown_waste_type_and_hazard_class_are_rejected() { var e = Check(waste: "Plutonium", hazard: "Spicy"); Assert.Equal(2, e.Count); }
}

public class ManifestCsvValidatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static readonly Guid Plant = Guid.NewGuid();
    private static readonly Dictionary<string, Guid> Facilities = new() { ["PLANT-01"] = Plant };
    private static readonly string[] Header = ManifestCsvValidator.Columns;

    private static (List<WasteManifest> Valid, List<RowError> Rejected) Run(string csv, params string[] existing)
    {
        var all = CsvParser.Parse(csv);
        return ManifestCsvValidator.Validate(all.Skip(1).ToList(), ManifestCsvValidator.MapHeader(all[0].Fields), Facilities, new HashSet<string>(existing), Today);
    }

    [Fact]
    public void Accepts_the_downloadable_template_when_facilities_exist()
    {
        var (valid, rejected) = Run(ManifestCsvValidator.Template);
        Assert.Equal(2, valid.Count); Assert.Empty(rejected);
        Assert.Equal("Recycla, S.R.L.", valid[1].Carrier);
        Assert.Equal(Plant, valid[0].FacilityId);
    }

    [Fact]
    public void Reports_every_problem_of_a_row_in_one_pass()
    {
        var (valid, rejected) = Run($"{string.Join(',', Header)}\nM-1,NOPE,Used oil,Hazardous,abc,Carrier,2026-13-45");
        Assert.Empty(valid);
        var err = Assert.Single(rejected);
        Assert.Equal(2, err.Row);
        Assert.Equal(3, err.Errors.Count);
    }

    [Fact]
    public void Detects_duplicates_inside_the_file_and_against_the_database()
    {
        var csv = $"{string.Join(',', Header)}\nM-1,PLANT-01,Sludge,Hazardous,5,C,2026-12-01\nM-1,PLANT-01,Sludge,Hazardous,5,C,2026-12-01\nM-2,PLANT-01,Sludge,Hazardous,5,C,2026-12-01";
        var (valid, rejected) = Run(csv, "M-2");
        Assert.Equal(["M-1"], valid.Select(v => v.ManifestNumber));
        Assert.Equal(2, rejected.Count);
        Assert.Contains(rejected, r => r.Errors.Any(e => e.Contains("more than once")));
        Assert.Contains(rejected, r => r.Errors.Any(e => e.Contains("already exists")));
    }

    [Fact] public void Columns_may_come_in_any_order_and_any_case() => Assert.Single(Run("Carrier,MANIFEST_DATE,quantity_kg,hazard_class,waste_type,facility_code,manifest_number\nC,2026-12-01,7,Hazardous,Solvents,plant-01,M-9").Valid);
    [Fact] public void Missing_columns_are_reported_by_name() => Assert.Contains("quantity_kg", Assert.Throws<CsvFormatException>(() => ManifestCsvValidator.MapHeader(["manifest_number", "facility_code"])).Message);
    [Fact] public void Decimal_comma_is_rejected_instead_of_silently_misread() => Assert.Single(Run($"{string.Join(',', Header)}\nM-1,PLANT-01,Sludge,Hazardous,\"1,5\",C,2026-12-01").Rejected);
}

public class ReportValidatorTests
{
    private static readonly HashSet<string> Allowed = ["M-1", "M-2", "M-3"];

    [Fact]
    public void Keeps_supported_findings_and_drops_hallucinated_or_uncited_ones()
    {
        var raw = new ReportContent("Summary", [
            new("Supported", ["M-1", "M-2"]),
            new("Cites a manifest that does not exist", ["M-999"]),
            new("No citations at all", []),
            new("Mixed: one real, one invented", ["M-1", "FAKE"]),
        ]);
        var (content, issues) = ReportValidator.Validate(raw, Allowed);
        Assert.Equal(["Supported"], content!.Findings.Select(f => f.Text));
        Assert.Equal(3, issues.Count);
    }

    [Fact] public void Rejects_a_report_when_nothing_survives() => Assert.Null(ReportValidator.Validate(new ReportContent("S", [new("x", ["NOPE"])]), Allowed).Content);
    [Fact] public void Rejects_a_report_without_summary() => Assert.Null(ReportValidator.Validate(new ReportContent(" ", [new("x", ["M-1"])]), Allowed).Content);
    [Fact] public void Caps_the_number_of_findings() => Assert.Equal(ReportValidator.MaxFindings, ReportValidator.Validate(new ReportContent("S", Enumerable.Range(0, 20).Select(i => new Finding($"f{i}", ["M-1"])).ToList()), Allowed).Content!.Findings.Count);

    [Fact]
    public void Parses_model_json_wrapped_in_a_markdown_fence()
    {
        var c = ClaudeReportAssistant.ParseModelJson("Here you go:\n```json\n{\"summary\":\"S\",\"findings\":[{\"text\":\"T\",\"citations\":[\"M-1\"]}]}\n```");
        Assert.Equal("S", c.Summary); Assert.Equal(["M-1"], c.Findings[0].Citations);
    }

    [Theory, InlineData("I cannot help with that."), InlineData("{not json}")]
    public void Garbage_model_output_is_an_error_not_a_report(string text) => Assert.ThrowsAny<Exception>(() => ClaudeReportAssistant.ParseModelJson(text));

    [Fact]
    public async Task Template_assistant_only_cites_manifests_it_was_given()
    {
        var recs = Enumerable.Range(1, 6).Select(i => new RecordRef($"M-{i}", "Plant", i % 2 == 0 ? "Used oil" : "Sludge", i % 2 == 0 ? "Hazardous" : "NonHazardous", i * 100, i == 6 ? ManifestStatus.Rejected : ManifestStatus.Approved, new DateOnly(2026, 12, 1), false)).ToList();
        var input = new ReportInput("a and b", null, new ReportStats(6, 2100, 1200, .57, [new("Used oil", 3, 1200)], 1, 0, 0), recs);
        var content = await new TemplateReportAssistant().GenerateAsync(input, default);
        var (valid, issues) = ReportValidator.Validate(content, recs.Select(r => r.ManifestNumber).ToHashSet());
        Assert.Empty(issues); Assert.NotEmpty(valid!.Findings);
    }
}
