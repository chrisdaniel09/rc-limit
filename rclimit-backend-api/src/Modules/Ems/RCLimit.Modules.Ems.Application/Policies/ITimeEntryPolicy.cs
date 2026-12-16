namespace RCLimit.Modules.Ems.Application.Policies;

public enum TimeEntryAction
{
    ClockIn,
    ClockOut
}

public sealed record TimeEntryContext(
    Guid TenantId,
    Guid EmployeeId,
    Guid UserId,
    string? IpAddress,
    TimeEntryAction Action);

/// <summary>
/// Extension hook for future office-network / geofence policies (spec §8).
/// Implementations deny by throwing BusinessRuleException with code OUTSIDE_ALLOWED_LOCATION.
/// </summary>
public interface ITimeEntryPolicy
{
    Task EvaluateAsync(TimeEntryContext context, CancellationToken cancellationToken = default);
}

public sealed class AllowAllTimeEntryPolicy : ITimeEntryPolicy
{
    public Task EvaluateAsync(TimeEntryContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
