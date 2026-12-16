using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Paging;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;
using RCLimit.Modules.Ems.Domain.Entities;
using RCLimit.Modules.Identity.Contracts;

namespace RCLimit.Modules.Ems.Application.TimeTracking;

public record GetTimeEntriesQuery(
    PageQuery Paging,
    Guid? EmployeeId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    string? Status = null) : IRequest<PagedResult<TimeEntryDto>>;

public sealed class GetTimeEntriesQueryHandler(
    IEmsDbContext db,
    ITenantContext tenant,
    IIdentityModuleApi identity) : IRequestHandler<GetTimeEntriesQuery, PagedResult<TimeEntryDto>>
{
    public async Task<PagedResult<TimeEntryDto>> Handle(GetTimeEntriesQuery request, CancellationToken cancellationToken)
    {
        var query = db.TimeEntries
            .AsNoTracking()
            .Include(t => t.Employee)
            .Where(t => t.TenantId == tenant.TenantId);

        if (request.EmployeeId is { } employeeId)
            query = query.Where(t => t.EmployeeId == employeeId);
        if (request.FromDate is { } from)
            query = query.Where(t => t.LocalDate >= from);
        if (request.ToDate is { } to)
            query = query.Where(t => t.LocalDate <= to);

        var statusFilter = request.Status?.Trim().ToUpperInvariant();
        query = statusFilter switch
        {
            "OPEN" => query.Where(t => t.TimeOutAt == null),
            "CLOSED" => query.Where(t => t.CloseReason == TimeEntryCloseReasons.Manual),
            "AUTO_CLOSED" => query.Where(t => t.CloseReason == TimeEntryCloseReasons.AutoDayEnd),
            _ => query
        };

        var total = await query.CountAsync(cancellationToken);

        var paging = request.Paging;
        var rows = await query
            .OrderByDescending(t => t.LocalDate)
            .ThenByDescending(t => t.TimeInAt)
            .ThenByDescending(t => t.TimeEntryId)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var actorIds = rows
            .SelectMany(r => r.ClosedByUserId is { } closer
                ? new[] { r.RecordedByUserId, closer }
                : new[] { r.RecordedByUserId })
            .Distinct()
            .ToList();

        var users = await identity.GetUsersByIdsAsync(tenant.TenantId, actorIds, cancellationToken);

        var items = rows.Select(r => TimeEntryMapper.ToDto(r, r.Employee, users)).ToList();
        return new PagedResult<TimeEntryDto>(items, paging.NormalizedPage, paging.NormalizedPageSize, total);
    }
}
