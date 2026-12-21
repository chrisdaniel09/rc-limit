using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Identity.Contracts;
using RCLimit.Modules.Identity.Contracts.Dtos;
using RCLimit.Modules.Leads.Application.Abstractions;
using RCLimit.Modules.Leads.Application.ProductTypes;
using RCLimit.Modules.Leads.Domain.Entities;
using RCLimit.Modules.Leads.Domain.ValueObjects;

namespace RCLimit.Modules.Leads.Application.Import;

public sealed record GetLeadsImportTemplateQuery(string? ProductTypeCode = null) : IRequest<LeadImportTemplateResult>;

public sealed record PreviewLeadsImportCommand(
    Stream FileStream,
    string? ProductTypeCode = null) : IRequest<LeadImportPreviewDto>;

public sealed record CommitLeadsImportCommand(
    Stream FileStream,
    string? ProductTypeCode = null,
    string? LeadSource = null,
    string? DuplicateStrategy = null,
    IReadOnlyDictionary<string, Guid?>? AllocationMap = null) : IRequest<LeadImportCommitResultDto>;

public sealed class GetLeadsImportTemplateQueryHandler : IRequestHandler<GetLeadsImportTemplateQuery, LeadImportTemplateResult>
{
    private readonly ILeadsDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ILeadExcelService _excel;

    public GetLeadsImportTemplateQueryHandler(ILeadsDbContext db, ITenantContext tenant, ILeadExcelService excel)
    {
        _db = db;
        _tenant = tenant;
        _excel = excel;
    }

    public async Task<LeadImportTemplateResult> Handle(GetLeadsImportTemplateQuery request, CancellationToken cancellationToken)
    {
        var code = ProductTypeRules.NormalizeCode(request.ProductTypeCode ?? "USED_CV");
        var productType = await _db.ProductTypes
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == _tenant.TenantId && p.Code == code && p.IsActive, cancellationToken)
            ?? throw new BusinessRuleException($"Financial requirement '{code}' was not found or is inactive.");

        var isVehicle = LeadImportNormalizer.IsVehicleProduct(productType);
        var bytes = _excel.BuildImportTemplate(productType, isVehicle);
        return new LeadImportTemplateResult(bytes, $"leads-import-template-{code.ToLowerInvariant()}.xlsx");
    }
}

internal sealed record EvaluatedImportRow(
    int RowNumber,
    string? SerialNo,
    string? ApplicantName,
    string? Phone,
    string? ReferenceNumber,
    string? DuplicateKey,
    string? AllocationRaw,
    string? Remarks,
    Dictionary<string, JsonElement> ProductDetails,
    Dictionary<string, string?> ExtraFieldDisplay,
    string? VehicleClass,
    string? FinancerName,
    string? VehicleMakerName,
    string? VehicleModelName,
    DateOnly? VehiclePurchasedOn,
    int? YearOfManufacture,
    DateOnly? InsuranceUpto,
    string RowStatus,
    string? ErrorReason);

internal sealed record EvaluatedWorkbook(
    string SheetName,
    ProductType ProductType,
    bool IsVehicleProduct,
    IReadOnlyList<string> Headers,
    IReadOnlyList<EvaluatedImportRow> Rows,
    IReadOnlyList<UserSummaryDto> TenantUsers,
    IReadOnlyList<LeadImportAllocationSuggestion> AllocationSuggestions);

internal static class LeadImportEvaluator
{
    private const int MaxPreviewSamples = 15;
    private const int MaxPreviewErrors = 100;

    public static async Task<EvaluatedWorkbook> EvaluateAsync(
        ILeadsDbContext db,
        ITenantContext tenant,
        IIdentityModuleApi identity,
        ILeadExcelService excel,
        Stream fileStream,
        string? productTypeCode,
        CancellationToken cancellationToken)
    {
        var code = ProductTypeRules.NormalizeCode(productTypeCode ?? "USED_CV");
        var productType = await db.ProductTypes
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == tenant.TenantId && p.Code == code && p.IsActive, cancellationToken)
            ?? throw new BusinessRuleException($"Financial requirement '{code}' was not found or is inactive.");

        var isVehicle = LeadImportNormalizer.IsVehicleProduct(productType);
        var parsed = excel.ParseLeadsWorkbook(fileStream);

        if (parsed.Rows.Count == 0)
            throw new BusinessRuleException("The uploaded Excel file does not contain any data rows.");

        var tenantUsers = await identity.GetTenantUsersAsync(tenant.TenantId, cancellationToken);

        // Load existing duplicate keys for this tenant in a single query.
        HashSet<string> existingKeys;
        if (isVehicle)
        {
            var refs = await db.Leads
                .AsNoTracking()
                .Where(l => l.TenantId == tenant.TenantId && l.ReferenceNumber != null)
                .Select(l => l.ReferenceNumber!)
                .ToListAsync(cancellationToken);
            existingKeys = new HashSet<string>(refs, StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            var existingLeads = await db.Leads
                .AsNoTracking()
                .Where(l => l.TenantId == tenant.TenantId && l.ProductTypeCode == productType.Code)
                .Select(l => new { l.ReferenceNumber, l.WhatsappPhoneNumber })
                .ToListAsync(cancellationToken);
            existingKeys = new HashSet<string>(
                existingLeads.Select(x => BuildNonVehicleDuplicateKey(x.ReferenceNumber, x.WhatsappPhoneNumber, productType.Code)),
                StringComparer.OrdinalIgnoreCase);
        }

        var seenInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var evaluated = new List<EvaluatedImportRow>(parsed.Rows.Count);
        var allocationCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var allocationDisplay = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawRow in parsed.Rows)
        {
            var row = EvaluateRow(rawRow, productType, isVehicle, existingKeys, seenInFile);
            evaluated.Add(row);

            if (!string.IsNullOrWhiteSpace(row.AllocationRaw))
            {
                var key = row.AllocationRaw.Trim();
                allocationCounts[key] = allocationCounts.GetValueOrDefault(key) + 1;
                allocationDisplay.TryAdd(key, key);
            }
        }

        var suggestions = allocationCounts
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv =>
            {
                var raw = allocationDisplay[kv.Key];
                var (status, userId, userName) = LeadImportNormalizer.MatchAllocation(raw, tenantUsers);
                return new LeadImportAllocationSuggestion(raw, kv.Value, status, userId, userName);
            })
            .ToList();

        return new EvaluatedWorkbook(
            parsed.SheetName,
            productType,
            isVehicle,
            parsed.Headers,
            evaluated,
            tenantUsers,
            suggestions);
    }

    public static LeadImportPreviewDto ToPreviewDto(EvaluatedWorkbook eval)
    {
        var validNew = 0;
        var dupExisting = 0;
        var dupInFile = 0;
        var invalid = 0;
        var errors = new List<LeadImportRowError>();

        foreach (var row in eval.Rows)
        {
            switch (row.RowStatus)
            {
                case LeadImportRowStatuses.New: validNew++; break;
                case LeadImportRowStatuses.DuplicateExisting: dupExisting++; break;
                case LeadImportRowStatuses.DuplicateInFile: dupInFile++; break;
                case LeadImportRowStatuses.Invalid:
                    invalid++;
                    if (errors.Count < MaxPreviewErrors)
                    {
                        errors.Add(new LeadImportRowError(
                            row.RowNumber,
                            row.SerialNo,
                            row.ReferenceNumber ?? row.Phone,
                            row.ApplicantName,
                            row.ErrorReason ?? "Invalid row."));
                    }
                    break;
            }
        }

        var samples = eval.Rows
            .Take(MaxPreviewSamples)
            .Select(r => new LeadImportSampleRow(
                r.RowNumber,
                r.SerialNo,
                r.ApplicantName,
                r.Phone,
                r.ReferenceNumber,
                r.AllocationRaw,
                r.VehicleClass,
                r.FinancerName,
                r.VehicleMakerName,
                r.VehicleModelName,
                r.VehiclePurchasedOn,
                r.YearOfManufacture,
                r.InsuranceUpto,
                r.Remarks,
                r.ExtraFieldDisplay,
                r.RowStatus))
            .ToList();

        return new LeadImportPreviewDto(
            eval.SheetName,
            eval.ProductType.Code,
            eval.ProductType.Label,
            eval.IsVehicleProduct,
            eval.Rows.Count,
            validNew,
            dupExisting,
            dupInFile,
            invalid,
            eval.Headers.ToList(),
            eval.AllocationSuggestions.ToList(),
            samples,
            errors,
            invalid);
    }

    public static string BuildNonVehicleDuplicateKey(string? referenceNumber, string phone, string productTypeCode) =>
        !string.IsNullOrWhiteSpace(referenceNumber)
            ? $"REF:{referenceNumber.Trim().ToUpperInvariant()}"
            : $"PHONE:{phone.Trim()}:{productTypeCode.Trim().ToUpperInvariant()}";

    private static EvaluatedImportRow EvaluateRow(
        RawExcelRow rawRow,
        ProductType productType,
        bool isVehicle,
        HashSet<string> existingKeys,
        HashSet<string> seenInFile)
    {
        var cells = rawRow.Cells;
        var errors = new List<string>();

        var serialNo = LeadImportNormalizer.CleanText(LeadImportNormalizer.GetSerialCell(cells), 30);
        var applicantName = LeadImportNormalizer.CleanText(LeadImportNormalizer.GetOwnerNameCell(cells), 150);
        if (string.IsNullOrWhiteSpace(applicantName))
            errors.Add("Owner / applicant name is required.");

        string? normalizedPhone = null;
        if (LeadImportNormalizer.TryNormalizeIndianMobile(LeadImportNormalizer.GetMobileCell(cells), out var phone, out var phoneError))
            normalizedPhone = phone;
        else
            errors.Add(phoneError!);

        var allocationRaw = LeadImportNormalizer.CleanText(LeadImportNormalizer.GetAllocationCell(cells), 100);
        var remarks = LeadImportNormalizer.CleanText(LeadImportNormalizer.GetRemarksCell(cells), 2000);

        string? vehicleClass = null;
        string? financerName = null;
        string? vehicleMaker = null;
        string? vehicleModel = null;
        DateOnly? purchasedOn = null;
        int? yom = null;
        DateOnly? insuranceUpto = null;

        if (isVehicle)
        {
            vehicleClass = LeadImportNormalizer.CleanText(LeadImportNormalizer.GetVehicleClassCell(cells), 100);
            financerName = LeadImportNormalizer.CleanText(LeadImportNormalizer.GetFinancerCell(cells), 150);
            vehicleMaker = LeadImportNormalizer.CleanText(LeadImportNormalizer.GetMakerCell(cells), 150);
            vehicleModel = LeadImportNormalizer.CleanText(LeadImportNormalizer.GetModelCell(cells), 150);

            if (!LeadImportNormalizer.TryParseDate(LeadImportNormalizer.GetPurchasedOnCell(cells), "Vehicle Purchased On Date", out purchasedOn, out var pErr))
                errors.Add(pErr!);

            if (!LeadImportNormalizer.TryParseYom(LeadImportNormalizer.GetYomCell(cells), out yom, out var yErr))
                errors.Add(yErr!);

            if (!LeadImportNormalizer.TryParseDate(LeadImportNormalizer.GetInsuranceUptoCell(cells), "Insurance Upto", out insuranceUpto, out var iErr))
                errors.Add(iErr!);
        }

        // Populate product_details dynamically from productType.FieldSchema
        var rawDetails = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var extraDisplay = new Dictionary<string, string?>(StringComparer.Ordinal);

        foreach (var field in productType.FieldSchema)
        {
            ExcelCellValue cell;
            if (field.Role == ProductFieldValidator.VehicleRegistrationRole)
            {
                cell = LeadImportNormalizer.GetRegistrationCell(cells);
            }
            else
            {
                var labelKey = LeadImportNormalizer.NormalizeHeader(field.Label);
                var keyKey = LeadImportNormalizer.NormalizeHeader(field.Key);
                var keySpaced = LeadImportNormalizer.NormalizeHeader(field.Key.Replace('_', ' '));
                LeadImportNormalizer.TryGetCell(cells, [labelKey, keyKey, keySpaced], out cell);
            }

            if (!LeadImportNormalizer.TryBuildProductFieldValue(field, cell, out var element, out var display, out var fieldErr))
            {
                errors.Add(fieldErr!);
            }
            else if (element.HasValue)
            {
                rawDetails[field.Key] = element.Value;
                if (field.Role != ProductFieldValidator.VehicleRegistrationRole)
                    extraDisplay[field.Key] = display;
            }
        }

        // Validate against ProductFieldValidator
        Dictionary<string, JsonElement> normalizedDetails = [];
        string? referenceNumber = null;
        if (errors.Count == 0)
        {
            try
            {
                normalizedDetails = ProductFieldValidator.Normalize(productType.FieldSchema, rawDetails);
                referenceNumber = ProductFieldValidator.DeriveReferenceNumber(productType.FieldSchema, normalizedDetails);
            }
            catch (BusinessRuleException ex)
            {
                errors.Add(ex.Message);
            }
        }

        // Fallback registration capture for vehicle products even if registration_number wasn't in schema
        if (isVehicle && referenceNumber is null)
        {
            var rawReg = LeadImportNormalizer.CleanText(LeadImportNormalizer.GetRegistrationCell(cells), 30);
            referenceNumber = LeadImportNormalizer.NormalizeRegistration(rawReg);
        }

        if (errors.Count > 0)
        {
            return new EvaluatedImportRow(
                rawRow.RowNumber, serialNo, applicantName, normalizedPhone, referenceNumber, null,
                allocationRaw, remarks, normalizedDetails, extraDisplay,
                vehicleClass, financerName, vehicleMaker, vehicleModel, purchasedOn, yom, insuranceUpto,
                LeadImportRowStatuses.Invalid, string.Join(" ", errors));
        }

        var dupKey = isVehicle && !string.IsNullOrWhiteSpace(referenceNumber)
            ? referenceNumber!
            : BuildNonVehicleDuplicateKey(referenceNumber, normalizedPhone!, productType.Code);

        string rowStatus;
        if (!seenInFile.Add(dupKey))
            rowStatus = LeadImportRowStatuses.DuplicateInFile;
        else if (existingKeys.Contains(dupKey))
            rowStatus = LeadImportRowStatuses.DuplicateExisting;
        else
            rowStatus = LeadImportRowStatuses.New;

        return new EvaluatedImportRow(
            rawRow.RowNumber, serialNo, applicantName, normalizedPhone, referenceNumber, dupKey,
            allocationRaw, remarks, normalizedDetails, extraDisplay,
            vehicleClass, financerName, vehicleMaker, vehicleModel, purchasedOn, yom, insuranceUpto,
            rowStatus, null);
    }
}

public sealed class PreviewLeadsImportCommandHandler : IRequestHandler<PreviewLeadsImportCommand, LeadImportPreviewDto>
{
    private readonly ILeadsDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IIdentityModuleApi _identity;
    private readonly ILeadExcelService _excel;

    public PreviewLeadsImportCommandHandler(
        ILeadsDbContext db,
        ITenantContext tenant,
        IIdentityModuleApi identity,
        ILeadExcelService excel)
    {
        _db = db;
        _tenant = tenant;
        _identity = identity;
        _excel = excel;
    }

    public async Task<LeadImportPreviewDto> Handle(PreviewLeadsImportCommand request, CancellationToken cancellationToken)
    {
        var evaluated = await LeadImportEvaluator.EvaluateAsync(
            _db, _tenant, _identity, _excel, request.FileStream, request.ProductTypeCode, cancellationToken);

        return LeadImportEvaluator.ToPreviewDto(evaluated);
    }
}

public sealed class CommitLeadsImportCommandHandler : IRequestHandler<CommitLeadsImportCommand, LeadImportCommitResultDto>
{
    private const int BatchSize = 500;

    private readonly ILeadsDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IIdentityModuleApi _identity;
    private readonly ILeadExcelService _excel;

    public CommitLeadsImportCommandHandler(
        ILeadsDbContext db,
        ITenantContext tenant,
        IIdentityModuleApi identity,
        ILeadExcelService excel)
    {
        _db = db;
        _tenant = tenant;
        _identity = identity;
        _excel = excel;
    }

    public async Task<LeadImportCommitResultDto> Handle(CommitLeadsImportCommand request, CancellationToken cancellationToken)
    {
        var strategy = string.IsNullOrWhiteSpace(request.DuplicateStrategy)
            ? LeadImportDuplicateStrategies.Skip
            : request.DuplicateStrategy.Trim().ToUpperInvariant();

        if (strategy is not (LeadImportDuplicateStrategies.Skip or LeadImportDuplicateStrategies.Update))
            throw new ValidationException($"Unsupported duplicate strategy '{request.DuplicateStrategy}'. Use SKIP or UPDATE.", "INVALID_DUPLICATE_STRATEGY");

        var leadSource = string.IsNullOrWhiteSpace(request.LeadSource)
            ? "EXCEL_IMPORT"
            : request.LeadSource.Trim().ToUpperInvariant();
        if (leadSource.Length > 30)
            throw new ValidationException("Lead source must be 30 characters or fewer.", "INVALID_LEAD_SOURCE");

        var evaluated = await LeadImportEvaluator.EvaluateAsync(
            _db, _tenant, _identity, _excel, request.FileStream, request.ProductTypeCode, cancellationToken);

        var validUserIds = evaluated.TenantUsers.Select(u => u.UserId).ToHashSet();

        // Build final allocation resolution map (case-insensitive raw allocation -> userId?)
        var resolvedAllocations = new Dictionary<string, Guid?>(StringComparer.OrdinalIgnoreCase);
        foreach (var suggestion in evaluated.AllocationSuggestions)
        {
            resolvedAllocations[suggestion.RawValue] = suggestion.SuggestedUserId;
        }

        if (request.AllocationMap is not null)
        {
            foreach (var (rawKey, userId) in request.AllocationMap)
            {
                if (userId.HasValue && !validUserIds.Contains(userId.Value))
                    throw new BusinessRuleException($"Assigned user '{userId.Value}' is not an active member of this tenant.");
                resolvedAllocations[rawKey.Trim()] = userId;
            }
        }

        var errors = new List<LeadImportRowError>();
        var rowsToInsert = new List<EvaluatedImportRow>();
        var rowsToUpdate = new List<EvaluatedImportRow>();
        var skippedDuplicates = 0;

        foreach (var row in evaluated.Rows)
        {
            switch (row.RowStatus)
            {
                case LeadImportRowStatuses.New:
                    rowsToInsert.Add(row);
                    break;
                case LeadImportRowStatuses.DuplicateExisting:
                    if (strategy == LeadImportDuplicateStrategies.Update)
                        rowsToUpdate.Add(row);
                    else
                        skippedDuplicates++;
                    break;
                case LeadImportRowStatuses.DuplicateInFile:
                    skippedDuplicates++;
                    break;
                case LeadImportRowStatuses.Invalid:
                    errors.Add(new LeadImportRowError(
                        row.RowNumber,
                        row.SerialNo,
                        row.ReferenceNumber ?? row.Phone,
                        row.ApplicantName,
                        row.ErrorReason ?? "Invalid row."));
                    break;
            }
        }

        var now = DateTime.UtcNow;
        var insertedCount = 0;
        var updatedCount = 0;

        await _db.ExecuteInTransactionAsync(async ct =>
        {
            // 1. Insert new leads in chunks
            for (var i = 0; i < rowsToInsert.Count; i += BatchSize)
            {
                var chunk = rowsToInsert.Skip(i).Take(BatchSize).ToList();
                foreach (var row in chunk)
                {
                    Guid? assignedUserId = null;
                    if (!string.IsNullOrWhiteSpace(row.AllocationRaw)
                        && resolvedAllocations.TryGetValue(row.AllocationRaw.Trim(), out var mappedId))
                    {
                        assignedUserId = mappedId;
                    }

                    var leadId = Guid.NewGuid();
                    var lead = new Lead
                    {
                        LeadId = leadId,
                        TenantId = _tenant.TenantId,
                        LeadSource = leadSource,
                        WhatsappPhoneNumber = row.Phone!,
                        ApplicantName = row.ApplicantName,
                        ProductTypeCode = evaluated.ProductType.Code,
                        ProductDetails = row.ProductDetails,
                        ReferenceNumber = row.ReferenceNumber,
                        VehicleRegistrationNumber = evaluated.IsVehicleProduct ? row.ReferenceNumber : null,
                        LeadStatus = "NEW",
                        Notes = row.Remarks,
                        AssignedToUserId = assignedUserId,
                        AssignedAt = assignedUserId.HasValue ? now : null,
                        CreatedAt = now,
                    };

                    if (evaluated.IsVehicleProduct && HasAnyVehicleDetail(row))
                    {
                        lead.VehicleDetail = new LeadVehicleDetail
                        {
                            LeadId = leadId,
                            TenantId = _tenant.TenantId,
                            VehicleClass = row.VehicleClass,
                            FinancerName = row.FinancerName,
                            VehicleMakerName = row.VehicleMakerName,
                            VehicleModelName = row.VehicleModelName,
                            VehiclePurchasedOn = row.VehiclePurchasedOn,
                            YearOfManufacture = row.YearOfManufacture,
                            InsuranceUpto = row.InsuranceUpto,
                            CreatedAt = now,
                        };
                    }

                    _db.Leads.Add(lead);
                    insertedCount++;
                }

                await _db.SaveChangesAsync(ct);
                _db.ClearChangeTracker();
            }

            // 2. Update existing open leads when DuplicateStrategy == UPDATE
            if (rowsToUpdate.Count > 0)
            {
                for (var i = 0; i < rowsToUpdate.Count; i += BatchSize)
                {
                    var chunk = rowsToUpdate.Skip(i).Take(BatchSize).ToList();
                    List<Lead> existingLeads;

                    if (evaluated.IsVehicleProduct)
                    {
                        var refs = chunk
                            .Where(r => !string.IsNullOrWhiteSpace(r.ReferenceNumber))
                            .Select(r => r.ReferenceNumber!)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToList();

                        existingLeads = await _db.Leads
                            .Include(l => l.VehicleDetail)
                            .Where(l => l.TenantId == _tenant.TenantId
                                && l.ReferenceNumber != null
                                && refs.Contains(l.ReferenceNumber))
                            .ToListAsync(ct);
                    }
                    else
                    {
                        var phones = chunk
                            .Where(r => !string.IsNullOrWhiteSpace(r.Phone))
                            .Select(r => r.Phone!)
                            .Distinct()
                            .ToList();

                        existingLeads = await _db.Leads
                            .Include(l => l.VehicleDetail)
                            .Where(l => l.TenantId == _tenant.TenantId
                                && l.ProductTypeCode == evaluated.ProductType.Code
                                && phones.Contains(l.WhatsappPhoneNumber))
                            .ToListAsync(ct);
                    }

                    var byKey = new Dictionary<string, Lead>(StringComparer.OrdinalIgnoreCase);
                    foreach (var existing in existingLeads)
                    {
                        var key = evaluated.IsVehicleProduct && !string.IsNullOrWhiteSpace(existing.ReferenceNumber)
                            ? existing.ReferenceNumber!
                            : LeadImportEvaluator.BuildNonVehicleDuplicateKey(existing.ReferenceNumber, existing.WhatsappPhoneNumber, existing.ProductTypeCode);
                        // Prefer updating an open lead if multiple exist for the same key
                        if (!byKey.TryGetValue(key, out var current) || IsLocked(current))
                            byKey[key] = existing;
                    }

                    foreach (var row in chunk)
                    {
                        if (row.DuplicateKey is null || !byKey.TryGetValue(row.DuplicateKey, out var existing) || IsLocked(existing))
                        {
                            skippedDuplicates++;
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(row.ApplicantName))
                            existing.ApplicantName = row.ApplicantName;
                        if (!string.IsNullOrWhiteSpace(row.Phone))
                            existing.WhatsappPhoneNumber = row.Phone;
                        if (!string.IsNullOrWhiteSpace(row.Remarks))
                            existing.Notes = row.Remarks;

                        if (!string.IsNullOrWhiteSpace(row.AllocationRaw)
                            && resolvedAllocations.TryGetValue(row.AllocationRaw.Trim(), out var mappedId)
                            && mappedId.HasValue)
                        {
                            existing.AssignedToUserId = mappedId.Value;
                            existing.AssignedAt = now;
                        }

                        foreach (var (k, v) in row.ProductDetails)
                            existing.ProductDetails[k] = v;

                        if (evaluated.IsVehicleProduct && HasAnyVehicleDetail(row))
                        {
                            if (existing.VehicleDetail is null)
                            {
                                existing.VehicleDetail = new LeadVehicleDetail
                                {
                                    LeadId = existing.LeadId,
                                    TenantId = _tenant.TenantId,
                                    VehicleClass = row.VehicleClass,
                                    FinancerName = row.FinancerName,
                                    VehicleMakerName = row.VehicleMakerName,
                                    VehicleModelName = row.VehicleModelName,
                                    VehiclePurchasedOn = row.VehiclePurchasedOn,
                                    YearOfManufacture = row.YearOfManufacture,
                                    InsuranceUpto = row.InsuranceUpto,
                                    CreatedAt = now,
                                };
                            }
                            else
                            {
                                existing.VehicleDetail.VehicleClass = row.VehicleClass ?? existing.VehicleDetail.VehicleClass;
                                existing.VehicleDetail.FinancerName = row.FinancerName ?? existing.VehicleDetail.FinancerName;
                                existing.VehicleDetail.VehicleMakerName = row.VehicleMakerName ?? existing.VehicleDetail.VehicleMakerName;
                                existing.VehicleDetail.VehicleModelName = row.VehicleModelName ?? existing.VehicleDetail.VehicleModelName;
                                existing.VehicleDetail.VehiclePurchasedOn = row.VehiclePurchasedOn ?? existing.VehicleDetail.VehiclePurchasedOn;
                                existing.VehicleDetail.YearOfManufacture = row.YearOfManufacture ?? existing.VehicleDetail.YearOfManufacture;
                                existing.VehicleDetail.InsuranceUpto = row.InsuranceUpto ?? existing.VehicleDetail.InsuranceUpto;
                                existing.VehicleDetail.UpdatedAt = now;
                            }
                        }

                        existing.UpdatedAt = now;
                        updatedCount++;
                    }

                    await _db.SaveChangesAsync(ct);
                    _db.ClearChangeTracker();
                }
            }
        }, cancellationToken);

        return new LeadImportCommitResultDto(
            evaluated.Rows.Count,
            insertedCount,
            updatedCount,
            skippedDuplicates,
            errors.Count,
            errors);
    }

    private static bool IsLocked(Lead lead) =>
        lead.ConvertedCustomerId.HasValue || string.Equals(lead.LeadStatus, "CONVERTED", StringComparison.OrdinalIgnoreCase);

    private static bool HasAnyVehicleDetail(EvaluatedImportRow row) =>
        row.VehicleClass is not null
        || row.FinancerName is not null
        || row.VehicleMakerName is not null
        || row.VehicleModelName is not null
        || row.VehiclePurchasedOn.HasValue
        || row.YearOfManufacture.HasValue
        || row.InsuranceUpto.HasValue;
}
