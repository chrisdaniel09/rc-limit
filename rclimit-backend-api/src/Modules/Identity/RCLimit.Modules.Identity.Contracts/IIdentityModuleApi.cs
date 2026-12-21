using RCLimit.Modules.Identity.Contracts.Dtos;

namespace RCLimit.Modules.Identity.Contracts;

public interface IIdentityModuleApi
{
    Task<UserDto?> GetUserByIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<bool> ValidateUserExistsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<bool> ValidateUserInTenantAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, UserSummaryDto>> GetUsersByIdsAsync(Guid tenantId, IEnumerable<Guid> userIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserSummaryDto>> GetTenantUsersAsync(Guid tenantId, CancellationToken cancellationToken = default);
}
