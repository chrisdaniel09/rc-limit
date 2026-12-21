using RCLimit.Modules.Identity.Contracts.Dtos;
using RCLimit.Modules.Leads.Application.Import;
using RCLimit.Modules.Leads.Domain.Entities;
using RCLimit.Modules.Leads.Domain.ValueObjects;

namespace RCLimit.Modules.Leads.UnitTests;

public class LeadImportNormalizerTests
{
    [Fact]
    public void NormalizeHeader_trims_and_collapses_whitespace()
    {
        Assert.Equal("owner name", LeadImportNormalizer.NormalizeHeader(" Owner Name "));
        Assert.Equal("vehicle owner mobile number", LeadImportNormalizer.NormalizeHeader("Vehicle   Owner\tMobile Number"));
    }

    [Theory]
    [InlineData("6354209045", "+916354209045")]
    [InlineData("919427476661", "+919427476661")]
    [InlineData("+91 94274-76661", "+919427476661")]
    [InlineData("09427476661", "+919427476661")]
    public void TryNormalizeIndianMobile_accepts_common_formats(string input, string expected)
    {
        var ok = LeadImportNormalizer.TryNormalizeIndianMobile(new ExcelCellValue(input), out var normalized, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.Equal(expected, normalized);
    }

    [Fact]
    public void TryNormalizeIndianMobile_handles_numeric_excel_cells_without_scientific_notation()
    {
        var ok = LeadImportNormalizer.TryNormalizeIndianMobile(new ExcelCellValue("6.35421E+09", null, 6354209045d), out var normalized, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.Equal("+916354209045", normalized);
    }

    [Theory]
    [InlineData("5123456789")]
    [InlineData("12345")]
    [InlineData("")]
    public void TryNormalizeIndianMobile_rejects_invalid_numbers(string input)
    {
        var ok = LeadImportNormalizer.TryNormalizeIndianMobile(new ExcelCellValue(input), out _, out var error);

        Assert.False(ok);
        Assert.NotNull(error);
    }

    [Fact]
    public void TryParseDate_handles_excel_serial_date_and_text_formats()
    {
        // Excel serial 44252 = 2021-02-25
        Assert.True(LeadImportNormalizer.TryParseDate(new ExcelCellValue("44252", null, 44252d), "Purchased", out var fromSerial, out _));
        Assert.Equal(new DateOnly(2021, 2, 25), fromSerial);

        Assert.True(LeadImportNormalizer.TryParseDate(new ExcelCellValue("2/25/2021"), "Purchased", out var fromUs, out _));
        Assert.Equal(new DateOnly(2021, 2, 25), fromUs);

        Assert.True(LeadImportNormalizer.TryParseDate(new ExcelCellValue("2027-02-24"), "Insurance", out var fromIso, out _));
        Assert.Equal(new DateOnly(2027, 2, 24), fromIso);

        Assert.False(LeadImportNormalizer.TryParseDate(new ExcelCellValue("not-a-date"), "Insurance", out _, out var err));
        Assert.NotNull(err);
    }

    [Fact]
    public void TryParseYom_validates_year_range()
    {
        Assert.True(LeadImportNormalizer.TryParseYom(new ExcelCellValue("2021", null, 2021d), out var valid, out _));
        Assert.Equal(2021, valid);

        Assert.False(LeadImportNormalizer.TryParseYom(new ExcelCellValue("1899", null, 1899d), out _, out var err));
        Assert.NotNull(err);
    }

    [Fact]
    public void MatchAllocation_resolves_exact_first_name_email_and_ambiguity()
    {
        var jinalId = Guid.NewGuid();
        var khushiId = Guid.NewGuid();
        var raj1Id = Guid.NewGuid();
        var raj2Id = Guid.NewGuid();

        var users = new List<UserSummaryDto>
        {
            new(jinalId, "Jinal Patel", "jinal@annafinance.in"),
            new(khushiId, "Khushi Shah", "khushi@annafinance.in"),
            new(raj1Id, "Raj Mehta", "raj.m@annafinance.in"),
            new(raj2Id, "Raj Joshi", "raj.j@annafinance.in"),
        };

        var jinal = LeadImportNormalizer.MatchAllocation("JINAL", users);
        Assert.Equal(LeadImportAllocationStatuses.Matched, jinal.Status);
        Assert.Equal(jinalId, jinal.UserId);

        var khushi = LeadImportNormalizer.MatchAllocation("Khushi Shah", users);
        Assert.Equal(LeadImportAllocationStatuses.Matched, khushi.Status);
        Assert.Equal(khushiId, khushi.UserId);

        var ambiguous = LeadImportNormalizer.MatchAllocation("RAJ", users);
        Assert.Equal(LeadImportAllocationStatuses.Ambiguous, ambiguous.Status);
        Assert.Null(ambiguous.UserId);

        var unmatched = LeadImportNormalizer.MatchAllocation("NILAM", users);
        Assert.Equal(LeadImportAllocationStatuses.Unmatched, unmatched.Status);
        Assert.Null(unmatched.UserId);
    }

    [Fact]
    public void IsVehicleProduct_distinguishes_vehicle_and_non_vehicle_products()
    {
        Assert.True(LeadImportNormalizer.IsVehicleProduct(new ProductType { Code = "USED_CV" }));
        Assert.True(LeadImportNormalizer.IsVehicleProduct(new ProductType { Code = "NEW_CV" }));
        Assert.False(LeadImportNormalizer.IsVehicleProduct(new ProductType { Code = "GENERAL_INSURANCE" }));
        Assert.True(LeadImportNormalizer.IsVehicleProduct(new ProductType
        {
            Code = "TRACTOR_LOAN",
            FieldSchema = [new ProductFieldDefinition("reg_no", "Reg No", "text", true, "vehicle_registration", null)],
        }));
    }
}
