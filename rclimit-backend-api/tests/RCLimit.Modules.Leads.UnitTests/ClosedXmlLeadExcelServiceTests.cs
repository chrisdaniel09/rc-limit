using ClosedXML.Excel;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Leads.Application.Import;
using RCLimit.Modules.Leads.Domain.Entities;
using RCLimit.Modules.Leads.Domain.ValueObjects;
using RCLimit.Modules.Leads.Infrastructure.Import;

namespace RCLimit.Modules.Leads.UnitTests;

public class ClosedXmlLeadExcelServiceTests
{
    private readonly ClosedXmlLeadExcelService _service = new();

    [Fact]
    public void Vehicle_template_round_trips_through_parser()
    {
        var product = new ProductType
        {
            Code = "USED_CV",
            Label = "Used Commercial Vehicle",
            FieldSchema =
            [
                new ProductFieldDefinition("registration_number", "Vehicle registration number", "text", true, "vehicle_registration", null)
            ],
        };

        var bytes = _service.BuildImportTemplate(product, isVehicleProduct: true);
        using var ms = new MemoryStream(bytes);
        var parsed = _service.ParseLeadsWorkbook(ms);

        Assert.Equal("Calling", parsed.SheetName);
        Assert.Contains("Vehicle Registration Number", parsed.Headers);
        Assert.Contains("Insurance Upto", parsed.Headers);
        Assert.Single(parsed.Rows);

        var row = parsed.Rows[0];
        Assert.Equal("GJ05AB1234", LeadImportNormalizer.CleanText(LeadImportNormalizer.GetRegistrationCell(row.Cells)));
        Assert.Equal("Goods Carrier", LeadImportNormalizer.CleanText(LeadImportNormalizer.GetVehicleClassCell(row.Cells)));
        Assert.Equal("HDFC BANK LTD", LeadImportNormalizer.CleanText(LeadImportNormalizer.GetFinancerCell(row.Cells)));
    }

    [Fact]
    public void Non_vehicle_template_includes_product_schema_fields()
    {
        var product = new ProductType
        {
            Code = "GENERAL_INSURANCE",
            Label = "General Insurance",
            FieldSchema =
            [
                new ProductFieldDefinition("policy_type", "Policy type", "text", true, null, null),
                new ProductFieldDefinition("sum_insured", "Sum insured", "number", false, null, null),
                new ProductFieldDefinition("renewal_date", "Renewal date", "date", false, null, null),
            ],
        };

        var bytes = _service.BuildImportTemplate(product, isVehicleProduct: false);
        using var ms = new MemoryStream(bytes);
        var parsed = _service.ParseLeadsWorkbook(ms);

        Assert.Equal("Leads", parsed.SheetName);
        Assert.Contains("Policy type", parsed.Headers);
        Assert.Contains("Sum insured", parsed.Headers);
        Assert.Contains("Renewal date", parsed.Headers);
        Assert.DoesNotContain("Vehicle Class", parsed.Headers);
    }

    [Fact]
    public void ParseLeadsWorkbook_trims_leading_space_headers_and_reads_typed_dates_and_phones()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Calling");
        ws.Cell(1, 1).Value = "S. No";
        ws.Cell(1, 2).Value = "Vehicle Registration Number";
        ws.Cell(1, 3).Value = " Owner Name";
        ws.Cell(1, 4).Value = "Vehicle Owner Mobile Number";
        ws.Cell(1, 5).Value = "Insurance Upto";

        ws.Cell(2, 1).Value = 1;
        ws.Cell(2, 2).Value = "GJ16AV3155";
        ws.Cell(2, 3).Value = "JYOTINDRA CHAUHAN";
        ws.Cell(2, 4).Value = 6354209045L;
        ws.Cell(2, 5).Value = new DateTime(2027, 2, 24);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;

        var parsed = _service.ParseLeadsWorkbook(ms);
        Assert.Single(parsed.Rows);
        var row = parsed.Rows[0];
        Assert.Equal("JYOTINDRA CHAUHAN", LeadImportNormalizer.CleanText(LeadImportNormalizer.GetOwnerNameCell(row.Cells)));
        Assert.True(LeadImportNormalizer.TryNormalizeIndianMobile(LeadImportNormalizer.GetMobileCell(row.Cells), out var mobile, out _));
        Assert.Equal("+916354209045", mobile);
        Assert.True(LeadImportNormalizer.TryParseDate(LeadImportNormalizer.GetInsuranceUptoCell(row.Cells), "Insurance Upto", out var ins, out _));
        Assert.Equal(new DateOnly(2027, 2, 24), ins);
    }

    [Fact]
    public void ParseLeadsWorkbook_throws_business_rule_error_for_invalid_file()
    {
        using var ms = new MemoryStream("not-an-excel-file"u8.ToArray());

        Assert.Throws<BusinessRuleException>(() => _service.ParseLeadsWorkbook(ms));
    }
}
