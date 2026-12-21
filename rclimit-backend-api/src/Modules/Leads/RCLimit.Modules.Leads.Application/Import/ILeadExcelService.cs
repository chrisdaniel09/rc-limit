using RCLimit.Modules.Leads.Domain.Entities;

namespace RCLimit.Modules.Leads.Application.Import;

public readonly record struct ExcelCellValue(string? Text, DateOnly? Date = null, double? Number = null)
{
    public bool IsEmpty => string.IsNullOrWhiteSpace(Text) && !Date.HasValue && !Number.HasValue;
}

public sealed record RawExcelRow(int RowNumber, IReadOnlyDictionary<string, ExcelCellValue> Cells);

public sealed record ExcelWorkbookParseResult(
    string SheetName,
    IReadOnlyList<string> Headers,
    IReadOnlyList<RawExcelRow> Rows);

public interface ILeadExcelService
{
    ExcelWorkbookParseResult ParseLeadsWorkbook(Stream stream);
    byte[] BuildImportTemplate(ProductType productType, bool isVehicleProduct);
}
