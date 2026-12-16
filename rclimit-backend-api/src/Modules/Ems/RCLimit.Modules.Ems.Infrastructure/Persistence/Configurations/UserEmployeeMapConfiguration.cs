using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RCLimit.Modules.Ems.Domain.Entities;

namespace RCLimit.Modules.Ems.Infrastructure.Persistence.Configurations;

public class UserEmployeeMapConfiguration : IEntityTypeConfiguration<UserEmployeeMap>
{
    public void Configure(EntityTypeBuilder<UserEmployeeMap> builder)
    {
        builder.ToTable("user_employee_map", EmsDbContext.Schema);
        builder.HasKey(e => e.MapId);

        builder.Property(e => e.MapId).HasColumnName("map_id");
        builder.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(e => e.EmployeeId).HasColumnName("employee_id").IsRequired();
        builder.Property(e => e.CreatedAt).HasColumnName("created_at");
        builder.Property(e => e.CreatedBy).HasColumnName("created_by");

        builder.HasIndex(e => e.UserId).IsUnique().HasDatabaseName("uq_user_employee_map_user");
        builder.HasIndex(e => e.EmployeeId).HasDatabaseName("ix_user_employee_map_employee");
        builder.HasIndex(e => new { e.TenantId, e.UserId }).HasDatabaseName("ix_user_employee_map_tenant_user");

        builder.HasOne(e => e.Employee)
            .WithMany()
            .HasForeignKey(e => new { e.TenantId, e.EmployeeId })
            .HasPrincipalKey(e => new { e.TenantId, e.EmployeeId })
            .HasConstraintName("fk_user_employee_map_employee");
    }
}
