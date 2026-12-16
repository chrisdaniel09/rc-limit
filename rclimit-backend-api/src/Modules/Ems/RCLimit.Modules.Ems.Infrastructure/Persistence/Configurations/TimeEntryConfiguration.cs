using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RCLimit.Modules.Ems.Domain.Entities;

namespace RCLimit.Modules.Ems.Infrastructure.Persistence.Configurations;

public class TimeEntryConfiguration : IEntityTypeConfiguration<TimeEntry>
{
    public void Configure(EntityTypeBuilder<TimeEntry> builder)
    {
        builder.ToTable("time_entries", EmsDbContext.Schema);
        builder.HasKey(e => e.TimeEntryId);

        builder.Property(e => e.TimeEntryId).HasColumnName("time_entry_id");
        builder.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(e => e.EmployeeId).HasColumnName("employee_id").IsRequired();
        builder.Property(e => e.RecordedByUserId).HasColumnName("recorded_by_user_id").IsRequired();
        builder.Property(e => e.ClosedByUserId).HasColumnName("closed_by_user_id");
        builder.Property(e => e.LocalDate).HasColumnName("local_date").IsRequired();
        builder.Property(e => e.AutoCloseAt).HasColumnName("auto_close_at").IsRequired();
        builder.Property(e => e.TimeInAt).HasColumnName("time_in_at").IsRequired();
        builder.Property(e => e.TimeOutAt).HasColumnName("time_out_at");
        builder.Property(e => e.TimeInIp).HasColumnName("time_in_ip").HasMaxLength(64);
        builder.Property(e => e.TimeOutIp).HasColumnName("time_out_ip").HasMaxLength(64);
        builder.Property(e => e.CloseReason).HasColumnName("close_reason").HasMaxLength(20);
        builder.Property(e => e.Notes).HasColumnName("notes").HasMaxLength(500);
        builder.Property(e => e.CreatedAt).HasColumnName("created_at");

        builder.Ignore(e => e.IsOpen);
        builder.Ignore(e => e.IsAutoClosed);

        builder.HasIndex(e => e.EmployeeId)
            .IsUnique()
            .HasFilter("time_out_at IS NULL")
            .HasDatabaseName("uq_time_entries_open");

        builder.HasIndex(e => e.AutoCloseAt)
            .HasFilter("time_out_at IS NULL")
            .HasDatabaseName("ix_time_entries_open_auto_close");

        builder.HasIndex(e => new { e.TenantId, e.EmployeeId, e.LocalDate, e.TimeInAt })
            .HasDatabaseName("ix_time_entries_employee_date");

        builder.HasIndex(e => new { e.TenantId, e.LocalDate, e.TimeInAt })
            .HasDatabaseName("ix_time_entries_tenant_date");

        builder.HasOne(e => e.Employee)
            .WithMany()
            .HasForeignKey(e => new { e.TenantId, e.EmployeeId })
            .HasPrincipalKey(e => new { e.TenantId, e.EmployeeId })
            .HasConstraintName("fk_time_entries_employee");
    }
}
