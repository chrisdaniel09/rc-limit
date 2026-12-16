using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.BuildingBlocks.Domain.Paging;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;

namespace RCLimit.Modules.Ems.Application.TimeTracking;

public record GetMyTimeEntriesQuery(
    Guid UserId,
    PageQuery Paging,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null) : IRequest<PagedResult<TimeEntryDto>>;

public sealed class GetMyTimeEntriesQueryHandler(
    IEmsDbContext db,
    ITenantContext tenant) : IRequestHandler<GetMyTimeEntriesQuery, PagedResult<TimeEntryDto>>
{
    public async Task<PagedResult<TimeEntryDto>> Handle(GetMyTimeEntriesQuery request, CancellationToken cancellationToken)
    {
        var mapping = await db.UserEmployeeMaps
            .AsNoTracking()
            .Include(m => m.Employee)
            .FirstOrDefaultAsync(m => m.TenantId == tenant.TenantId && m.UserId == request.UserId, cancellationToken)
            ?? throw new BusinessRuleException("Your account is not linked to an employee record.", "NOT_AN_EMPLOYEE");

        await db.AutoCloseOverdueForEmployeeAsync(mapping.EmployeeId, DateTime.UtcNow, cancellationToken);

        var query = db.TimeEntries
            .AsNoTracking()
            .Where(t => t.TenantId == tenant.TenantId && t.EmployeeId == mapping.EmployeeId);

        if (request.FromDate is { } from)
            query = query.Where(t => t.LocalDate >= from);
        if (request.ToDate is { } to)
            query = query.Where(t => t.LocalDate <= to);

        var total = await query.CountAsync(cancellationToken);

        var paging = request.Paging;
        var rows = await query
            .OrderByDescending(t => t.LocalDate)
            .ThenByDescending(t => t.TimeInAt)
            .ThenByDescending(t => t.TimeEntryId)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => TimeEntryMapper.ToDto(r, mapping.Employee)).ToList();
        return new PagedResult<TimeEntryDto>(items, paging.NormalizedPage, paging.NormalizedPageSize, total);
    }
}
