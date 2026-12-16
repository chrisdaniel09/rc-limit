namespace RCLimit.Modules.Ems.Domain.Rules;

/// <summary>
/// Computes tenant calendar dates and day-end auto-close instants (next-day 00:00:00 local, in UTC).
/// Using next-day midnight guarantees auto_close_at is strictly greater than every microsecond timestamp
/// on local_date, avoiding check-constraint failures near 23:59:59.999999.
/// </summary>
public static class TenantDayBoundary
{
    public const string FallbackTimeZoneId = "Asia/Kolkata";

    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
            }
            catch (TimeZoneNotFoundException)
            {
                // Fall through to default timezone.
            }
            catch (InvalidTimeZoneException)
            {
                // Fall through to default timezone.
            }
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(FallbackTimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    public static DateOnly GetLocalDate(DateTime utcNow, string? timeZoneId)
    {
        var utc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var tz = ResolveTimeZone(timeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        return DateOnly.FromDateTime(local);
    }

    public static (DateOnly LocalDate, DateTime AutoCloseAtUtc) ComputeForClockIn(DateTime utcNow, string? timeZoneId)
    {
        var utc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var tz = ResolveTimeZone(timeZoneId);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        var localDate = DateOnly.FromDateTime(localNow);

        var nextMidnightLocal = localDate.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

        // Some southern-hemisphere zones spring forward at 00:00, making 00:00 an invalid local time.
        while (tz.IsInvalidTime(nextMidnightLocal))
            nextMidnightLocal = nextMidnightLocal.AddMinutes(30);

        DateTime autoCloseUtc;
        if (tz.IsAmbiguousTime(nextMidnightLocal))
        {
            // On fall-back midnight, pick the first (earlier UTC) offset that is still strictly after utcNow.
            var offsets = tz.GetAmbiguousTimeOffsets(nextMidnightLocal).OrderByDescending(o => o).ToArray();
            var candidate = new DateTimeOffset(nextMidnightLocal, offsets[0]).UtcDateTime;
            autoCloseUtc = candidate > utc
                ? candidate
                : new DateTimeOffset(nextMidnightLocal, offsets[^1]).UtcDateTime;
        }
        else
        {
            autoCloseUtc = TimeZoneInfo.ConvertTimeToUtc(nextMidnightLocal, tz);
        }

        return (localDate, DateTime.SpecifyKind(autoCloseUtc, DateTimeKind.Utc));
    }
}
