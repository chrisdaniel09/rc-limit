using System.Linq.Expressions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.BuildingBlocks.Domain.Paging;
using RCLimit.Modules.Identity.Contracts;
using RCLimit.Modules.Leads.Application.Abstractions;
using RCLimit.Modules.Leads.Domain.Entities;

namespace RCLimit.Modules.Leads.Application.Leads;

/// <summary>
/// Filters for the leads list (docs/ui_ux_specification.md §10.3). Statuses and sources are sets; empty means any.
/// AssignedTo is a user id, or "UNASSIGNED" for leads with no assignee. Created dates are inclusive, in UTC days.
/// InsuranceExpiry accepts EXPIRED, EXPIRING_30, or EXPIRING_60.
/// </summary>
public record LeadListFilter(
    bool AssignedToMe = false,
    IReadOnlyList<string>? Statuses = null,
    string? ProductTypeCode = null,
    IReadOnlyList<string>? Sources = null,
    string? AssignedTo = null,
    DateOnly? CreatedFrom = null,
    DateOnly? CreatedTo = null,
    string? InsuranceExpiry = null)
{
    public const string Unassigned = "UNASSIGNED";
    public const string InsuranceExpired = "EXPIRED";
    public const string InsuranceExpiring30 = "EXPIRING_30";
    public const string InsuranceExpiring60 = "EXPIRING_60";
}

public record GetLeadsQuery(LeadListFilter Filter, PageQuery Paging) : IRequest<PagedResult<LeadDto>>;

public class GetLeadsQueryHandler : IRequestHandler<GetLeadsQuery, PagedResult<LeadDto>>
{
    private static readonly Dictionary<string, Expression<Func<Lead, object?>>> SortMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["applicantName"] = l => l.ApplicantName,
        ["leadSource"] = l => l.LeadSource,
        ["cibilCheckStatus"] = l => l.CibilCheckStatus,
        ["rcCheckStatus"] = l => l.RcCheckStatus,
        ["leadStatus"] = l => l.LeadStatus,
        ["createdAt"] = l => l.CreatedAt,
        ["vehicleClass"] = l => l.VehicleDetail != null ? l.VehicleDetail.VehicleClass : null,
        ["financerName"] = l => l.VehicleDetail != null ? l.VehicleDetail.FinancerName : null,
        ["vehicleMakerName"] = l => l.VehicleDetail != null ? l.VehicleDetail.VehicleMakerName : null,
        ["vehicleModelName"] = l => l.VehicleDetail != null ? l.VehicleDetail.VehicleModelName : null,
        ["vehiclePurchasedOn"] = l => l.VehicleDetail != null ? l.VehicleDetail.VehiclePurchasedOn : null,
        ["yearOfManufacture"] = l => l.VehicleDetail != null ? l.VehicleDetail.YearOfManufacture : null,
        ["insuranceUpto"] = l => l.VehicleDetail != null ? l.VehicleDetail.InsuranceUpto : null,
    };

    private readonly ILeadsDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IIdentityModuleApi _identity;

    public GetLeadsQueryHandler(ILeadsDbContext db, ITenantContext tenant, IIdentityModuleApi identity)
    {
        _db = db;
        _tenant = tenant;
        _identity = identity;
    }

    public async Task<PagedResult<LeadDto>> Handle(GetLeadsQuery request, CancellationToken cancellationToken)
    {
        var paging = request.Paging;
        var pattern = paging.SearchTerm is { } search ? PageQuery.ContainsPattern(search) : null;

        var query = _db.Leads
            .AsNoTracking()
            .Include(l => l.VehicleDetail)
            .Where(l => l.TenantId == _tenant.TenantId)
            .Where(l => pattern == null
                || EF.Functions.Like((l.ApplicantName ?? "").ToLower(), pattern)
                || EF.Functions.Like(l.WhatsappPhoneNumber.ToLower(), pattern)
                || EF.Functions.Like((l.ContactPhone ?? "").ToLower(), pattern)
                || EF.Functions.Like((l.VehicleRegistrationNumber ?? "").ToLower(), pattern)
                || EF.Functions.Like((l.ReferenceNumber ?? "").ToLower(), pattern)
                || (l.VehicleDetail != null && (
                    EF.Functions.Like((l.VehicleDetail.VehicleClass ?? "").ToLower(), pattern)
                    || EF.Functions.Like((l.VehicleDetail.FinancerName ?? "").ToLower(), pattern)
                    || EF.Functions.Like((l.VehicleDetail.VehicleMakerName ?? "").ToLower(), pattern)
                    || EF.Functions.Like((l.VehicleDetail.VehicleModelName ?? "").ToLower(), pattern))));

        var f = request.Filter;
        if (f.AssignedToMe) query = query.Where(l => l.AssignedToUserId == _tenant.UserId);
        if (f.Statuses is { Count: > 0 } statuses) query = query.Where(l => statuses.Contains(l.LeadStatus));
        if (!string.IsNullOrEmpty(f.ProductTypeCode)) query = query.Where(l => l.ProductTypeCode == f.ProductTypeCode);
        if (f.Sources is { Count: > 0 } sources) query = query.Where(l => sources.Contains(l.LeadSource));
        if (f.AssignedTo == LeadListFilter.Unassigned) query = query.Where(l => l.AssignedToUserId == null);
        else if (Guid.TryParse(f.AssignedTo, out var assignee)) query = query.Where(l => l.AssignedToUserId == assignee);
        if (f.CreatedFrom is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(l => l.CreatedAt >= start);
        }
        if (f.CreatedTo is { } to)
        {
            var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(l => l.CreatedAt < end);
        }

        if (!string.IsNullOrWhiteSpace(f.InsuranceExpiry))
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            switch (f.InsuranceExpiry.Trim().ToUpperInvariant())
            {
                case LeadListFilter.InsuranceExpired:
                    query = query.Where(l => l.VehicleDetail != null
                        && l.VehicleDetail.InsuranceUpto != null
                        && l.VehicleDetail.InsuranceUpto < today);
                    break;
                case LeadListFilter.InsuranceExpiring30:
                    var limit30 = today.AddDays(30);
                    query = query.Where(l => l.VehicleDetail != null
                        && l.VehicleDetail.InsuranceUpto != null
                        && l.VehicleDetail.InsuranceUpto >= today
                        && l.VehicleDetail.InsuranceUpto <= limit30);
                    break;
                case LeadListFilter.InsuranceExpiring60:
                    var limit60 = today.AddDays(60);
                    query = query.Where(l => l.VehicleDetail != null
                        && l.VehicleDetail.InsuranceUpto != null
                        && l.VehicleDetail.InsuranceUpto >= today
                        && l.VehicleDetail.InsuranceUpto <= limit60);
                    break;
                default:
                    throw new ValidationException($"Unsupported insuranceExpiry filter '{f.InsuranceExpiry}'.", "INVALID_INSURANCE_EXPIRY");
            }
        }

        var total = await query.CountAsync(cancellationToken);

        IOrderedQueryable<Lead> orderedQuery;
        if (paging.HasSortBy && string.Equals(paging.SortBy!.Trim(), "insuranceUpto", StringComparison.OrdinalIgnoreCase))
        {
            var desc = paging.IsDescending(false);
            orderedQuery = desc
                ? query
                    .OrderBy(l => l.VehicleDetail == null || l.VehicleDetail.InsuranceUpto == null)
                    .ThenByDescending(l => l.VehicleDetail!.InsuranceUpto)
                    .ThenBy(l => l.LeadId)
                : query
                    .OrderBy(l => l.VehicleDetail == null || l.VehicleDetail.InsuranceUpto == null)
                    .ThenBy(l => l.VehicleDetail!.InsuranceUpto)
                    .ThenBy(l => l.LeadId);
        }
        else
        {
            orderedQuery = query.ApplySort(paging, SortMap, ("createdAt", true), l => l.LeadId);
        }

        var leads = await orderedQuery
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var userIds = leads
            .SelectMany(l => new[] { l.ReferredByUserId, l.AssignedToUserId }.Where(id => id.HasValue).Cast<Guid>())
            .Distinct()
            .ToList();

        var usersById = userIds.Count > 0
            ? await _identity.GetUsersByIdsAsync(_tenant.TenantId, userIds, cancellationToken)
            : new Dictionary<Guid, RCLimit.Modules.Identity.Contracts.Dtos.UserSummaryDto>();

        string? ResolveName(Guid? id)
        {
            if (!id.HasValue) return null;
            return usersById.TryGetValue(id.Value, out var u)
                ? u.FullName ?? u.Email ?? id.Value.ToString()
                : null;
        }

        var items = leads.Select(l => new LeadDto(
            l.LeadId,
            l.LeadSource,
            l.ReferredByUserId,
            ResolveName(l.ReferredByUserId),
            l.WhatsappPhoneNumber,
            l.ContactPhone,
            l.ApplicantName,
            l.RequestedLoanAmount,
            l.VehicleRegistrationNumber,
            l.VahanValidationStatus,
            l.LeadStatus,
            l.Notes,
            l.AssignedToUserId,
            ResolveName(l.AssignedToUserId),
            l.CibilCheckStatus,
            l.RcCheckStatus,
            l.CibilScorePreview,
            l.ConvertedCustomerId,
            l.CreatedAt,
            l.ProductTypeCode,
            l.ReferenceNumber,
            l.VehicleDetail?.VehicleClass,
            l.VehicleDetail?.FinancerName,
            l.VehicleDetail?.VehicleMakerName,
            l.VehicleDetail?.VehicleModelName,
            l.VehicleDetail?.VehiclePurchasedOn,
            l.VehicleDetail?.YearOfManufacture,
            l.VehicleDetail?.InsuranceUpto,
            l.ProductDetails)).ToList();

        return new PagedResult<LeadDto>(items, paging.NormalizedPage, paging.NormalizedPageSize, total);
    }
}
