using Intech.BuildingBlocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Intech.Api;

// Script generation only; startup never calls Migrate/EnsureCreated. No credentials or connection is needed.
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<FoundationDbContext>
{
    public FoundationDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<FoundationDbContext>()
        .UseNpgsql("Host=127.0.0.1;Database=intech_design;Username=intech_design").Options);
}
