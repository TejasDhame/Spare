using ClosedXML.Excel;
using Microsoft.Extensions.Logging;
using SparePartMatching.Core.Interfaces;
using SparePartMatching.Core.Models;

namespace SparePartMatching.Infrastructure.Services;

public class ExcelService(ILogger<ExcelService> logger) : IExcelService
{
    private static readonly string[] InventoryItemNbrColumns =
        ["item_nbr", "Itemnum", "Item Number", "Item Nbr"];

    private static readonly string[] InventoryLongDescColumns =
        ["item_long_desc", "Itemdesc", "Item Description", "Long Description"];

    private static readonly string[] InventoryMfgColumns =
        ["mfg_name", "Manufacturer", "Mfg Name"];

    private static readonly string[] InventoryModelColumns =
        ["model_name", "Model Name", "ModelName"];

    private static readonly string[] InventoryVendorColumns =
        ["vendor_name", "Vendor"];

    private static readonly string[] InventoryDescColumns =
        ["Itemdesc", "Item Description"];

    private static readonly string[] InventoryNumColumns =
        ["Itemnum", "Item Number"];

    public List<InventoryItem> LoadInventory(string filePath, string? sheetName = null)
    {
        logger.LogInformation("Loading inventory from {File}, sheet {Sheet}", filePath, sheetName ?? "(first)");

        using var workbook = new XLWorkbook(filePath);
        var worksheet = ResolveSheet(workbook, sheetName, "Inventory_Data", "Inventory");
        var header = ReadHeader(worksheet);

        var items = new List<InventoryItem>();
        var rowIndex = 0;
        var rows = worksheet.RangeUsed()?.RowsUsed().Skip(1) ?? [];

        foreach (var row in rows)
        {
            string? Get(params string[] names) => GetCell(row, header, names);

            var itemNbr = Get(InventoryItemNbrColumns);
            var itemLongDesc = Get(InventoryLongDescColumns);
            var modelName = Get(InventoryModelColumns);
            var itemdesc = Get(InventoryDescColumns) ?? itemLongDesc;
            var itemnum = Get(InventoryNumColumns) ?? itemNbr;

            if (string.IsNullOrWhiteSpace(itemNbr) && string.IsNullOrWhiteSpace(modelName) &&
                string.IsNullOrWhiteSpace(itemLongDesc))
                continue;

            items.Add(new InventoryItem(
                rowIndex++,
                itemdesc,
                itemnum,
                Get(InventoryMfgColumns),
                Get(InventoryVendorColumns),
                modelName,
                Get(InventoryMfgColumns),
                itemNbr,
                itemLongDesc));
        }

        logger.LogInformation("Loaded {Count} inventory items", items.Count);
        return items;
    }

    public List<VendorPart> LoadVendorParts(string filePath, string? sheetName = null)
    {
        logger.LogInformation("Loading vendor parts from {File}, sheet {Sheet}", filePath, sheetName ?? "(first)");

        using var workbook = new XLWorkbook(filePath);
        var worksheet = ResolveSheet(workbook, sheetName, "Korber_Partdata", "Vendor_Parts", "PesterPac Auto_VendorData");
        var header = ReadHeader(worksheet);

        var spares = new List<VendorPart>();
        var rows = worksheet.RangeUsed()?.RowsUsed().Skip(1) ?? [];

        foreach (var row in rows)
        {
            var article = GetCell(row, header, "Spare Article") ?? "";
            var name = GetCell(row, header, "Spare Part Name") ?? "";
            var details = GetCell(row, header, "Spare Part Details") ?? "";
            var desc = GetCell(row, header, "Spare Desc") ?? "";

            if (string.IsNullOrWhiteSpace(article) && string.IsNullOrWhiteSpace(name))
                continue;

            spares.Add(new VendorPart(article, desc, name, details));
        }

        logger.LogInformation("Loaded {Count} vendor spare parts", spares.Count);
        return spares;
    }

    public void SaveMatchResults(string filePath, IReadOnlyList<MatchResult> results, string format = "comprehensive")
    {
        logger.LogInformation("Saving {Count} match results to {File}", results.Count, filePath);

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Results");

        if (format.Equals("korber", StringComparison.OrdinalIgnoreCase))
        {
            WriteKorberDataRows(
                worksheet,
                results.Where(r =>
                    r.MatchStatus == "MATCH" &&
                    (r.MatchType == "EXACT_ARTICLE_FOUND_IN_MODEL" || r.MatchConfidence == "EXACT")).ToList(),
                startRow: 1);
        }
        else
        {
            var headers = new[]
            {
                "Spare Article", "Spare Desc", "Spare Part Name", "Spare Part Details",
                "item_nbr", "item_long_desc", "mfg_name", "model_name",
                "number_match_score", "match_type", "name_score", "desc_score",
                "token_coverage", "dimension_score", "spec_score", "code_score",
                "embedding_score", "final_score", "match_confidence", "match_status"
            };

            for (var i = 0; i < headers.Length; i++)
                worksheet.Cell(1, i + 1).Value = headers[i];

            var rowNum = 2;
            foreach (var r in results)
            {
                WriteComprehensiveRow(worksheet, rowNum++, r);
            }
        }

        workbook.SaveAs(filePath);
    }

    public void SaveKorberResults(string filePath, IReadOnlyList<MatchResult> results, MatchingSummary summary)
    {
        logger.LogInformation("Saving Korber-format results to {File}", filePath);

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Results");

        worksheet.Cell(1, 3).Value = "Matching Results";
        worksheet.Cell(2, 2).Value = "Total Parts";
        worksheet.Cell(2, 3).Value = summary.TotalSpares;
        worksheet.Cell(2, 5).Value = "Exact Match";
        worksheet.Cell(2, 6).Value = summary.ExactMatches;

        WriteKorberDataRows(
            worksheet,
            results.Where(r =>
                r.MatchStatus == "MATCH" &&
                (r.MatchType == "EXACT_ARTICLE_FOUND_IN_MODEL" || r.MatchConfidence == "EXACT")).ToList(),
            startRow: 4);

        workbook.SaveAs(filePath);
    }

    private static void WriteKorberDataRows(IXLWorksheet worksheet, IReadOnlyList<MatchResult> results, int startRow)
    {
        var headers = new[]
        {
            "Spare Article", "Spare Desc", "Spare Part Name", "Spare Part Details",
            "item_long_desc", "item_nbr", "mfg_name", "model_name", "match_type"
        };

        for (var i = 0; i < headers.Length; i++)
            worksheet.Cell(startRow, i + 1).Value = headers[i];

        var rowNum = startRow + 1;
        foreach (var r in results.Where(x => x.MatchStatus == "MATCH"))
        {
            worksheet.Cell(rowNum, 1).Value = r.SpareArticle;
            worksheet.Cell(rowNum, 2).Value = r.SpareDesc;
            worksheet.Cell(rowNum, 3).Value = r.SparePartName;
            worksheet.Cell(rowNum, 4).Value = r.SparePartDetails;
            worksheet.Cell(rowNum, 5).Value = r.ItemLongDesc;
            worksheet.Cell(rowNum, 6).Value = r.ItemNbr;
            worksheet.Cell(rowNum, 7).Value = r.MfgName;
            worksheet.Cell(rowNum, 8).Value = r.ModelName;
            worksheet.Cell(rowNum, 9).Value = r.MatchType;
            rowNum++;
        }
    }

    private static void WriteComprehensiveRow(IXLWorksheet worksheet, int rowNum, MatchResult r)
    {
        worksheet.Cell(rowNum, 1).Value = r.SpareArticle;
        worksheet.Cell(rowNum, 2).Value = r.SpareDesc;
        worksheet.Cell(rowNum, 3).Value = r.SparePartName;
        worksheet.Cell(rowNum, 4).Value = r.SparePartDetails;
        worksheet.Cell(rowNum, 5).Value = r.ItemNbr;
        worksheet.Cell(rowNum, 6).Value = r.ItemLongDesc;
        worksheet.Cell(rowNum, 7).Value = r.MfgName;
        worksheet.Cell(rowNum, 8).Value = r.ModelName;
        worksheet.Cell(rowNum, 9).Value = r.NumberMatchScore;
        worksheet.Cell(rowNum, 10).Value = r.MatchType;
        worksheet.Cell(rowNum, 11).Value = r.NameScore;
        worksheet.Cell(rowNum, 12).Value = r.DescScore;
        worksheet.Cell(rowNum, 13).Value = r.TokenCoverage;
        worksheet.Cell(rowNum, 14).Value = r.DimensionScore;
        worksheet.Cell(rowNum, 15).Value = r.SpecScore;
        worksheet.Cell(rowNum, 16).Value = r.CodeScore;
        worksheet.Cell(rowNum, 17).Value = r.EmbeddingScore;
        worksheet.Cell(rowNum, 18).Value = r.FinalScore;
        worksheet.Cell(rowNum, 19).Value = r.MatchConfidence;
        worksheet.Cell(rowNum, 20).Value = r.MatchStatus;
    }

    private static IXLWorksheet ResolveSheet(XLWorkbook workbook, string? preferredName, params string[] fallbacks)
    {
        if (!string.IsNullOrWhiteSpace(preferredName) && workbook.Worksheets.Any(w => w.Name == preferredName))
            return workbook.Worksheet(preferredName);

        foreach (var name in fallbacks)
        {
            if (workbook.Worksheets.Any(w => w.Name == name))
                return workbook.Worksheet(name);
        }

        return workbook.Worksheets.First();
    }

    private static Dictionary<string, int> ReadHeader(IXLWorksheet worksheet)
    {
        return worksheet.Row(1).CellsUsed()
            .ToDictionary(
                c => c.GetString().Trim(),
                c => c.Address.ColumnNumber,
                StringComparer.OrdinalIgnoreCase);
    }

    private static string? GetCell(IXLRangeRow row, Dictionary<string, int> header, params string[] columnNames)
    {
        foreach (var name in columnNames)
        {
            if (header.TryGetValue(name, out var col))
            {
                var value = row.Cell(col).GetFormattedString().Trim();
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
        }

        return null;
    }
}
