using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Intech.Api.Sales;

public sealed class SalesDesignTimeFactory : IDesignTimeDbContextFactory<SalesDbContext>
{
    public SalesDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql("Host=127.0.0.1;Port=55432;Database=intech_foundation", n => n.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
}
