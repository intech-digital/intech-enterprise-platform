using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Intech.Api;

public sealed class ProcurementDesignTimeFactory : IDesignTimeDbContextFactory<ProcurementDbContext>
{
    public ProcurementDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ProcurementDbContext>();
        ProcurementDbContext.Configure(options, "Host=127.0.0.1;Database=intech_procurement_design;Username=intech_design");
        return new ProcurementDbContext(options.Options);
    }
}
