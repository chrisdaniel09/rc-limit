using Microsoft.EntityFrameworkCore;
using RCLimit.Modules.Ems.Contracts;
using RCLimit.Modules.Ems.Contracts.Dtos;
using RCLimit.Modules.Ems.Infrastructure.Persistence;

namespace RCLimit.Modules.Ems.Infrastructure.ModuleApis;

public sealed class EmsModuleApi(EmsDbContext db) : IEmsModuleApi
{
    public async Task<EmployeeSummaryDto?> GetEmployeeForUserAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default)
    {
        return await db.UserEmployeeMaps
            .AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.UserId == userId)
            .Select(m => new EmployeeSummaryDto(
                m.Employee.EmployeeId,
                m.Employee.EmployeeCode,
                m.Employee.FullName,
                m.Employee.IsActive))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, EmployeeSummaryDto>> GetEmployeesForUsersAsync(
        Guid tenantId,
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, EmployeeSummaryDto>();

        return await db.UserEmployeeMaps
            .AsNoTracking()
            .Where(m => m.TenantId == tenantId && ids.Contains(m.UserId))
            .Select(m => new
            {
                m.UserId,
                Employee = new EmployeeSummaryDto(
                    m.Employee.EmployeeId,
                    m.Employee.EmployeeCode,
                    m.Employee.FullName,
                    m.Employee.IsActive)
            })
            .ToDictionaryAsync(x => x.UserId, x => x.Employee, cancellationToken);
    }
}
