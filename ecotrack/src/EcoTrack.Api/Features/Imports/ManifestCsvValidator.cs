using System.Globalization;
using EcoTrack.Api.Domain;
using EcoTrack.Api.Features.Manifests;

namespace EcoTrack.Api.Features.Imports;

public record RowError(int Row, string? ManifestNumber, IReadOnlyList<string> Errors);

public static class ManifestCsvValidator
{
    public static readonly string[] Columns = ["manifest_number", "facility_code", "waste_type", "hazard_class", "quantity_kg", "carrier", "manifest_date"];
    public const int MaxRows = 5000;

    public static string Template =>
        string.Join(',', Columns) + "\n" +
        "MAN-2026-0001,PLANT-01,Used oil,Hazardous,1250.5,Eco Transportes SA,2026-11-03\n" +
        "MAN-2026-0002,PLANT-01,Batteries,Universal,320,\"Recycla, S.R.L.\",2026-11-04\n";

    public static Dictionary<string, int> MapHeader(string[] header)
    {
        var map = header.Select((h, i) => (h.Trim().ToLowerInvariant(), i)).GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.First().i);
        var missing = Columns.Where(c => !map.ContainsKey(c)).ToList();
        if (missing.Count > 0) throw new CsvFormatException($"Missing required column(s): {string.Join(", ", missing)}. Expected: {string.Join(", ", Columns)}.");
        return map;
    }

    /// <summary>Validates every row independently so the user gets the full list of problems in one pass (dry run).</summary>
    public static (List<WasteManifest> Valid, List<RowError> Rejected) Validate(
        IReadOnlyList<(int Line, string[] Fields)> rows, Dictionary<string, int> col,
        IReadOnlyDictionary<string, Guid> facilitiesByCode, ISet<string> existingNumbers, DateOnly today)
    {
        var valid = new List<WasteManifest>();
        var rejected = new List<RowError>();
        var seenInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (line, f) in rows)
        {
            string Cell(string name) => col[name] < f.Length ? f[col[name]].Trim() : "";
            var number = Cell("manifest_number");
            var errors = new List<string>();

            if (f.Length > Columns.Length + 5) errors.Add("Too many columns in this row.");
            var facilityOk = facilitiesByCode.TryGetValue(Cell("facility_code").ToUpperInvariant(), out var facilityId);
            if (!facilityOk) errors.Add($"Unknown or inactive facility code '{Cell("facility_code")}'.");

            var qtyOk = decimal.TryParse(Cell("quantity_kg"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var qty);
            if (!qtyOk) errors.Add("Quantity must be a number using '.' as decimal separator.");
            var dateOk = DateOnly.TryParseExact(Cell("manifest_date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date);
            if (!dateOk) errors.Add("Date must use the format yyyy-MM-dd.");

            // Shared business rules; a value that failed to parse is replaced by a neutral one so it is not reported twice.
            errors.AddRange(ManifestRules.Validate(number, Cell("waste_type"), Cell("hazard_class"), qtyOk ? qty : 1, Cell("carrier"), dateOk ? date : today, today));

            if (!string.IsNullOrEmpty(number))
            {
                if (!seenInFile.Add(number)) errors.Add($"Manifest number '{number}' appears more than once in the file.");
                else if (existingNumbers.Contains(number)) errors.Add($"Manifest '{number}' already exists.");
            }

            if (errors.Count > 0) { rejected.Add(new RowError(line, string.IsNullOrEmpty(number) ? null : number, errors.Distinct().ToList())); continue; }
            valid.Add(new WasteManifest
            {
                ManifestNumber = number, FacilityId = facilityId, QuantityKg = qty, ManifestDate = date, Carrier = Cell("carrier"),
                WasteType = ManifestRules.Canonical(Cell("waste_type"), WasteCatalog.WasteTypes),
                HazardClass = ManifestRules.Canonical(Cell("hazard_class"), WasteCatalog.HazardClasses),
            });
        }
        return (valid, rejected);
    }
}
