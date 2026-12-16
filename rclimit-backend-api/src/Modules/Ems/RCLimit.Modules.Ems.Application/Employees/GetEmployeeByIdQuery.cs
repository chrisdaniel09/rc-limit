using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;
using RCLimit.Modules.Identity.Contracts;

namespace RCLimit.Modules.Ems.Application.Employees;

public record GetEmployeeByIdQuery(Guid EmployeeId) : IRequest<EmployeeDetailDto>;

public sealed class GetEmployeeByIdQueryHandler(
    IEmsDbContext db,
    ITenantContext tenant,
    IIdentityModuleApi identity) : IRequestHandler<GetEmployeeByIdQuery, EmployeeDetailDto>
{
    public async Task<EmployeeDetailDto> Handle(GetEmployeeByIdQuery request, CancellationToken cancellationToken)
    {
        var employee = await db.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.EmployeeId == request.EmployeeId && e.TenantId == tenant.TenantId, cancellationToken)
            ?? throw new NotFoundException("Employee", request.EmployeeId);

        var linkedUserIds = await db.UserEmployeeMaps
            .AsNoTracking()
            .Where(m => m.TenantId == tenant.TenantId && m.EmployeeId == employee.EmployeeId)
            .OrderBy(m => m.CreatedAt)
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken);

        var userSummaries = await identity.GetUsersByIdsAsync(tenant.TenantId, linkedUserIds, cancellationToken);

        var linkedUsers = linkedUserIds.Select(uid =>
            userSummaries.TryGetValue(uid, out var summary)
                ? new LinkedUserDto(uid, summary.FullName, summary.Email)
                : new LinkedUserDto(uid, null, null))
            .ToList();

        return new EmployeeDetailDto(
            employee.EmployeeId,
            employee.EmployeeCode,
            employee.FullName,
            employee.Email,
            employee.PhoneNumber,
            employee.Designation,
            employee.Department,
            employee.DateOfJoining,
            employee.IsActive,
            employee.CreatedAt,
            employee.UpdatedAt,
            linkedUsers);
    }
}
