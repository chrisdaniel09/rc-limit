using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Ems.Application.Abstractions;

namespace RCLimit.Modules.Ems.Application.UserLinks;

public record UnlinkUserFromEmployeeCommand(Guid UserId) : IRequest;

public sealed class UnlinkUserFromEmployeeCommandHandler(
    IEmsDbContext db,
    ITenantContext tenant) : IRequestHandler<UnlinkUserFromEmployeeCommand>
{
    public async Task Handle(UnlinkUserFromEmployeeCommand request, CancellationToken cancellationToken)
    {
        var mapping = await db.UserEmployeeMaps
            .FirstOrDefaultAsync(m => m.TenantId == tenant.TenantId && m.UserId == request.UserId, cancellationToken);

        if (mapping is null)
            return;

        // Lazily auto-close expired entries so a forgotten previous-day entry does not block unlinking.
        await db.AutoCloseOverdueForEmployeeAsync(mapping.EmployeeId, DateTime.UtcNow, cancellationToken);

        var hasOpenEntryByUser = await db.TimeEntries
            .AnyAsync(t =>
                t.TenantId == tenant.TenantId
                && t.EmployeeId == mapping.EmployeeId
                && t.RecordedByUserId == request.UserId
                && t.TimeOutAt == null,
                cancellationToken);

        if (hasOpenEntryByUser)
        {
            throw new BusinessRuleException(
                "Cannot unlink this user while they have an open time-tracking session. Have them clock out first.",
                "OPEN_TIME_ENTRY_EXISTS");
        }

        db.UserEmployeeMaps.Remove(mapping);
        await db.SaveChangesAsync(cancellationToken);
    }
}
