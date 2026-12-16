using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;

namespace RCLimit.Modules.Ems.Application.UserLinks;

public record GetMyEmsProfileQuery(Guid UserId) : IRequest<MyEmsProfileDto>;

public sealed class GetMyEmsProfileQueryHandler(
    IEmsDbContext db,
    ITenantContext tenant) : IRequestHandler<GetMyEmsProfileQuery, MyEmsProfileDto>
{
    public async Task<MyEmsProfileDto> Handle(GetMyEmsProfileQuery request, CancellationToken cancellationToken)
    {
        var employee = await db.UserEmployeeMaps
            .AsNoTracking()
            .Where(m => m.TenantId == tenant.TenantId && m.UserId == request.UserId)
            .Select(m => new EmployeeSummaryDto(
                m.Employee.EmployeeId,
                m.Employee.EmployeeCode,
                m.Employee.FullName,
                m.Employee.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

        return new MyEmsProfileDto(employee is not null, employee);
    }
}
