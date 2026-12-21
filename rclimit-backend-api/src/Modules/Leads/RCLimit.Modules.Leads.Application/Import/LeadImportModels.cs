namespace RCLimit.Modules.Leads.Application.Import;

public static class LeadImportDuplicateStrategies
{
    public const string Skip = "SKIP";
    public const string Update = "UPDATE";
}

public static class LeadImportAllocationStatuses
{
    public const string Matched = "MATCHED";
    public const string Ambiguous = "AMBIGUOUS";
    public const string Unmatched = "UNMATCHED";
}

public static class LeadImportRowStatuses
{
    public const string New = "NEW";
    public const string DuplicateExisting = "DUPLICATE_EXISTING";
    public const string DuplicateInFile = "DUPLICATE_IN_FILE";
    public const string Invalid = "INVALID";
}

public sealed record LeadImportAllocationSuggestion(
    string RawValue,
    int RowCount,
    string Status,
    Guid? SuggestedUserId,
    string? SuggestedUserName);

public sealed record LeadImportRowError(
    int RowNumber,
    string? SerialNo,
    string? Reference,
    string? ApplicantName,
    string Reason);

public sealed record LeadImportSampleRow(
    int RowNumber,
    string? SerialNo,
    string? ApplicantName,
    string? Phone,
    string? ReferenceNumber,
    string? Allocation,
    string? VehicleClass,
    string? FinancerName,
    string? VehicleMakerName,
    string? VehicleModelName,
    DateOnly? VehiclePurchasedOn,
    int? YearOfManufacture,
    DateOnly? InsuranceUpto,
    string? Remarks,
    Dictionary<string, string?> ExtraFields,
    string RowStatus);

public sealed record LeadImportPreviewDto(
    string SheetName,
    string ProductTypeCode,
    string ProductTypeLabel,
    bool IsVehicleProduct,
    int TotalRows,
    int ValidNewCount,
    int DuplicateExistingCount,
    int DuplicateInFileCount,
    int InvalidCount,
    List<string> DetectedHeaders,
    List<LeadImportAllocationSuggestion> Allocations,
    List<LeadImportSampleRow> SampleRows,
    List<LeadImportRowError> Errors,
    int TotalErrorCount);

public sealed record LeadImportCommitResultDto(
    int TotalRows,
    int InsertedCount,
    int UpdatedCount,
    int SkippedDuplicateCount,
    int FailedCount,
    List<LeadImportRowError> Errors);

public sealed record LeadImportTemplateResult(
    byte[] Content,
    string FileName);
