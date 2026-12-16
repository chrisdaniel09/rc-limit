using MediatR;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;
using RCLimit.Modules.Ems.Domain.Entities;

namespace RCLimit.Modules.Ems.Application.Employees;

public record CreateEmployeeCommand(
    string FullName,
    string? Email,
    string? PhoneNumber,
    string? Designation,
    string? Department,
    DateOnly? DateOfJoining,
    Guid? CreatedBy) : IRequest<EmployeeDto>;

public sealed class CreateEmployeeCommandHandler(
    IEmsDbContext db,
    ITenantContext tenant) : IRequestHandler<CreateEmployeeCommand, EmployeeDto>
{
    public async Task<EmployeeDto> Handle(CreateEmployeeCommand request, CancellationToken cancellationToken)
    {
        var code = await db.AllocateNextEmployeeCodeAsync(tenant.TenantId, cancellationToken);

        var employee = Employee.Create(
            tenant.TenantId,
            code,
            request.FullName,
            request.Email,
            request.PhoneNumber,
            request.Designation,
            request.Department,
            request.DateOfJoining,
            request.CreatedBy);

        db.Employees.Add(employee);
        await db.SaveChangesAsync(cancellationToken);

        return new EmployeeDto(
            employee.EmployeeId,
            employee.EmployeeCode,
            employee.FullName,
            employee.Email,
            employee.PhoneNumber,
            employee.Designation,
            employee.Department,
            employee.DateOfJoining,
            employee.IsActive,
            0,
            employee.CreatedAt,
            employee.UpdatedAt);
    }
}
