namespace RCLimit.Modules.Ems.Contracts.Dtos;

public record EmployeeSummaryDto(
    Guid EmployeeId,
    string EmployeeCode,
    string FullName,
    bool IsActive);

public record EmployeeLookupDto(
    Guid EmployeeId,
    string EmployeeCode,
    string FullName,
    string? Designation);

public record LinkedUserDto(
    Guid UserId,
    string? FullName,
    string? Email);

public record EmployeeDto(
    Guid EmployeeId,
    string EmployeeCode,
    string FullName,
    string? Email,
    string? PhoneNumber,
    string? Designation,
    string? Department,
    DateOnly? DateOfJoining,
    bool IsActive,
    int LinkedUsersCount,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public record EmployeeDetailDto(
    Guid EmployeeId,
    string EmployeeCode,
    string FullName,
    string? Email,
    string? PhoneNumber,
    string? Designation,
    string? Department,
    DateOnly? DateOfJoining,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    IReadOnlyList<LinkedUserDto> LinkedUsers);

public record MyEmsProfileDto(
    bool IsEmployee,
    EmployeeSummaryDto? Employee);

public record UserEmployeeLinkDto(
    Guid UserId,
    EmployeeSummaryDto Employee);
