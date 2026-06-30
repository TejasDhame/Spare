namespace SparePartMatching.Core.Models;

public record InventoryItem(
    int RowIndex,
    string? Itemdesc,
    string? Itemnum,
    string? Manufacturer,
    string? Vendor,
    string? ModelName,
    string? MfgName,
    string? ItemNbr,
    string? ItemLongDesc);

public record VendorPart(
    string SpareArticle,
    string SpareDesc,
    string SparePartName,
    string SparePartDetails);

public record TechnicalScore(
    double FinalScore,
    double TokenCoverage,
    double DetailsScore,
    double NameScore,
    double DimensionScore,
    double SpecScore,
    double CodeScore,
    double? EmbeddingScore = null);

public record CandidateMatch(
    int Idx,
    string? ItemNbr,
    string? ItemLongDesc,
    string? MfgName,
    string? ModelName,
    double NumberMatchScore,
    string MatchType,
    double NameScore,
    double DescScore,
    double? TokenCoverage,
    double? DimensionScore,
    double? SpecScore,
    double? CodeScore,
    double? EmbeddingScore,
    double FinalScore,
    string MatchConfidence,
    string MatchStatus);

public record MatchResult(
    string SpareArticle,
    string SpareDesc,
    string SparePartName,
    string SparePartDetails,
    string ItemNbr,
    string ItemLongDesc,
    string MfgName,
    string ModelName,
    double NumberMatchScore,
    string MatchType,
    double NameScore,
    double DescScore,
    double TokenCoverage,
    double DimensionScore,
    double SpecScore,
    double CodeScore,
    double EmbeddingScore,
    double FinalScore,
    string MatchConfidence,
    string MatchStatus);

public record MatchingSummary(
    int TotalSpares,
    int ExactMatches,
    int ComprehensiveMatches,
    int TotalMatches,
    int NoMatches,
    double ExactMatchPercent,
    double ComprehensiveMatchPercent,
    double TotalMatchPercent,
    double NoMatchPercent,
    ScoreDistribution? ComprehensiveScoreDistribution);

public record ScoreDistribution(
    int Score90To100,
    int Score80To89,
    int Score75To79);

public record InventoryMetadata(
    int OriginalIdx,
    string? Itemnum,
    string? Itemdesc,
    string? Manufacturer,
    string? Vendor);

public record ModelNameMetadata(
    int OriginalIdx,
    string? ModelName,
    string? MfgName,
    string? ItemNbr,
    string? ItemLongDesc);

public record EmbeddingMetadata(
    int OriginalIdx,
    string LookupText,
    string IndexType);

public record EmbeddingFileInfo(
    string Name,
    bool Exists,
    string Path,
    double SizeMb,
    string Created);

public record BuildIndexResult(
    string IndexType,
    bool Created,
    int TotalIndexed,
    int EmbeddingDimension,
    IReadOnlyList<EmbeddingFileInfo> Files);

public record MatchingJobStatus(
    string State,
    bool ModelAvailable,
    bool InventoryIndexReady,
    bool ModelIndexReady,
    int? LastInventoryCount,
    int? LastSpareCount,
    int? LastMatchCount,
    string? LastRunAt,
    string? Message);

public class InventoryIndex
{
    public Dictionary<string, List<int>> ByMainNumber { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<int>> ByArticleInModel { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}
