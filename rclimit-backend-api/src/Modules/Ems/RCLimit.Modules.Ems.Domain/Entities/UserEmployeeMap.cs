using RCLimit.BuildingBlocks.Domain;

namespace RCLimit.Modules.Ems.Domain.Entities;

public class UserEmployeeMap : ITenantEntity
{
    public Guid MapId { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public Guid? CreatedBy { get; private set; }

    public Employee Employee { get; private set; } = null!;

    private UserEmployeeMap() { }

    public static UserEmployeeMap Create(Guid tenantId, Guid userId, Guid employeeId, Guid? createdBy)
    {
        return new UserEmployeeMap
        {
            MapId = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = userId,
            EmployeeId = employeeId,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = createdBy
        };
    }
}
