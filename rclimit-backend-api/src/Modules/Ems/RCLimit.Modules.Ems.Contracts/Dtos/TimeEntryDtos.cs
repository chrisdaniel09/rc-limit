namespace RCLimit.Modules.Ems.Contracts.Dtos;

public record TimeEntryDto(
    Guid TimeEntryId,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    Guid RecordedByUserId,
    string? RecordedByName,
    Guid? ClosedByUserId,
    string? ClosedByName,
    DateOnly LocalDate,
    DateTime TimeInAt,
    DateTime? TimeOutAt,
    DateTime AutoCloseAt,
    string? CloseReason,
    long? DurationSeconds,
    string Status);

public record MyTimeStatusDto(
    EmployeeSummaryDto Employee,
    string TimeZone,
    DateOnly TodayLocalDate,
    bool IsClockedIn,
    TimeEntryDto? OpenEntry,
    long TodayWorkedSeconds,
    int TodayAutoClosedCount);
