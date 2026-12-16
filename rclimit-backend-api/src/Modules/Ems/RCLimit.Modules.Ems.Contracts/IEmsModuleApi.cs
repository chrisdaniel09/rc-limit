using RCLimit.Modules.Ems.Contracts.Dtos;

namespace RCLimit.Modules.Ems.Contracts;

/// <summary>
/// Slim cross-module read contract for future in-process consumers.
/// Identity does not depend on this contract (strict one-way DAG: EMS -> Identity).
/// </summary>
public interface IEmsModuleApi
{
    Task<EmployeeSummaryDto?> GetEmployeeForUserAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, EmployeeSummaryDto>> GetEmployeesForUsersAsync(Guid tenantId, IEnumerable<Guid> userIds, CancellationToken cancellationToken = default);
}
