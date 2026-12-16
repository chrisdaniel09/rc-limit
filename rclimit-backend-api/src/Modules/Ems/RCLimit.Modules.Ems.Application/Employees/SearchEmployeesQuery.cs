using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Paging;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;

namespace RCLimit.Modules.Ems.Application.Employees;

public record SearchEmployeesQuery(string? Term, int Limit = 10) : IRequest<IReadOnlyList<EmployeeLookupDto>>;

public sealed class SearchEmployeesQueryHandler(
    IEmsDbContext db,
    ITenantContext tenant) : IRequestHandler<SearchEmployeesQuery, IReadOnlyList<EmployeeLookupDto>>
{
    public async Task<IReadOnlyList<EmployeeLookupDto>> Handle(SearchEmployeesQuery request, CancellationToken cancellationToken)
    {
        var trimmed = request.Term?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < 2)
            return [];

        var limit = Math.Clamp(request.Limit, 1, 25);
        var pattern = PageQuery.ContainsPattern(trimmed);

        return await db.Employees
            .AsNoTracking()
            .Where(e => e.TenantId == tenant.TenantId && e.IsActive)
            .Where(e =>
                EF.Functions.Like(e.EmployeeCode.ToLower(), pattern)
                || EF.Functions.Like(e.FullName.ToLower(), pattern)
                || EF.Functions.Like((e.Designation ?? "").ToLower(), pattern))
            .OrderBy(e => e.FullName)
            .Take(limit)
            .Select(e => new EmployeeLookupDto(e.EmployeeId, e.EmployeeCode, e.FullName, e.Designation))
            .ToListAsync(cancellationToken);
    }
}
