using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;

namespace Intech.Procurement.Persistence;

internal static partial class ProcurementModel
{
    internal static void ConfigureOrders(ModelBuilder model)
    {
        var order = model.Entity<SupplierOrder>().ToTable("supplier_orders", table => table.HasCheckConstraint("ck_procurement_order_needs", """
            NOT ("NeededKinds" && "SkippedKinds")
            """));
        order.HasKey(row => row.Id);
        order.Property(row => row.NeededKinds).HasColumnType("text[]").HasDefaultValueSql("'{}'::text[]");
        order.Property(row => row.SkippedKinds).HasColumnType("text[]").HasDefaultValueSql("'{}'::text[]");
        order.Property(row => row.Note).HasMaxLength(1200);
        order.HasIndex(row => new { row.ProposalId, row.SupplierId }).IsUnique();
        order.HasOne<Proposal>().WithMany().HasForeignKey(row => row.ProposalId).OnDelete(DeleteBehavior.Restrict);
        order.HasOne<Supplier>().WithMany().HasForeignKey(row => row.SupplierId).OnDelete(DeleteBehavior.Restrict);
        Version(order);

        var document = Table<OrderDocument>(model, "order_documents");
        document.Property(row => row.Kind).HasMaxLength(24);
        document.Property(row => row.Number).HasMaxLength(80);
        document.Property(row => row.Note).HasMaxLength(400);
        document.HasIndex(row => row.OrderId);
        document.HasOne<SupplierOrder>().WithMany().HasForeignKey(row => row.OrderId).OnDelete(DeleteBehavior.Restrict);
        Version(document);

        var handover = model.Entity<OrderHandover>().ToTable("order_handovers", table => table.HasCheckConstraint("ck_procurement_order_handover", """
            ("Outcome" IS NULL AND "DecidedAt" IS NULL) OR ("Outcome" IN ('received', 'returned') AND "DecidedAt" IS NOT NULL AND "DecidedBy" IS NOT NULL)
            """));
        handover.HasKey(row => row.Id);
        handover.Property(row => row.OrderCode).HasMaxLength(400);
        handover.Property(row => row.Note).HasMaxLength(400);
        handover.Property(row => row.Outcome).HasMaxLength(12);
        handover.Property(row => row.Reason).HasMaxLength(1200);
        handover.HasIndex(row => new { row.DocumentId, row.Position }).IsUnique();
        handover.HasOne<OrderDocument>().WithMany().HasForeignKey(row => row.DocumentId).OnDelete(DeleteBehavior.Restrict);

        var change = Table<OrderEvent>(model, "order_events");
        change.Property(row => row.Action).HasMaxLength(24);
        change.Property(row => row.Kind).HasMaxLength(24);
        change.Property(row => row.Detail).HasMaxLength(1200);
        change.HasIndex(row => new { row.OrderId, row.At });
        change.HasOne<SupplierOrder>().WithMany().HasForeignKey(row => row.OrderId).OnDelete(DeleteBehavior.Restrict);
        change.HasOne<OrderDocument>().WithMany().HasForeignKey(row => row.DocumentId).OnDelete(DeleteBehavior.Restrict);
    }
}
