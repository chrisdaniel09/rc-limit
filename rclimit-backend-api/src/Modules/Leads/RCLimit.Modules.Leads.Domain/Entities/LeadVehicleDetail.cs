namespace RCLimit.Modules.Leads.Domain.Entities;

public class LeadVehicleDetail
{
    public Guid LeadId { get; set; }
    public Guid TenantId { get; set; }
    public string? VehicleClass { get; set; }
    public string? FinancerName { get; set; }
    public string? VehicleMakerName { get; set; }
    public string? VehicleModelName { get; set; }
    public DateOnly? VehiclePurchasedOn { get; set; }
    public int? YearOfManufacture { get; set; }
    public DateOnly? InsuranceUpto { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    public Lead? Lead { get; set; }
}
