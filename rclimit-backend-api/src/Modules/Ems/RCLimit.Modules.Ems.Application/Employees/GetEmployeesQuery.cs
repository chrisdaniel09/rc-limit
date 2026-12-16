using System.Linq.Expressions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Paging;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;
using RCLimit.Modules.Ems.Domain.Entities;

namespace RCLimit.Modules.Ems.Application.Employees;

public record GetEmployeesQuery(PageQuery Paging, bool? IsActive = null) : IRequest<PagedResult<EmployeeDto>>;

public sealed class GetEmployeesQueryHandler(
    IEmsDbContext db,
    ITenantContext tenant) : IRequestHandler<GetEmployeesQuery, PagedResult<EmployeeDto>>
{
    private static readonly Dictionary<string, Expression<Func<Employee, object?>>> SortMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["employeeCode"] = e => e.EmployeeCode,
        ["fullName"] = e => e.FullName,
        ["designation"] = e => e.Designation,
        ["department"] = e => e.Department,
        ["dateOfJoining"] = e => e.DateOfJoining,
        ["createdAt"] = e => e.CreatedAt,
        ["isActive"] = e => e.IsActive,
    };

    public async Task<PagedResult<EmployeeDto>> Handle(GetEmployeesQuery request, CancellationToken cancellationToken)
    {
        var paging = request.Paging;
        var pattern = paging.SearchTerm is { } search ? PageQuery.ContainsPattern(search) : null;

        var query = db.Employees
            .AsNoTracking()
            .Where(e => e.TenantId == tenant.TenantId);

        if (request.IsActive is { } isActive)
            query = query.Where(e => e.IsActive == isActive);

        if (pattern is not null)
        {
            query = query.Where(e =>
                EF.Functions.Like(e.EmployeeCode.ToLower(), pattern)
                || EF.Functions.Like(e.FullName.ToLower(), pattern)
                || EF.Functions.Like((e.Email ?? "").ToLower(), pattern)
                || EF.Functions.Like((e.Designation ?? "").ToLower(), pattern)
                || EF.Functions.Like((e.Department ?? "").ToLower(), pattern));
        }

        var total = await query.CountAsync(cancellationToken);

        var employees = await query
            .ApplySort(paging, SortMap, ("fullName", false), e => e.EmployeeId)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var employeeIds = employees.Select(e => e.EmployeeId).ToList();
        var counts = employeeIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await db.UserEmployeeMaps
                .AsNoTracking()
                .Where(m => m.TenantId == tenant.TenantId && employeeIds.Contains(m.EmployeeId))
                .GroupBy(m => m.EmployeeId)
                .Select(g => new { EmployeeId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.EmployeeId, x => x.Count, cancellationToken);

        var items = employees.Select(e => new EmployeeDto(
            e.EmployeeId,
            e.EmployeeCode,
            e.FullName,
            e.Email,
            e.PhoneNumber,
            e.Designation,
            e.Department,
            e.DateOfJoining,
            e.IsActive,
            counts.GetValueOrDefault(e.EmployeeId, 0),
            e.CreatedAt,
            e.UpdatedAt)).ToList();

        return new PagedResult<EmployeeDto>(items, paging.NormalizedPage, paging.NormalizedPageSize, total);
    }
}
