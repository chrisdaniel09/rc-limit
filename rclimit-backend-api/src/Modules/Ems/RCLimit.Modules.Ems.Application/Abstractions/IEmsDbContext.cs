using Microsoft.EntityFrameworkCore;
using RCLimit.Modules.Ems.Domain.Entities;

namespace RCLimit.Modules.Ems.Application.Abstractions;

public interface IEmsDbContext
{
    DbSet<Employee> Employees { get; }
    DbSet<UserEmployeeMap> UserEmployeeMaps { get; }
    DbSet<TimeEntry> TimeEntries { get; }

    /// <summary>
    /// Atomically allocates the next per-tenant numeric employee code ('1', '2', '3', ...).
    /// </summary>
    Task<string> AllocateNextEmployeeCodeAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes any overdue open time entries for a single employee using their stored auto_close_at.
    /// </summary>
    Task<int> AutoCloseOverdueForEmployeeAsync(Guid employeeId, DateTime utcNow, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes all overdue open time entries across all tenants (used by the background worker).
    /// </summary>
    Task<int> AutoCloseAllOverdueAsync(DateTime utcNow, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
