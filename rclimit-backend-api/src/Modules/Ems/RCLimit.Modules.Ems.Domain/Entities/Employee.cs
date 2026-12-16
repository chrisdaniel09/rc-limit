using System.Net.Mail;
using RCLimit.BuildingBlocks.Domain;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.BuildingBlocks.Domain.Validation;

namespace RCLimit.Modules.Ems.Domain.Entities;

public class Employee : ITenantEntity
{
    public Guid EmployeeId { get; private set; }
    public Guid TenantId { get; private set; }
    public string EmployeeCode { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? PhoneNumber { get; private set; }
    public string? Designation { get; private set; }
    public string? Department { get; private set; }
    public DateOnly? DateOfJoining { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAt { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    private Employee() { }

    public static Employee Create(
        Guid tenantId,
        string employeeCode,
        string fullName,
        string? email,
        string? phoneNumber,
        string? designation,
        string? department,
        DateOnly? dateOfJoining,
        Guid? createdBy)
    {
        var code = employeeCode?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(code) || code.Length > 30)
            throw new ValidationException("Employee code must be between 1 and 30 characters.", "INVALID_EMPLOYEE_CODE");

        return new Employee
        {
            EmployeeId = Guid.NewGuid(),
            TenantId = tenantId,
            EmployeeCode = code,
            FullName = ValidateFullName(fullName),
            Email = ValidateOptionalEmail(email),
            PhoneNumber = IndianMobileNumber.ValidateOptional(phoneNumber, "Phone number"),
            Designation = NormalizeOptional(designation, 100, "Designation"),
            Department = NormalizeOptional(department, 100, "Department"),
            DateOfJoining = dateOfJoining,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = createdBy
        };
    }

    public void Update(
        string fullName,
        string? email,
        string? phoneNumber,
        string? designation,
        string? department,
        DateOnly? dateOfJoining,
        bool isActive)
    {
        FullName = ValidateFullName(fullName);
        Email = ValidateOptionalEmail(email);
        PhoneNumber = IndianMobileNumber.ValidateOptional(phoneNumber, "Phone number");
        Designation = NormalizeOptional(designation, 100, "Designation");
        Department = NormalizeOptional(department, 100, "Department");
        DateOfJoining = dateOfJoining;
        IsActive = isActive;
        UpdatedAt = DateTime.UtcNow;
    }

    private static string ValidateFullName(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length < 2 || trimmed.Length > 200)
            throw new ValidationException("Full name must be between 2 and 200 characters.", "INVALID_FULL_NAME");
        return trimmed;
    }

    private static string? ValidateOptionalEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.Length > 320 || !MailAddress.TryCreate(trimmed, out var parsed) || !string.Equals(parsed.Address, trimmed, StringComparison.OrdinalIgnoreCase))
            throw new ValidationException("Enter a valid email address.", "INVALID_EMAIL");

        return trimmed;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new ValidationException($"{fieldName} must be at most {maxLength} characters.", "FIELD_TOO_LONG");

        return trimmed;
    }
}
