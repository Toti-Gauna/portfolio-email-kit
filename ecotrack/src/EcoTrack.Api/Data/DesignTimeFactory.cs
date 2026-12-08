using EcoTrack.Api.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EcoTrack.Api.Data;

/// <summary>Lets `dotnet ef migrations add` generate SQL Server migrations without a running database.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<EcoTrackDbContext>
{
    public EcoTrackDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<EcoTrackDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=EcoTrack;Trusted_Connection=True;")
            .Options;
        return new EcoTrackDbContext(options, new FixedTenantContext(null));
    }
}
