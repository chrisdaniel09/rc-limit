using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RCLimit.Modules.System.Domain.Entities;

namespace RCLimit.Modules.System.Infrastructure.Persistence.Configurations;

public class TenantSettingsConfiguration : IEntityTypeConfiguration<TenantSettings>
{
    public void Configure(EntityTypeBuilder<TenantSettings> builder)
    {
        builder.ToTable("tenant_settings", "system");
        builder.HasKey(e => e.SettingId);
        builder.Property(e => e.SettingId).HasColumnName("setting_id");
        builder.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(e => e.MaxActiveDealers).HasColumnName("max_active_dealers").HasDefaultValue(50);
        builder.Property(e => e.AllowWhatsappIntake).HasColumnName("allow_whatsapp_intake").HasDefaultValue(true);
        builder.Property(e => e.CustomVahanApiKey).HasColumnName("custom_vahan_api_key").HasMaxLength(255);
        builder.Property(e => e.CustomCibilGatewayCredentials).HasColumnName("custom_cibil_gateway_credentials").HasColumnType("jsonb");
        builder.Property(e => e.AccessTokenMinutes).HasColumnName("access_token_minutes");
        builder.Property(e => e.IdleTimeoutDays).HasColumnName("idle_timeout_days");
        builder.Property(e => e.AbsoluteTimeoutDays).HasColumnName("absolute_timeout_days");
        builder.Property(e => e.MaxSessionsPerUser).HasColumnName("max_sessions_per_user");
        builder.Property(e => e.Theme).HasColumnName("theme").HasColumnType("jsonb");
        builder.Property(e => e.SubLimitWarnPct).HasColumnName("sub_limit_warn_pct");
        builder.Property(e => e.SubLimitDangerPct).HasColumnName("sub_limit_danger_pct");
        builder.Property(e => e.TimeZone).HasColumnName("time_zone").HasMaxLength(64).HasDefaultValue("Asia/Kolkata").IsRequired();
        builder.Property(e => e.CreatedAt).HasColumnName("created_at");
    }
}
