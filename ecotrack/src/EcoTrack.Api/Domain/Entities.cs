namespace EcoTrack.Api.Domain;

/// <summary>Every row owned by a customer (tenant) implements this. A global EF filter enforces isolation.</summary>
public interface ITenantEntity { Guid TenantId { get; set; } }

public static class Roles
{
    public const string Viewer = "Viewer";
    public const string Manager = "Manager";
    public const string Admin = "Admin";
    public static readonly string[] All = [Viewer, Manager, Admin];
}

public enum ManifestStatus { Draft, Submitted, Approved, Rejected }
public enum ReportStatus { Draft, Approved }
public enum ImportMode { DryRun, Committed }

public static class WasteCatalog
{
    public static readonly string[] WasteTypes =
        ["Used oil", "Solvents", "Batteries", "Sludge", "Contaminated soil", "Electronic waste", "Medical waste", "Construction debris", "Paint and coatings", "Fluorescent lamps"];
    public static readonly string[] HazardClasses = ["NonHazardous", "Hazardous", "Universal", "Medical"];
}

public class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    /// <summary>Microsoft Entra directory id ("tid" claim) mapped to this tenant. Null for demo tenants.</summary>
    public string? ExternalTenantId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Facility : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public bool Active { get; set; } = true;
}

public class WasteManifest : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string ManifestNumber { get; set; } = "";
    public Guid FacilityId { get; set; }
    public Facility? Facility { get; set; }
    public string WasteType { get; set; } = "";
    public string HazardClass { get; set; } = "NonHazardous";
    public decimal QuantityKg { get; set; }
    public string Carrier { get; set; } = "";
    public DateOnly ManifestDate { get; set; }
    public ManifestStatus Status { get; set; } = ManifestStatus.Draft;
    public string? ReviewerNote { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? SlaBreachedAt { get; set; }
    /// <summary>Optimistic concurrency token, incremented on every update.</summary>
    public int Version { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class ImportBatch : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string FileName { get; set; } = "";
    public int TotalRows { get; set; }
    public int ImportedRows { get; set; }
    public int RejectedRows { get; set; }
    public ImportMode Mode { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ReportDraft : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Title { get; set; } = "";
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public Guid? FacilityId { get; set; }
    /// <summary>Serialized ReportContent (summary, findings with citations).</summary>
    public string ContentJson { get; set; } = "{}";
    public string Generator { get; set; } = "";
    public ReportStatus Status { get; set; } = ReportStatus.Draft;
    public string CreatedBy { get; set; } = "";
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuditEntry : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string UserId { get; set; } = "";
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string? Details { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}
