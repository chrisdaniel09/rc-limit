using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Contracts.Dtos;
using RCLimit.Modules.Ems.Domain.Rules;

namespace RCLimit.Modules.Ems.Application.TimeTracking;

public record GetMyTimeStatusQuery(Guid UserId) : IRequest<MyTimeStatusDto>;

public sealed class GetMyTimeStatusQueryHandler(
    IEmsDbContext db,
    ITenantContext tenant,
    ITenantTimeZoneProvider timeZones) : IRequestHandler<GetMyTimeStatusQuery, MyTimeStatusDto>
{
    public async Task<MyTimeStatusDto> Handle(GetMyTimeStatusQuery request, CancellationToken cancellationToken)
    {
        var mapping = await db.UserEmployeeMaps
            .AsNoTracking()
            .Include(m => m.Employee)
            .FirstOrDefaultAsync(m => m.TenantId == tenant.TenantId && m.UserId == request.UserId, cancellationToken)
            ?? throw new BusinessRuleException("Your account is not linked to an employee record.", "NOT_AN_EMPLOYEE");

        var nowUtc = DateTime.UtcNow;

        // Lazy safety net so a user never sees a stale previous-day open entry after midnight.
        await db.AutoCloseOverdueForEmployeeAsync(mapping.EmployeeId, nowUtc, cancellationToken);

        var timeZoneId = await timeZones.GetTimeZoneIdAsync(tenant.TenantId, cancellationToken);
        var today = TenantDayBoundary.GetLocalDate(nowUtc, timeZoneId);

        var entries = await db.TimeEntries
            .AsNoTracking()
            .Where(t =>
                t.TenantId == tenant.TenantId
                && t.EmployeeId == mapping.EmployeeId
                && (t.LocalDate == today || t.TimeOutAt == null))
            .OrderByDescending(t => t.TimeInAt)
            .ToListAsync(cancellationToken);

        var openEntry = entries.FirstOrDefault(e => e.IsOpen);
        var todayEntries = entries.Where(e => e.LocalDate == today).ToList();

        var todayWorkedSeconds = todayEntries.Sum(e => (long)e.GetCountedDuration(nowUtc).TotalSeconds);
        var todayAutoClosedCount = todayEntries.Count(e => e.IsAutoClosed);

        return new MyTimeStatusDto(
            new EmployeeSummaryDto(
                mapping.Employee.EmployeeId,
                mapping.Employee.EmployeeCode,
                mapping.Employee.FullName,
                mapping.Employee.IsActive),
            timeZoneId,
            today,
            openEntry is not null,
            openEntry is null ? null : TimeEntryMapper.ToDto(openEntry, mapping.Employee),
            todayWorkedSeconds,
            todayAutoClosedCount);
    }
}
