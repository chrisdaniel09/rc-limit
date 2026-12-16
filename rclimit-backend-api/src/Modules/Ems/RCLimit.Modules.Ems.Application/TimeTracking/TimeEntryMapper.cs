using RCLimit.Modules.Ems.Contracts.Dtos;
using RCLimit.Modules.Ems.Domain.Entities;
using RCLimit.Modules.Identity.Contracts.Dtos;

namespace RCLimit.Modules.Ems.Application.TimeTracking;

internal static class TimeEntryMapper
{
    public static TimeEntryDto ToDto(
        TimeEntry entry,
        Employee employee,
        IReadOnlyDictionary<Guid, UserSummaryDto>? users = null)
    {
        var status = entry.IsOpen
            ? "OPEN"
            : entry.IsAutoClosed
                ? "AUTO_CLOSED"
                : "CLOSED";

        // Decision D10: AUTO_DAY_END duration is excluded (null); OPEN duration is computed live in the UI.
        long? durationSeconds = entry.IsOpen || entry.IsAutoClosed
            ? null
            : (long)Math.Max(0, (entry.TimeOutAt!.Value - entry.TimeInAt).TotalSeconds);

        string? recordedByName = null;
        if (users is not null && users.TryGetValue(entry.RecordedByUserId, out var rec))
            recordedByName = rec.FullName ?? rec.Email;

        string? closedByName = null;
        if (entry.ClosedByUserId is { } closerId && users is not null && users.TryGetValue(closerId, out var closer))
            closedByName = closer.FullName ?? closer.Email;

        return new TimeEntryDto(
            entry.TimeEntryId,
            entry.EmployeeId,
            employee.EmployeeCode,
            employee.FullName,
            entry.RecordedByUserId,
            recordedByName,
            entry.ClosedByUserId,
            closedByName,
            entry.LocalDate,
            entry.TimeInAt,
            entry.TimeOutAt,
            entry.AutoCloseAt,
            entry.CloseReason,
            durationSeconds,
            status);
    }
}
