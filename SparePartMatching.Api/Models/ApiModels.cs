using SparePartMatching.Core.Models;

namespace SparePartMatching.Api.Models;

public class MatchSpareRequest
{
    public string SpareArticle { get; set; } = string.Empty;
    public string SpareDesc { get; set; } = string.Empty;
    public string SparePartName { get; set; } = string.Empty;
    public string SparePartDetails { get; set; } = string.Empty;
}

public class ExactSpareJsonRequest
{
    public string PartNumber { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? Manufacturer { get; set; }
    public string? ModelName { get; set; }
}

public class ExactSpareJsonMatchingResponse
{
    public List<MatchResult> Results { get; set; } = [];
    public MatchingSummary? Summary { get; set; }
    public int InventoryCount { get; set; }
    public int SpareCount { get; set; }
}

public class MatchBatchRequest
{
    public List<MatchSpareRequest> Spares { get; set; } = [];
}

public class JsonInventoryItemRequest
{
    public int RowIndex { get; set; }
    public string? Itemdesc { get; set; }
    public string? Itemnum { get; set; }
    public string? Manufacturer { get; set; }
    public string? Vendor { get; set; }
    public string? ModelName { get; set; }
    public string? MfgName { get; set; }
    public string? ItemNbr { get; set; }
    public string? ItemLongDesc { get; set; }
}

public class ExactJsonMatchingRequest
{
    public List<JsonInventoryItemRequest> Inventory { get; set; } = [];
    public List<MatchSpareRequest> Spares { get; set; } = [];
}

public class RunMatchingRequest
{
    public string? ExcelFilePath { get; set; }
    public string? InventorySheetName { get; set; }
    public string? VendorPartsSheetName { get; set; }
    public string? OutputFormat { get; set; }
    public bool RebuildEmbeddings { get; set; }
    public bool SaveResultsToExcel { get; set; } = true;
    public string? OutputDirectory { get; set; }
}

public class RebuildIndexRequest
{
    public string? ExcelFilePath { get; set; }
    public string? InventorySheetName { get; set; }
    public bool ForceRebuild { get; set; } = true;
    public bool ModelOnly { get; set; }
}
