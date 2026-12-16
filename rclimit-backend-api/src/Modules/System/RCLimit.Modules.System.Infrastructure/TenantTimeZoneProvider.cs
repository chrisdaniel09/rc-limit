using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.Modules.System.Infrastructure.Persistence;

namespace RCLimit.Modules.System.Infrastructure;

/// <summary>
/// Resolves a tenant's IANA timezone from system.tenant_settings with a 5-minute in-memory cache.
/// </summary>
public sealed class TenantTimeZoneProvider(
    IServiceScopeFactory scopeFactory,
    IMemoryCache cache) : ITenantTimeZoneProvider
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    public async Task<string> GetTimeZoneIdAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var cacheKey = CacheKey(tenantId);
        if (cache.TryGetValue(cacheKey, out string? cached) && !string.IsNullOrWhiteSpace(cached))
            return cached;

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SystemDbContext>();

        var configured = await db.TenantSettings
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => s.TimeZone)
            .FirstOrDefaultAsync(cancellationToken);

        var timeZoneId = string.IsNullOrWhiteSpace(configured)
            ? ITenantTimeZoneProvider.DefaultTimeZoneId
            : configured.Trim();

        cache.Set(cacheKey, timeZoneId, CacheDuration);
        return timeZoneId;
    }

    public void Invalidate(Guid tenantId) => cache.Remove(CacheKey(tenantId));

    private static string CacheKey(Guid tenantId) => $"tenant:timezone:{tenantId}";
}
