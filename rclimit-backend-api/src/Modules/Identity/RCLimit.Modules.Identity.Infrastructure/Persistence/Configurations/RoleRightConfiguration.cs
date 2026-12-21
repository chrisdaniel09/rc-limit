using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RCLimit.Modules.Identity.Domain.Entities;

namespace RCLimit.Modules.Identity.Infrastructure.Persistence.Configurations;

public class RoleRightConfiguration : IEntityTypeConfiguration<RoleRight>
{
    public void Configure(EntityTypeBuilder<RoleRight> builder)
    {
        builder.ToTable("role_rights");
        builder.HasKey(rr => new { rr.RoleId, rr.RightId });

        builder.Property(rr => rr.RoleId).HasColumnName("role_id");
        builder.Property(rr => rr.RightId).HasColumnName("right_id");

        builder.HasOne<Role>()
            .WithMany(r => r.RoleRights)
            .HasForeignKey(rr => rr.RoleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Right>()
            .WithMany()
            .HasForeignKey(rr => rr.RightId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
