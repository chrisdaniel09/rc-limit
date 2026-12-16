namespace RCLimit.Modules.Ems.Domain.Entities;

public class EmployeeCodeSequence
{
    public Guid TenantId { get; private set; }
    public long NextValue { get; private set; }

    private EmployeeCodeSequence() { }
}
