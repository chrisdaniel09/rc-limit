using Microsoft.EntityFrameworkCore;
using RCLimit.Modules.Identity.Contracts;
using RCLimit.Modules.Identity.Contracts.Dtos;
using RCLimit.Modules.Identity.Infrastructure.Persistence;

namespace RCLimit.Modules.Identity.Infrastructure;

public class IdentityModuleApi : IIdentityModuleApi
{
    private readonly IdentityDbContext _db;

    public IdentityModuleApi(IdentityDbContext db)
    {
        _db = db;
    }

    public async Task<UserDto?> GetUserByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);

        return user is null
            ? null
            : new UserDto(user.UserId, user.TenantId, user.Email, user.FullName);
    }

    public async Task<bool> ValidateUserExistsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await _db.Users.AnyAsync(u => u.UserId == userId, cancellationToken);
    }

    public async Task<bool> ValidateUserInTenantAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default)
    {
        return await _db.Users.AnyAsync(u => u.TenantId == tenantId && u.UserId == userId, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, UserSummaryDto>> GetUsersByIdsAsync(
        Guid tenantId,
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, UserSummaryDto>();

        return await _db.Users
            .AsNoTracking()
            .Where(u => u.TenantId == tenantId && ids.Contains(u.UserId))
            .Select(u => new UserSummaryDto(u.UserId, u.FullName, u.Email))
            .ToDictionaryAsync(u => u.UserId, cancellationToken);
    }

    public async Task<IReadOnlyList<UserSummaryDto>> GetTenantUsersAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        return await _db.Users
            .AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.IsActive)
            .OrderBy(u => u.FullName)
            .Select(u => new UserSummaryDto(u.UserId, u.FullName, u.Email))
            .ToListAsync(cancellationToken);
    }
}
