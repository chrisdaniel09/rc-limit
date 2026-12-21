using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RCLimit.Modules.Leads.Domain.Entities;

namespace RCLimit.Modules.Leads.Infrastructure.Persistence.Configurations;

public class LeadVehicleDetailConfiguration : IEntityTypeConfiguration<LeadVehicleDetail>
{
    public void Configure(EntityTypeBuilder<LeadVehicleDetail> builder)
    {
        builder.ToTable("lead_vehicle_details", "leads");
        builder.HasKey(e => e.LeadId);
        builder.Property(e => e.LeadId).HasColumnName("lead_id");
        builder.Property(e => e.TenantId).HasColumnName("tenant_id");
        builder.Property(e => e.VehicleClass).HasColumnName("vehicle_class").HasMaxLength(100);
        builder.Property(e => e.FinancerName).HasColumnName("financer_name").HasMaxLength(150);
        builder.Property(e => e.VehicleMakerName).HasColumnName("vehicle_maker_name").HasMaxLength(150);
        builder.Property(e => e.VehicleModelName).HasColumnName("vehicle_model_name").HasMaxLength(150);
        builder.Property(e => e.VehiclePurchasedOn).HasColumnName("vehicle_purchased_on");
        builder.Property(e => e.YearOfManufacture).HasColumnName("year_of_manufacture");
        builder.Property(e => e.InsuranceUpto).HasColumnName("insurance_upto");
        builder.Property(e => e.CreatedAt).HasColumnName("created_at");
        builder.Property(e => e.UpdatedAt).HasColumnName("updated_at");

        builder.HasOne(e => e.Lead)
            .WithOne(l => l.VehicleDetail)
            .HasForeignKey<LeadVehicleDetail>(e => e.LeadId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
