namespace RCLimit.BuildingBlocks.Contracts;

/// <summary>
/// Resolves a tenant's configured IANA timezone identifier (e.g. "Asia/Kolkata").
/// Implemented by System in-process today; replaceable by a cached HTTP client on extraction.
/// </summary>
public interface ITenantTimeZoneProvider
{
    public const string DefaultTimeZoneId = "Asia/Kolkata";

    Task<string> GetTimeZoneIdAsync(Guid tenantId, CancellationToken cancellationToken = default);
    void Invalidate(Guid tenantId);
}
