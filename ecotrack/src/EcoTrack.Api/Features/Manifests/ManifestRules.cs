using EcoTrack.Api.Domain;

namespace EcoTrack.Api.Features.Manifests;

public record ManifestInput(string? ManifestNumber, Guid FacilityId, string? WasteType, string? HazardClass, decimal QuantityKg, string? Carrier, DateOnly ManifestDate, int Version = 0);

/// <summary>Business validation shared by the JSON API and the CSV import so both enforce identical rules.</summary>
public static class ManifestRules
{
    public const decimal MaxQuantityKg = 1_000_000m;

    public static List<string> Validate(string? number, string? wasteType, string? hazardClass, decimal quantityKg, string? carrier, DateOnly date, DateOnly today)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(number)) errors.Add("Manifest number is required.");
        else if (number.Trim().Length > 40 || !number.Trim().All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '/')) errors.Add("Manifest number must be 1-40 characters: letters, digits, '-', '_' or '/'.");
        if (!WasteCatalog.WasteTypes.Contains(wasteType ?? "", StringComparer.OrdinalIgnoreCase)) errors.Add($"Waste type must be one of: {string.Join(", ", WasteCatalog.WasteTypes)}.");
        if (!WasteCatalog.HazardClasses.Contains(hazardClass ?? "", StringComparer.OrdinalIgnoreCase)) errors.Add($"Hazard class must be one of: {string.Join(", ", WasteCatalog.HazardClasses)}.");
        if (quantityKg <= 0 || quantityKg > MaxQuantityKg) errors.Add($"Quantity must be greater than 0 and at most {MaxQuantityKg:N0} kg.");
        if (string.IsNullOrWhiteSpace(carrier) || carrier.Trim().Length > 120) errors.Add("Carrier is required (max 120 characters).");
        if (date > today.AddDays(1)) errors.Add("Manifest date cannot be in the future.");
        if (date < new DateOnly(2000, 1, 1)) errors.Add("Manifest date is too old.");
        return errors;
    }

    public static string Canonical(string value, IEnumerable<string> catalog) => catalog.First(c => c.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase));
}
