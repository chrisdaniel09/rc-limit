using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;
using RCLimit.Modules.Ems.Domain.Entities;
using RCLimit.Modules.Identity.Contracts;

namespace RCLimit.Modules.Ems.Application.UserLinks;

public record LinkUserToEmployeeCommand(
    Guid UserId,
    Guid EmployeeId,
    Guid? CreatedBy) : IRequest<EmployeeSummaryDto>;

public sealed class LinkUserToEmployeeCommandHandler(
    IEmsDbContext db,
    ITenantContext tenant,
    IIdentityModuleApi identity) : IRequestHandler<LinkUserToEmployeeCommand, EmployeeSummaryDto>
{
    public async Task<EmployeeSummaryDto> Handle(LinkUserToEmployeeCommand request, CancellationToken cancellationToken)
    {
        var userExists = await identity.ValidateUserInTenantAsync(tenant.TenantId, request.UserId, cancellationToken);
        if (!userExists)
            throw new NotFoundException("User", request.UserId);

        var employee = await db.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.EmployeeId == request.EmployeeId && e.TenantId == tenant.TenantId, cancellationToken)
            ?? throw new NotFoundException("Employee", request.EmployeeId);

        if (!employee.IsActive)
            throw new BusinessRuleException("Cannot link a user to an inactive employee.", "EMPLOYEE_INACTIVE");

        // Decision D9: strict link/unlink. Reject if already linked to any employee.
        var alreadyLinked = await db.UserEmployeeMaps
            .AnyAsync(m => m.UserId == request.UserId, cancellationToken);

        if (alreadyLinked)
            throw new BusinessRuleException("This user is already linked to an employee. Unlink them first.", "USER_ALREADY_LINKED");

        var mapping = UserEmployeeMap.Create(tenant.TenantId, request.UserId, employee.EmployeeId, request.CreatedBy);
        db.UserEmployeeMaps.Add(mapping);
        await db.SaveChangesAsync(cancellationToken);

        return new EmployeeSummaryDto(employee.EmployeeId, employee.EmployeeCode, employee.FullName, employee.IsActive);
    }
}
