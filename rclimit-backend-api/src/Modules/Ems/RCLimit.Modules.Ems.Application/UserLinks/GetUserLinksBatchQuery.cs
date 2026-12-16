using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;

namespace RCLimit.Modules.Ems.Application.UserLinks;

public record GetUserLinksBatchQuery(IReadOnlyList<Guid> UserIds) : IRequest<IReadOnlyList<UserEmployeeLinkDto>>;

public sealed class GetUserLinksBatchQueryHandler(
    IEmsDbContext db,
    ITenantContext tenant) : IRequestHandler<GetUserLinksBatchQuery, IReadOnlyList<UserEmployeeLinkDto>>
{
    private const int MaxBatchSize = 200;

    public async Task<IReadOnlyList<UserEmployeeLinkDto>> Handle(GetUserLinksBatchQuery request, CancellationToken cancellationToken)
    {
        var ids = (request.UserIds ?? []).Distinct().Take(MaxBatchSize).ToList();
        if (ids.Count == 0)
            return [];

        return await db.UserEmployeeMaps
            .AsNoTracking()
            .Where(m => m.TenantId == tenant.TenantId && ids.Contains(m.UserId))
            .Select(m => new UserEmployeeLinkDto(
                m.UserId,
                new EmployeeSummaryDto(
                    m.Employee.EmployeeId,
                    m.Employee.EmployeeCode,
                    m.Employee.FullName,
                    m.Employee.IsActive)))
            .ToListAsync(cancellationToken);
    }
}
