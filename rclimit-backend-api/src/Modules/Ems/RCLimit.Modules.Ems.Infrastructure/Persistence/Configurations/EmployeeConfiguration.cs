using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RCLimit.Modules.Ems.Domain.Entities;

namespace RCLimit.Modules.Ems.Infrastructure.Persistence.Configurations;

public class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("employees", EmsDbContext.Schema);
        builder.HasKey(e => e.EmployeeId);

        builder.Property(e => e.EmployeeId).HasColumnName("employee_id");
        builder.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(e => e.EmployeeCode).HasColumnName("employee_code").HasMaxLength(30).IsRequired();
        builder.Property(e => e.FullName).HasColumnName("full_name").HasMaxLength(200).IsRequired();
        builder.Property(e => e.Email).HasColumnName("email").HasMaxLength(320);
        builder.Property(e => e.PhoneNumber).HasColumnName("phone_number").HasMaxLength(20);
        builder.Property(e => e.Designation).HasColumnName("designation").HasMaxLength(100);
        builder.Property(e => e.Department).HasColumnName("department").HasMaxLength(100);
        builder.Property(e => e.DateOfJoining).HasColumnName("date_of_joining");
        builder.Property(e => e.IsActive).HasColumnName("is_active").HasDefaultValue(true);
        builder.Property(e => e.CreatedAt).HasColumnName("created_at");
        builder.Property(e => e.CreatedBy).HasColumnName("created_by");
        builder.Property(e => e.UpdatedAt).HasColumnName("updated_at");

        builder.HasAlternateKey(e => new { e.TenantId, e.EmployeeId }).HasName("uq_employees_tenant_id");
        builder.HasIndex(e => new { e.TenantId, e.EmployeeCode }).IsUnique().HasDatabaseName("uq_employees_tenant_code");
        builder.HasIndex(e => new { e.TenantId, e.FullName }).HasDatabaseName("ix_employees_tenant_name");
    }
}
