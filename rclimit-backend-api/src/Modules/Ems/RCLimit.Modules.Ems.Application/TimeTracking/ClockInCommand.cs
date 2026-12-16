using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Application.Policies;
using RCLimit.Modules.Ems.Contracts.Dtos;
using RCLimit.Modules.Ems.Domain.Entities;
using RCLimit.Modules.Ems.Domain.Rules;

namespace RCLimit.Modules.Ems.Application.TimeTracking;

public record ClockInCommand(Guid UserId, string? IpAddress) : IRequest<TimeEntryDto>;

public sealed class ClockInCommandHandler(
    IEmsDbContext db,
    ITenantContext tenant,
    ITenantTimeZoneProvider timeZones,
    ITimeEntryPolicy policy) : IRequestHandler<ClockInCommand, TimeEntryDto>
{
    public async Task<TimeEntryDto> Handle(ClockInCommand request, CancellationToken cancellationToken)
    {
        var mapping = await db.UserEmployeeMaps
            .AsNoTracking()
            .Include(m => m.Employee)
            .FirstOrDefaultAsync(m => m.TenantId == tenant.TenantId && m.UserId == request.UserId, cancellationToken)
            ?? throw new BusinessRuleException("Your account is not linked to an employee record.", "NOT_AN_EMPLOYEE");

        if (!mapping.Employee.IsActive)
            throw new BusinessRuleException("Your employee profile is inactive. Contact an administrator.", "EMPLOYEE_INACTIVE");

        var nowUtc = DateTime.UtcNow;

        // Safety net: close any expired entry from a previous day before checking open state.
        await db.AutoCloseOverdueForEmployeeAsync(mapping.EmployeeId, nowUtc, cancellationToken);

        var hasOpen = await db.TimeEntries
            .AnyAsync(t => t.TenantId == tenant.TenantId && t.EmployeeId == mapping.EmployeeId && t.TimeOutAt == null, cancellationToken);

        if (hasOpen)
            throw new BusinessRuleException("You are already clocked in.", "ALREADY_CLOCKED_IN");

        await policy.EvaluateAsync(
            new TimeEntryContext(tenant.TenantId, mapping.EmployeeId, request.UserId, request.IpAddress, TimeEntryAction.ClockIn),
            cancellationToken);

        var timeZoneId = await timeZones.GetTimeZoneIdAsync(tenant.TenantId, cancellationToken);
        var (localDate, autoCloseAtUtc) = TenantDayBoundary.ComputeForClockIn(nowUtc, timeZoneId);

        var entry = TimeEntry.ClockIn(
            tenant.TenantId,
            mapping.EmployeeId,
            request.UserId,
            nowUtc,
            localDate,
            autoCloseAtUtc,
            request.IpAddress);

        db.TimeEntries.Add(entry);
        await db.SaveChangesAsync(cancellationToken);

        return TimeEntryMapper.ToDto(entry, mapping.Employee);
    }
}
