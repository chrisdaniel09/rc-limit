using ClosedXML.Excel;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Leads.Application.Import;
using RCLimit.Modules.Leads.Application.ProductTypes;
using RCLimit.Modules.Leads.Domain.Entities;

namespace RCLimit.Modules.Leads.Infrastructure.Import;

public sealed class ClosedXmlLeadExcelService : ILeadExcelService
{
    public ExcelWorkbookParseResult ParseLeadsWorkbook(Stream stream)
    {
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(stream);
        }
        catch (Exception ex) when (ex is not BusinessRuleException)
        {
            throw new BusinessRuleException("Could not read the Excel file. Please upload a valid .xlsx workbook.");
        }

        using (workbook)
        {
            var worksheet = workbook.Worksheets.FirstOrDefault(ws =>
                    string.Equals(ws.Name.Trim(), "Calling", StringComparison.OrdinalIgnoreCase))
                ?? workbook.Worksheets.FirstOrDefault()
                ?? throw new BusinessRuleException("The Excel workbook does not contain any worksheets.");

            var usedRange = worksheet.RangeUsed();
            if (usedRange is null)
                throw new BusinessRuleException("The Excel worksheet is empty.");

            var firstRowNum = usedRange.FirstRow().RowNumber();
            var lastRowNum = usedRange.LastRow().RowNumber();
            var firstColNum = usedRange.FirstColumn().ColumnNumber();
            var lastColNum = usedRange.LastColumn().ColumnNumber();

            // Locate the first non-empty row as the header row
            var headerRowNum = firstRowNum;
            var headerColumns = new List<(int ColNumber, string DisplayHeader, string NormalizedKey)>();
            for (var r = firstRowNum; r <= Math.Min(firstRowNum + 5, lastRowNum); r++)
            {
                headerColumns.Clear();
                for (var c = firstColNum; c <= lastColNum; c++)
                {
                    var text = worksheet.Cell(r, c).GetFormattedString().Trim();
                    if (string.IsNullOrWhiteSpace(text))
                        continue;

                    var normalized = LeadImportNormalizer.NormalizeHeader(text);
                    headerColumns.Add((c, text, normalized));
                }

                if (headerColumns.Count >= 2)
                {
                    headerRowNum = r;
                    break;
                }
            }

            if (headerColumns.Count == 0)
                throw new BusinessRuleException("Could not find column headers in the Excel worksheet.");

            var rows = new List<RawExcelRow>();
            for (var r = headerRowNum + 1; r <= lastRowNum; r++)
            {
                var cells = new Dictionary<string, ExcelCellValue>(StringComparer.OrdinalIgnoreCase);
                var hasAnyValue = false;

                foreach (var (colNum, _, normalizedKey) in headerColumns)
                {
                    var cell = worksheet.Cell(r, colNum);
                    var value = ReadCell(cell);
                    if (!value.IsEmpty)
                        hasAnyValue = true;

                    // Keep first occurrence if duplicate headers exist
                    cells.TryAdd(normalizedKey, value);
                }

                if (hasAnyValue)
                    rows.Add(new RawExcelRow(r, cells));
            }

            return new ExcelWorkbookParseResult(
                worksheet.Name,
                headerColumns.Select(h => h.DisplayHeader).ToList(),
                rows);
        }
    }

    public byte[] BuildImportTemplate(ProductType productType, bool isVehicleProduct)
    {
        using var workbook = new XLWorkbook();
        var sheetName = isVehicleProduct ? "Calling" : "Leads";
        var ws = workbook.Worksheets.Add(sheetName);

        var columns = new List<(string Header, string Sample)>();

        if (isVehicleProduct)
        {
            columns.Add(("S. No", "1"));
            columns.Add(("Vehicle Registration Number", "GJ05AB1234"));
            columns.Add(("Vehicle Class", "Goods Carrier"));
            columns.Add(("Owner Name", "Rameshbhai Patel"));
            columns.Add(("Vehicle Owner Mobile Number", "9876543210"));
            columns.Add(("Financer Name", "HDFC BANK LTD"));
            columns.Add(("Vehicle Maker Name", "TATA MOTORS LTD"));
            columns.Add(("Vehicle Model Name", "ACE GOLD DIESEL"));
            columns.Add(("Vehicle Purchased On Date", "2022-04-15"));
            columns.Add(("YOM", "2022"));
            columns.Add(("Insurance Upto", "2027-04-14"));
            columns.Add(("Allocation", ""));
            columns.Add(("Remarks", "Sample row - replace or remove before upload"));

            foreach (var field in productType.FieldSchema.Where(f => f.Role != ProductFieldValidator.VehicleRegistrationRole))
            {
                columns.Add((field.Label, SampleForField(field)));
            }
        }
        else
        {
            columns.Add(("S. No", "1"));
            columns.Add(("Applicant Name", "Rameshbhai Patel"));
            columns.Add(("Mobile Number", "9876543210"));

            foreach (var field in productType.FieldSchema)
            {
                columns.Add((field.Label, SampleForField(field)));
            }

            columns.Add(("Allocation", ""));
            columns.Add(("Remarks", "Sample row - replace or remove before upload"));
        }

        for (var i = 0; i < columns.Count; i++)
        {
            var col = i + 1;
            var headerCell = ws.Cell(1, col);
            headerCell.Value = columns[i].Header;
            headerCell.Style.Font.Bold = true;
            headerCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FEF08A");
            headerCell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;

            ws.Cell(2, col).Value = columns[i].Sample;
        }

        ws.SheetView.FreezeRows(1);
        ws.Columns(1, columns.Count).AdjustToContents();

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    private static ExcelCellValue ReadCell(IXLCell cell)
    {
        if (cell.IsEmpty())
            return default;

        switch (cell.DataType)
        {
            case XLDataType.DateTime:
            {
                var dt = cell.GetDateTime();
                return new ExcelCellValue(dt.ToString("yyyy-MM-dd"), DateOnly.FromDateTime(dt), null);
            }
            case XLDataType.Number:
            {
                var num = cell.GetDouble();
                var text = cell.GetFormattedString().Trim();
                return new ExcelCellValue(text, null, num);
            }
            case XLDataType.Text:
            {
                var text = cell.GetString().Trim();
                return string.IsNullOrEmpty(text) ? default : new ExcelCellValue(text);
            }
            case XLDataType.Boolean:
            {
                return new ExcelCellValue(cell.GetBoolean() ? "true" : "false");
            }
            default:
            {
                var text = cell.GetFormattedString().Trim();
                return string.IsNullOrEmpty(text) ? default : new ExcelCellValue(text);
            }
        }
    }

    private static string SampleForField(RCLimit.Modules.Leads.Domain.ValueObjects.ProductFieldDefinition field) =>
        field.Type switch
        {
            "date" => "2026-06-30",
            "number" => "500000",
            "select" => field.Validation?.Options?.FirstOrDefault() ?? "",
            _ => field.Role == ProductFieldValidator.VehicleRegistrationRole ? "GJ05AB1234" : "",
        };
}
