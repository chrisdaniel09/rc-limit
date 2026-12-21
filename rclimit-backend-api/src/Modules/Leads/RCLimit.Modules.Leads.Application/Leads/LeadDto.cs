using System.Text.Json;

namespace RCLimit.Modules.Leads.Application.Leads;

public record LeadVehicleDetailDto(
    string? VehicleClass,
    string? FinancerName,
    string? VehicleMakerName,
    string? VehicleModelName,
    DateOnly? VehiclePurchasedOn,
    int? YearOfManufacture,
    DateOnly? InsuranceUpto);

public record LeadDto(
    Guid LeadId,
    string LeadSource,
    Guid? ReferredByUserId,
    string? ReferredByUserName,
    string WhatsappPhoneNumber,
    string? ContactPhone,
    string? ApplicantName,
    decimal? RequestedLoanAmount,
    string? VehicleRegistrationNumber,
    string VahanValidationStatus,
    string LeadStatus,
    string? Notes,
    Guid? AssignedToUserId,
    string? AssignedToUserName,
    string CibilCheckStatus,
    string RcCheckStatus,
    int? CibilScorePreview,
    Guid? ConvertedCustomerId,
    DateTime CreatedAt,
    string ProductTypeCode,
    string? ReferenceNumber,
    string? VehicleClass = null,
    string? FinancerName = null,
    string? VehicleMakerName = null,
    string? VehicleModelName = null,
    DateOnly? VehiclePurchasedOn = null,
    int? YearOfManufacture = null,
    DateOnly? InsuranceUpto = null,
    Dictionary<string, JsonElement>? ProductDetails = null);
