namespace SparePartMatching.Api.Models;

public class MatchSpareRequest
{
    public string SpareArticle { get; set; } = string.Empty;
    public string SparePartName { get; set; } = string.Empty;
    public string SparePartDetails { get; set; } = string.Empty;
}

public class MatchBatchRequest
{
    public List<MatchSpareRequest> Spares { get; set; } = [];
}

public class RunMatchingRequest
{
    public string? ExcelFilePath { get; set; }
    public bool RebuildEmbeddings { get; set; }
    public bool RebuildModelEmbeddings { get; set; }
    public bool SaveResultsToExcel { get; set; } = true;
}

public class BuildEmbeddingsRequest
{
    public string? ExcelFilePath { get; set; }
    public bool ForceRebuild { get; set; }
    public bool ModelOnly { get; set; }
}
