using ClosedXML.Excel;
using SparePartMatching.Api.Models;

namespace SparePartMatching.Api.Services;

public class ExcelDataService
{
    public List<InventoryItem> LoadInventory(string filePath, string sheetName)
    {
        using var workbook = new XLWorkbook(filePath);
        var worksheet = workbook.Worksheet(sheetName);
        var rows = worksheet.RangeUsed()?.RowsUsed().Skip(1).ToList() ?? [];

        var header = worksheet.Row(1).CellsUsed()
            .ToDictionary(c => c.GetString().Trim(), c => c.Address.ColumnNumber, StringComparer.OrdinalIgnoreCase);

        int Col(string name) => header.TryGetValue(name, out var col) ? col : -1;

        var items = new List<InventoryItem>();
        var rowIndex = 0;

        foreach (var row in rows)
        {
            string? Get(int col) => col > 0 ? row.Cell(col).GetString().Trim() : null;

            items.Add(new InventoryItem(
                rowIndex++,
                Get(Col("Itemdesc")),
                Get(Col("Itemnum")),
                Get(Col("Manufacturer")),
                Get(Col("Vendor")),
                Get(Col("model_name")),
                Get(Col("mfg_name")),
                Get(Col("item_nbr")),
                Get(Col("item_long_desc"))));

            if (items[^1].Itemdesc is null && items[^1].ModelName is null)
                items.RemoveAt(items.Count - 1);
        }

        return items;
    }

    public List<SparePart> LoadSpareParts(string filePath, string sheetName)
    {
        using var workbook = new XLWorkbook(filePath);
        var worksheet = workbook.Worksheet(sheetName);
        var rows = worksheet.RangeUsed()?.RowsUsed().Skip(1).ToList() ?? [];

        var header = worksheet.Row(1).CellsUsed()
            .ToDictionary(c => c.GetString().Trim(), c => c.Address.ColumnNumber, StringComparer.OrdinalIgnoreCase);

        int Col(string name) => header.TryGetValue(name, out var col) ? col : -1;

        var spares = new List<SparePart>();

        foreach (var row in rows)
        {
            string Get(int col) => col > 0 ? row.Cell(col).GetString().Trim() : "";

            var article = Get(Col("Spare Article"));
            var name = Get(Col("Spare Part Name"));
            var details = Get(Col("Spare Part Details"));

            if (string.IsNullOrWhiteSpace(article) && string.IsNullOrWhiteSpace(name))
                continue;

            spares.Add(new SparePart(article, name, details));
        }

        return spares;
    }

    public void SaveMatchResults(string filePath, IReadOnlyList<SpareMatchResult> results)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Results");

        var headers = new[]
        {
            "Spare Article", "Spare Part Name", "Spare Part Details",
            "item_nbr", "item_long_desc", "mfg_name", "model_name",
            "number_match_score", "match_type", "name_score", "desc_score",
            "token_coverage", "dimension_score", "spec_score", "code_score",
            "final_score", "match_confidence", "match_status"
        };

        for (var i = 0; i < headers.Length; i++)
            worksheet.Cell(1, i + 1).Value = headers[i];

        var rowNum = 2;
        foreach (var r in results)
        {
            worksheet.Cell(rowNum, 1).Value = r.SpareArticle;
            worksheet.Cell(rowNum, 2).Value = r.SparePartName;
            worksheet.Cell(rowNum, 3).Value = r.SparePartDetails;
            worksheet.Cell(rowNum, 4).Value = r.ItemNbr;
            worksheet.Cell(rowNum, 5).Value = r.ItemLongDesc;
            worksheet.Cell(rowNum, 6).Value = r.MfgName;
            worksheet.Cell(rowNum, 7).Value = r.ModelName;
            worksheet.Cell(rowNum, 8).Value = r.NumberMatchScore;
            worksheet.Cell(rowNum, 9).Value = r.MatchType;
            worksheet.Cell(rowNum, 10).Value = r.NameScore;
            worksheet.Cell(rowNum, 11).Value = r.DescScore;
            worksheet.Cell(rowNum, 12).Value = r.TokenCoverage;
            worksheet.Cell(rowNum, 13).Value = r.DimensionScore;
            worksheet.Cell(rowNum, 14).Value = r.SpecScore;
            worksheet.Cell(rowNum, 15).Value = r.CodeScore;
            worksheet.Cell(rowNum, 16).Value = r.FinalScore;
            worksheet.Cell(rowNum, 17).Value = r.MatchConfidence;
            worksheet.Cell(rowNum, 18).Value = r.MatchStatus;
            rowNum++;
        }

        workbook.SaveAs(filePath);
    }
}
