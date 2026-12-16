using RCLimit.BuildingBlocks.Domain;
using RCLimit.BuildingBlocks.Domain.Exceptions;

namespace RCLimit.Modules.Ems.Domain.Entities;

public static class TimeEntryCloseReasons
{
    public const string Manual = "MANUAL";
    public const string AutoDayEnd = "AUTO_DAY_END";
}

public class TimeEntry : ITenantEntity
{
    public Guid TimeEntryId { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public Guid? ClosedByUserId { get; private set; }
    public DateOnly LocalDate { get; private set; }
    public DateTime AutoCloseAt { get; private set; }
    public DateTime TimeInAt { get; private set; }
    public DateTime? TimeOutAt { get; private set; }
    public string? TimeInIp { get; private set; }
    public string? TimeOutIp { get; private set; }
    public string? CloseReason { get; private set; }
    public string? Notes { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public Employee Employee { get; private set; } = null!;

    public bool IsOpen => TimeOutAt is null;
    public bool IsAutoClosed => CloseReason == TimeEntryCloseReasons.AutoDayEnd;

    private TimeEntry() { }

    public static TimeEntry ClockIn(
        Guid tenantId,
        Guid employeeId,
        Guid recordedByUserId,
        DateTime timeInAtUtc,
        DateOnly localDate,
        DateTime autoCloseAtUtc,
        string? timeInIp)
    {
        var timeIn = DateTime.SpecifyKind(timeInAtUtc, DateTimeKind.Utc);
        var autoClose = DateTime.SpecifyKind(autoCloseAtUtc, DateTimeKind.Utc);

        if (autoClose <= timeIn)
            throw new BusinessRuleException("Auto-close timestamp must be after clock-in time.", "INVALID_AUTO_CLOSE_TIME");

        return new TimeEntry
        {
            TimeEntryId = Guid.NewGuid(),
            TenantId = tenantId,
            EmployeeId = employeeId,
            RecordedByUserId = recordedByUserId,
            LocalDate = localDate,
            AutoCloseAt = autoClose,
            TimeInAt = timeIn,
            TimeInIp = TruncateIp(timeInIp),
            CreatedAt = timeIn
        };
    }

    public void ClockOutManual(DateTime timeOutAtUtc, Guid closedByUserId, string? timeOutIp)
    {
        if (!IsOpen)
            throw new BusinessRuleException("This time entry is already closed.", "NOT_CLOCKED_IN");

        var timeOut = DateTime.SpecifyKind(timeOutAtUtc, DateTimeKind.Utc);
        if (timeOut <= TimeInAt)
            throw new BusinessRuleException("Time-out must be strictly after time-in.", "INVALID_TIME_OUT");

        TimeOutAt = timeOut;
        ClosedByUserId = closedByUserId;
        TimeOutIp = TruncateIp(timeOutIp);
        CloseReason = TimeEntryCloseReasons.Manual;
    }

    public void AutoCloseAtDayEnd()
    {
        if (!IsOpen)
            return;

        TimeOutAt = AutoCloseAt;
        ClosedByUserId = null;
        TimeOutIp = null;
        CloseReason = TimeEntryCloseReasons.AutoDayEnd;
    }

    /// <summary>
    /// Worked duration for totals. AUTO_DAY_END entries are excluded (Decision D10).
    /// </summary>
    public TimeSpan GetCountedDuration(DateTime utcNow)
    {
        if (IsAutoClosed)
            return TimeSpan.Zero;

        if (TimeOutAt is { } closedAt)
            return closedAt > TimeInAt ? closedAt - TimeInAt : TimeSpan.Zero;

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return now > TimeInAt ? now - TimeInAt : TimeSpan.Zero;
    }

    private static string? TruncateIp(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip))
            return null;
        var trimmed = ip.Trim();
        return trimmed.Length <= 64 ? trimmed : trimmed[..64];
    }
}
