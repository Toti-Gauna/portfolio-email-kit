using System.Linq.Expressions;
using System.Reflection;
using EcoTrack.Api.Domain;
using EcoTrack.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace EcoTrack.Api.Data;

public class EcoTrackDbContext(DbContextOptions<EcoTrackDbContext> options, ITenantContext tenant) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Facility> Facilities => Set<Facility>();
    public DbSet<WasteManifest> Manifests => Set<WasteManifest>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ReportDraft> Reports => Set<ReportDraft>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    /// <summary>Evaluated per query by EF, so each request filters by its own tenant.</summary>
    public Guid CurrentTenantId => tenant.TenantId ?? Guid.Empty;

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Tenant>(e => { e.Property(x => x.Name).HasMaxLength(200); e.Property(x => x.ExternalTenantId).HasMaxLength(64); e.HasIndex(x => x.ExternalTenantId).IsUnique(); });

        b.Entity<Facility>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(32).IsRequired();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Address).HasMaxLength(300);
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        b.Entity<WasteManifest>(e =>
        {
            e.Property(x => x.ManifestNumber).HasMaxLength(40).IsRequired();
            e.Property(x => x.WasteType).HasMaxLength(60).IsRequired();
            e.Property(x => x.HazardClass).HasMaxLength(20).IsRequired();
            e.Property(x => x.Carrier).HasMaxLength(120).IsRequired();
            e.Property(x => x.ReviewerNote).HasMaxLength(500);
            e.Property(x => x.QuantityKg).HasPrecision(18, 3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne(x => x.Facility).WithMany().HasForeignKey(x => x.FacilityId).OnDelete(DeleteBehavior.Restrict);
            // Business key: unique per tenant.
            e.HasIndex(x => new { x.TenantId, x.ManifestNumber }).IsUnique();
            // Serves the list screen (filter by status, newest first) and the dashboard month/status aggregations.
            e.HasIndex(x => new { x.TenantId, x.Status, x.ManifestDate });
            e.HasIndex(x => new { x.TenantId, x.FacilityId, x.ManifestDate });
        });

        b.Entity<ImportBatch>(e => { e.Property(x => x.FileName).HasMaxLength(260); e.Property(x => x.CreatedBy).HasMaxLength(100); e.Property(x => x.Mode).HasConversion<string>().HasMaxLength(16); e.HasIndex(x => new { x.TenantId, x.CreatedAt }); });

        b.Entity<ReportDraft>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Generator).HasMaxLength(80);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.CreatedBy).HasMaxLength(100);
            e.Property(x => x.ApprovedBy).HasMaxLength(100);
            e.HasIndex(x => new { x.TenantId, x.CreatedAt });
        });

        b.Entity<AuditEntry>(e =>
        {
            e.Property(x => x.UserId).HasMaxLength(100); e.Property(x => x.Action).HasMaxLength(60);
            e.Property(x => x.Entity).HasMaxLength(60); e.Property(x => x.EntityId).HasMaxLength(64); e.Property(x => x.Details).HasMaxLength(1000);
            e.HasIndex(x => new { x.TenantId, x.At });
        });

        // SQLite cannot SUM/ORDER BY decimal; the dev/test provider stores it as double. SQL Server keeps decimal(18,3).
        if (Database.IsSqlite())
            foreach (var p in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties()).Where(p => p.ClrType == typeof(decimal)))
                p.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<decimal, double>(v => (double)v, v => (decimal)v));

        foreach (var type in b.Model.GetEntityTypes().Where(t => typeof(ITenantEntity).IsAssignableFrom(t.ClrType)))
            typeof(EcoTrackDbContext).GetMethod(nameof(ApplyTenantFilter), BindingFlags.NonPublic | BindingFlags.Instance)!
                .MakeGenericMethod(type.ClrType).Invoke(this, [b]);
    }

    private void ApplyTenantFilter<T>(ModelBuilder b) where T : class, ITenantEntity
        => b.Entity<T>().HasQueryFilter(e => e.TenantId == CurrentTenantId);

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<ITenantEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.TenantId == Guid.Empty) entry.Entity.TenantId = CurrentTenantId;
                if (entry.Entity.TenantId == Guid.Empty) throw new InvalidOperationException("Cannot save a tenant-owned row without a tenant.");
                // A request may only write into its own tenant (jobs/seeders use FixedTenantContext or set the id explicitly).
                if (tenant.TenantId is { } t && entry.Entity.TenantId != t) throw new InvalidOperationException("Cross-tenant write blocked.");
            }
            else if (entry.State == EntityState.Modified && entry.Property(nameof(ITenantEntity.TenantId)).IsModified)
                throw new InvalidOperationException("TenantId is immutable.");
        }
        foreach (var m in ChangeTracker.Entries<WasteManifest>().Where(e => e.State == EntityState.Modified))
        {
            m.Entity.Version = m.OriginalValues.GetValue<int>(nameof(WasteManifest.Version)) + 1;
            m.Entity.UpdatedAt = now;
        }
        return base.SaveChangesAsync(ct);
    }
}
