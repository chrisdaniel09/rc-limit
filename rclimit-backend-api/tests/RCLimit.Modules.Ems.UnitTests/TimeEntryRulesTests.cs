using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Ems.Domain.Entities;
using RCLimit.Modules.Ems.Domain.Rules;

namespace RCLimit.Modules.Ems.UnitTests;

public class TimeEntryRulesTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid EmployeeId = Guid.NewGuid();
    private static readonly Guid UserA = Guid.NewGuid();
    private static readonly Guid UserB = Guid.NewGuid();

    [Fact]
    public void ClockIn_and_manual_ClockOut_record_actors_and_duration()
    {
        var clockIn = new DateTime(2026, 6, 15, 4, 0, 0, DateTimeKind.Utc); // 09:30 IST
        var (localDate, autoClose) = TenantDayBoundary.ComputeForClockIn(clockIn, "Asia/Kolkata");

        var entry = TimeEntry.ClockIn(TenantId, EmployeeId, UserA, clockIn, localDate, autoClose, "10.0.0.1");

        Assert.True(entry.IsOpen);
        Assert.Equal(new DateOnly(2026, 6, 15), entry.LocalDate);

        var clockOut = clockIn.AddHours(2).AddMinutes(15);
        entry.ClockOutManual(clockOut, UserB, "10.0.0.2");

        Assert.False(entry.IsOpen);
        Assert.False(entry.IsAutoClosed);
        Assert.Equal(TimeEntryCloseReasons.Manual, entry.CloseReason);
        Assert.Equal(UserA, entry.RecordedByUserId);
        Assert.Equal(UserB, entry.ClosedByUserId);
        Assert.Equal(TimeSpan.FromMinutes(135), entry.GetCountedDuration(clockOut));
    }

    [Fact]
    public void ClockOut_rejects_already_closed_entry()
    {
        var clockIn = new DateTime(2026, 6, 15, 4, 0, 0, DateTimeKind.Utc);
        var (localDate, autoClose) = TenantDayBoundary.ComputeForClockIn(clockIn, "Asia/Kolkata");
        var entry = TimeEntry.ClockIn(TenantId, EmployeeId, UserA, clockIn, localDate, autoClose, null);

        entry.ClockOutManual(clockIn.AddHours(1), UserA, null);

        var ex = Assert.Throws<BusinessRuleException>(() => entry.ClockOutManual(clockIn.AddHours(2), UserA, null));
        Assert.Equal("NOT_CLOCKED_IN", ex.ErrorCode);
    }

    [Fact]
    public void ClockOut_rejects_timestamp_not_after_clock_in()
    {
        var clockIn = new DateTime(2026, 6, 15, 4, 0, 0, DateTimeKind.Utc);
        var (localDate, autoClose) = TenantDayBoundary.ComputeForClockIn(clockIn, "Asia/Kolkata");
        var entry = TimeEntry.ClockIn(TenantId, EmployeeId, UserA, clockIn, localDate, autoClose, null);

        var ex = Assert.Throws<BusinessRuleException>(() => entry.ClockOutManual(clockIn, UserA, null));
        Assert.Equal("INVALID_TIME_OUT", ex.ErrorCode);
    }

    [Fact]
    public void AutoCloseAtDayEnd_uses_auto_close_timestamp_clears_closer_and_excludes_from_totals()
    {
        var clockIn = new DateTime(2026, 6, 15, 4, 0, 0, DateTimeKind.Utc);
        var (localDate, autoClose) = TenantDayBoundary.ComputeForClockIn(clockIn, "Asia/Kolkata");
        var entry = TimeEntry.ClockIn(TenantId, EmployeeId, UserA, clockIn, localDate, autoClose, "10.0.0.1");

        entry.AutoCloseAtDayEnd();

        Assert.False(entry.IsOpen);
        Assert.True(entry.IsAutoClosed);
        Assert.Equal(autoClose, entry.TimeOutAt);
        Assert.Equal(TimeEntryCloseReasons.AutoDayEnd, entry.CloseReason);
        Assert.Null(entry.ClosedByUserId);
        Assert.Null(entry.TimeOutIp);
        Assert.Equal(TimeSpan.Zero, entry.GetCountedDuration(autoClose.AddHours(5)));
    }

    [Fact]
    public void TenantDayBoundary_computes_next_midnight_strictly_after_late_microsecond_clock_in()
    {
        // 2026-06-15 23:59:59.999500 IST = 2026-06-15 18:29:59.999500 UTC
        var lateUtc = new DateTime(2026, 6, 15, 18, 29, 59, 999, DateTimeKind.Utc).AddTicks(5000);
        var (localDate, autoCloseUtc) = TenantDayBoundary.ComputeForClockIn(lateUtc, "Asia/Kolkata");

        Assert.Equal(new DateOnly(2026, 6, 15), localDate);
        // Next midnight IST is 2026-06-16 00:00:00 IST = 2026-06-15 18:30:00 UTC
        Assert.Equal(new DateTime(2026, 6, 15, 18, 30, 0, DateTimeKind.Utc), autoCloseUtc);
        Assert.True(autoCloseUtc > lateUtc);
    }

    [Fact]
    public void TenantDayBoundary_handles_dst_transition_day_in_America_New_York()
    {
        // 2026-03-08 is US spring-forward day (23-hour day): 10:00 EDT = 14:00 UTC
        var utc = new DateTime(2026, 3, 8, 14, 0, 0, DateTimeKind.Utc);
        var (localDate, autoCloseUtc) = TenantDayBoundary.ComputeForClockIn(utc, "America/New_York");

        Assert.Equal(new DateOnly(2026, 3, 8), localDate);
        // 2026-03-09 00:00:00 EDT (UTC-4) = 2026-03-09 04:00:00 UTC
        Assert.Equal(new DateTime(2026, 3, 9, 4, 0, 0, DateTimeKind.Utc), autoCloseUtc);
        Assert.True(autoCloseUtc > utc);
    }
}
