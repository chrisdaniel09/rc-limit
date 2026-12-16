using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RCLimit.Modules.Ems.Domain.Entities;

namespace RCLimit.Modules.Ems.Infrastructure.Persistence.Configurations;

public class EmployeeCodeSequenceConfiguration : IEntityTypeConfiguration<EmployeeCodeSequence>
{
    public void Configure(EntityTypeBuilder<EmployeeCodeSequence> builder)
    {
        builder.ToTable("employee_code_sequences", EmsDbContext.Schema);
        builder.HasKey(e => e.TenantId);
        builder.Property(e => e.TenantId).HasColumnName("tenant_id");
        builder.Property(e => e.NextValue).HasColumnName("next_value").HasDefaultValue(1L);
    }
}
