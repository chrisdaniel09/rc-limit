using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Application.Policies;
using RCLimit.Modules.Ems.Contracts.Dtos;

namespace RCLimit.Modules.Ems.Application.TimeTracking;

public record ClockOutCommand(Guid UserId, string? IpAddress) : IRequest<TimeEntryDto>;

public sealed class ClockOutCommandHandler(
    IEmsDbContext db,
    ITenantContext tenant,
    ITimeEntryPolicy policy) : IRequestHandler<ClockOutCommand, TimeEntryDto>
{
    public async Task<TimeEntryDto> Handle(ClockOutCommand request, CancellationToken cancellationToken)
    {
        var mapping = await db.UserEmployeeMaps
            .AsNoTracking()
            .Include(m => m.Employee)
            .FirstOrDefaultAsync(m => m.TenantId == tenant.TenantId && m.UserId == request.UserId, cancellationToken)
            ?? throw new BusinessRuleException("Your account is not linked to an employee record.", "NOT_AN_EMPLOYEE");

        var nowUtc = DateTime.UtcNow;

        // Safety net: close any expired entry from a previous day before looking for an active session.
        await db.AutoCloseOverdueForEmployeeAsync(mapping.EmployeeId, nowUtc, cancellationToken);

        var openEntry = await db.TimeEntries
            .FirstOrDefaultAsync(t =>
                t.TenantId == tenant.TenantId
                && t.EmployeeId == mapping.EmployeeId
                && t.TimeOutAt == null,
                cancellationToken)
            ?? throw new BusinessRuleException("You are not currently clocked in.", "NOT_CLOCKED_IN");

        await policy.EvaluateAsync(
            new TimeEntryContext(tenant.TenantId, mapping.EmployeeId, request.UserId, request.IpAddress, TimeEntryAction.ClockOut),
            cancellationToken);

        openEntry.ClockOutManual(nowUtc, request.UserId, request.IpAddress);
        await db.SaveChangesAsync(cancellationToken);

        return TimeEntryMapper.ToDto(openEntry, mapping.Employee);
    }
}
