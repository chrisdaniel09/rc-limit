using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;

namespace RCLimit.Modules.Ems.Application.Employees;

public record UpdateEmployeeCommand(
    Guid EmployeeId,
    string FullName,
    string? Email,
    string? PhoneNumber,
    string? Designation,
    string? Department,
    DateOnly? DateOfJoining,
    bool IsActive) : IRequest<EmployeeDto>;

public sealed class UpdateEmployeeCommandHandler(
    IEmsDbContext db,
    ITenantContext tenant) : IRequestHandler<UpdateEmployeeCommand, EmployeeDto>
{
    public async Task<EmployeeDto> Handle(UpdateEmployeeCommand request, CancellationToken cancellationToken)
    {
        var employee = await db.Employees
            .FirstOrDefaultAsync(e => e.EmployeeId == request.EmployeeId && e.TenantId == tenant.TenantId, cancellationToken)
            ?? throw new NotFoundException("Employee", request.EmployeeId);

        employee.Update(
            request.FullName,
            request.Email,
            request.PhoneNumber,
            request.Designation,
            request.Department,
            request.DateOfJoining,
            request.IsActive);

        await db.SaveChangesAsync(cancellationToken);

        var linkedCount = await db.UserEmployeeMaps
            .CountAsync(m => m.TenantId == tenant.TenantId && m.EmployeeId == employee.EmployeeId, cancellationToken);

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
            linkedCount,
            employee.CreatedAt,
            employee.UpdatedAt);
    }
}
