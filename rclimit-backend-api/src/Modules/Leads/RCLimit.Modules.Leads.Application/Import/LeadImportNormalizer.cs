using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RCLimit.BuildingBlocks.Domain.Validation;
using RCLimit.Modules.Identity.Contracts.Dtos;
using RCLimit.Modules.Leads.Application.ProductTypes;
using RCLimit.Modules.Leads.Domain.Entities;
using RCLimit.Modules.Leads.Domain.ValueObjects;

namespace RCLimit.Modules.Leads.Application.Import;

public static partial class LeadImportNormalizer
{
    private static readonly string[] SerialAliases = ["s. no", "s.no", "s no", "sr no", "sr. no", "serial no", "serial number", "#"];
    private static readonly string[] OwnerNameAliases = ["owner name", "applicant name", "customer name", "name"];
    private static readonly string[] MobileAliases = ["vehicle owner mobile number", "mobile number", "whatsapp phone number", "whatsapp number", "whatsapp", "phone number", "phone", "mobile"];
    private static readonly string[] RegistrationAliases = ["vehicle registration number", "registration number", "reg no", "reg. no", "vehicle no", "vehicle number", "rc no"];
    private static readonly string[] VehicleClassAliases = ["vehicle class", "class"];
    private static readonly string[] FinancerAliases = ["financer name", "financier name", "financer", "financier"];
    private static readonly string[] MakerAliases = ["vehicle maker name", "maker name", "vehicle make", "make", "maker"];
    private static readonly string[] ModelAliases = ["vehicle model name", "model name", "vehicle model", "model"];
    private static readonly string[] PurchasedOnAliases = ["vehicle purchased on date", "purchased on", "purchase date", "vehicle purchase date", "purchased on date"];
    private static readonly string[] YomAliases = ["yom", "year of manufacture", "manufacture year", "mfg year", "year"];
    private static readonly string[] InsuranceUptoAliases = ["insurance upto", "insurance up to", "insurance expiry", "insurance expiry date", "insurance valid upto"];
    private static readonly string[] AllocationAliases = ["allocation", "assigned to", "assignee"];
    private static readonly string[] RemarksAliases = ["remarks", "remark", "notes", "note"];

    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd",
        "M/d/yyyy",
        "MM/dd/yyyy",
        "d/M/yyyy",
        "dd/MM/yyyy",
        "d-M-yyyy",
        "dd-MM-yyyy",
        "M-d-yyyy",
        "d-MMM-yyyy",
        "dd-MMM-yyyy",
        "d MMM yyyy",
        "dd MMM yyyy",
        "yyyy/MM/dd",
    ];

    public static bool IsVehicleProduct(ProductType productType) =>
        string.Equals(productType.Code, "USED_CV", StringComparison.OrdinalIgnoreCase)
        || string.Equals(productType.Code, "NEW_CV", StringComparison.OrdinalIgnoreCase)
        || productType.FieldSchema.Any(f => f.Role == ProductFieldValidator.VehicleRegistrationRole);

    public static string NormalizeHeader(string header) =>
        MultiSpaceRegex().Replace(header.Trim(), " ").ToLowerInvariant();

    public static bool TryGetCell(IReadOnlyDictionary<string, ExcelCellValue> cells, IEnumerable<string> aliases, out ExcelCellValue value)
    {
        foreach (var alias in aliases)
        {
            if (cells.TryGetValue(alias, out value))
                return true;
        }

        value = default;
        return false;
    }

    public static ExcelCellValue GetSerialCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, SerialAliases, out var v) ? v : default;

    public static ExcelCellValue GetOwnerNameCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, OwnerNameAliases, out var v) ? v : default;

    public static ExcelCellValue GetMobileCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, MobileAliases, out var v) ? v : default;

    public static ExcelCellValue GetRegistrationCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, RegistrationAliases, out var v) ? v : default;

    public static ExcelCellValue GetVehicleClassCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, VehicleClassAliases, out var v) ? v : default;

    public static ExcelCellValue GetFinancerCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, FinancerAliases, out var v) ? v : default;

    public static ExcelCellValue GetMakerCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, MakerAliases, out var v) ? v : default;

    public static ExcelCellValue GetModelCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, ModelAliases, out var v) ? v : default;

    public static ExcelCellValue GetPurchasedOnCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, PurchasedOnAliases, out var v) ? v : default;

    public static ExcelCellValue GetYomCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, YomAliases, out var v) ? v : default;

    public static ExcelCellValue GetInsuranceUptoCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, InsuranceUptoAliases, out var v) ? v : default;

    public static ExcelCellValue GetAllocationCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, AllocationAliases, out var v) ? v : default;

    public static ExcelCellValue GetRemarksCell(IReadOnlyDictionary<string, ExcelCellValue> cells) =>
        TryGetCell(cells, RemarksAliases, out var v) ? v : default;

    public static string? CleanText(ExcelCellValue cell, int? maxLength = null)
    {
        if (cell.IsEmpty)
            return null;

        var text = cell.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text) && cell.Number.HasValue)
            text = cell.Number.Value.ToString("0.############################", CultureInfo.InvariantCulture);

        if (string.IsNullOrWhiteSpace(text))
            return null;

        text = MultiSpaceRegex().Replace(text, " ");
        if (maxLength.HasValue && text.Length > maxLength.Value)
            text = text[..maxLength.Value];

        return text;
    }

    public static string? NormalizeRegistration(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        return Regex.Replace(raw.Trim().ToUpperInvariant(), @"[\s\-]+", "");
    }

    public static bool TryNormalizeIndianMobile(ExcelCellValue cell, out string normalized, out string? error)
    {
        normalized = string.Empty;
        error = null;

        string raw;
        if (cell.Number.HasValue && Math.Abs(cell.Number.Value % 1) < 1e-9)
        {
            raw = ((long)Math.Round(cell.Number.Value)).ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            raw = cell.Text?.Trim() ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "Mobile number is required.";
            return false;
        }

        // Remove spaces, hyphens, dots, parentheses
        var compact = Regex.Replace(raw, @"[\s\-\.\(\)]+", "");
        if (compact.StartsWith('+'))
        {
            // Keep leading +
        }
        else if (compact.StartsWith("0091", StringComparison.Ordinal) && compact.Length == 14)
        {
            compact = "+91" + compact[4..];
        }
        else if (compact.StartsWith("91", StringComparison.Ordinal) && compact.Length == 12)
        {
            compact = "+" + compact;
        }
        else if (compact.StartsWith('0') && compact.Length == 11)
        {
            compact = "+91" + compact[1..];
        }
        else if (compact.Length == 10 && compact.All(char.IsAsciiDigit))
        {
            compact = "+91" + compact;
        }

        try
        {
            normalized = IndianMobileNumber.Validate(compact, "Mobile number");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool TryParseDate(ExcelCellValue cell, string fieldLabel, out DateOnly? parsed, out string? error)
    {
        parsed = null;
        error = null;

        if (cell.IsEmpty)
            return true;

        if (cell.Date.HasValue)
        {
            parsed = cell.Date.Value;
            return true;
        }

        if (cell.Number.HasValue)
        {
            var serial = cell.Number.Value;
            if (serial is >= 1 and <= 2958465) // Excel valid OADate range (1900-01-01 .. 9999-12-31)
            {
                parsed = DateOnly.FromDateTime(DateTime.FromOADate(serial));
                return true;
            }
        }

        var text = cell.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
            return true;

        if (DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
        {
            parsed = exact;
            return true;
        }

        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            parsed = DateOnly.FromDateTime(dt);
            return true;
        }

        error = $"{fieldLabel} '{text}' is not a valid date.";
        return false;
    }

    public static bool TryParseYom(ExcelCellValue cell, out int? year, out string? error)
    {
        year = null;
        error = null;

        if (cell.IsEmpty)
            return true;

        int value;
        if (cell.Number.HasValue && Math.Abs(cell.Number.Value % 1) < 1e-9)
        {
            value = (int)Math.Round(cell.Number.Value);
        }
        else
        {
            var text = cell.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text))
                return true;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                error = $"YOM '{text}' must be a valid 4-digit year.";
                return false;
            }
        }

        if (value < 1950 || value > 2100)
        {
            error = $"YOM '{value}' must be between 1950 and 2100.";
            return false;
        }

        year = value;
        return true;
    }

    public static bool TryBuildProductFieldValue(
        ProductFieldDefinition field,
        ExcelCellValue cell,
        out JsonElement? element,
        out string? displayValue,
        out string? error)
    {
        element = null;
        displayValue = null;
        error = null;

        if (cell.IsEmpty)
            return true;

        switch (field.Type)
        {
            case "text":
            case "select":
            {
                var text = CleanText(cell);
                if (text is null) return true;
                if (field.Role == ProductFieldValidator.VehicleRegistrationRole)
                    text = NormalizeRegistration(text);
                element = JsonSerializer.SerializeToElement(text);
                displayValue = text;
                return true;
            }

            case "number":
            {
                if (cell.Number.HasValue)
                {
                    var d = Convert.ToDecimal(cell.Number.Value, CultureInfo.InvariantCulture);
                    element = JsonSerializer.SerializeToElement(d);
                    displayValue = d.ToString(CultureInfo.InvariantCulture);
                    return true;
                }

                var text = cell.Text?.Trim();
                if (string.IsNullOrWhiteSpace(text)) return true;
                if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedNum))
                {
                    error = $"{field.Label} '{text}' must be a number.";
                    return false;
                }

                element = JsonSerializer.SerializeToElement(parsedNum);
                displayValue = parsedNum.ToString(CultureInfo.InvariantCulture);
                return true;
            }

            case "date":
            {
                if (!TryParseDate(cell, field.Label, out var dt, out error))
                    return false;
                if (dt.HasValue)
                {
                    var iso = dt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    element = JsonSerializer.SerializeToElement(iso);
                    displayValue = iso;
                }
                return true;
            }

            default:
                var fallback = CleanText(cell);
                if (fallback is not null)
                {
                    element = JsonSerializer.SerializeToElement(fallback);
                    displayValue = fallback;
                }
                return true;
        }
    }

    public static (string Status, Guid? UserId, string? UserName) MatchAllocation(
        string rawAllocation,
        IReadOnlyList<UserSummaryDto> tenantUsers)
    {
        var needle = rawAllocation.Trim();
        if (string.IsNullOrEmpty(needle) || tenantUsers.Count == 0)
            return (LeadImportAllocationStatuses.Unmatched, null, null);

        // 1. Exact full name match
        var exactFull = tenantUsers
            .Where(u => !string.IsNullOrWhiteSpace(u.FullName)
                && string.Equals(u.FullName.Trim(), needle, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (exactFull.Count == 1)
            return (LeadImportAllocationStatuses.Matched, exactFull[0].UserId, exactFull[0].FullName ?? exactFull[0].Email);

        // 2. Exact email or email local-part match
        var exactEmail = tenantUsers
            .Where(u => !string.IsNullOrWhiteSpace(u.Email) && (
                string.Equals(u.Email.Trim(), needle, StringComparison.OrdinalIgnoreCase)
                || string.Equals(u.Email.Trim().Split('@')[0], needle, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (exactEmail.Count == 1)
            return (LeadImportAllocationStatuses.Matched, exactEmail[0].UserId, exactEmail[0].FullName ?? exactEmail[0].Email);

        // 3. Unique first-name token match (e.g. "JINAL" -> "Jinal Patel")
        var firstNameMatches = tenantUsers
            .Where(u => !string.IsNullOrWhiteSpace(u.FullName)
                && string.Equals(
                    u.FullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
                    needle,
                    StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (firstNameMatches.Count == 1)
            return (LeadImportAllocationStatuses.Matched, firstNameMatches[0].UserId, firstNameMatches[0].FullName ?? firstNameMatches[0].Email);
        if (firstNameMatches.Count > 1)
            return (LeadImportAllocationStatuses.Ambiguous, null, null);

        return (LeadImportAllocationStatuses.Unmatched, null, null);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();
}
