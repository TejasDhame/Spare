using SparePartMatching.Core.Models;

namespace SparePartMatching.Core.Interfaces;

public interface ITextProcessingService
{
    string CleanText(string? text);
    string ExtractMainNumber(string? text);
    (double Score, string MatchType) NumberMatchScore(string? spareArticle, string? modelName);
    ArticleModelMatchQuality GetArticleModelMatchQuality(string? spareArticle, string? modelName);
    int GetArticleModelMatchRank(string? spareArticle, string? modelName);
    HashSet<string> ExtractTechnicalTokens(string? text);
    HashSet<string> ExtractDimensions(string? text);
    Dictionary<string, string> ExtractSpecifications(string? text);
    HashSet<string> ExtractCodes(string? text);
    string CreateMasterText(InventoryItem row);
    string CreateModelText(InventoryItem row);
    string NormalizeArticle(string? article);
    bool ArticleFoundInModel(string? spareArticle, string? modelName);
}

public interface IScoringService
{
    TechnicalScore ComprehensiveScoreCandidate(
        string spareName,
        string spareDetails,
        string candidateText);
}

public interface ISpareMatchingService
{
    InventoryIndex BuildInventoryIndex(IReadOnlyList<InventoryItem> inventory);
    List<CandidateMatch> MatchSpareWithNumberPriority(
        VendorPart spare,
        IReadOnlyList<InventoryItem> inventory,
        InventoryIndex? index = null);
    (List<MatchResult> Results, MatchingSummary Summary) MatchAllSpares(
        IReadOnlyList<VendorPart> spares,
        IReadOnlyList<InventoryItem> inventory);
}

public interface IExactSpareMatchingService
{
    (List<MatchResult> Results, MatchingSummary Summary) MatchExactSpares(
        IReadOnlyList<VendorPart> spares,
        IReadOnlyList<InventoryItem> inventory);
}

public interface IEmbeddingService : IDisposable
{
    bool ModelAvailable { get; }
    void EnsureModelLoaded();
    IReadOnlyList<float[]> EmbedBatch(IReadOnlyList<string> texts);
    float[] EmbedSingle(string text);
}

public interface IFaissSearchService
{
    int Count { get; }
    void Add(IReadOnlyList<float[]> vectors);
    (int[] Indices, float[] Scores) Search(float[] query, int topK);
    float[][] GetVectors();
    void LoadVectors(float[][] vectors);
}

public interface IEmbeddingIndexService
{
    bool InventoryEmbeddingsExist();
    bool ModelEmbeddingsExist();
    IReadOnlyList<EmbeddingFileInfo> GetEmbeddingFilesInfo();
    BuildIndexResult BuildInventoryIndex(IReadOnlyList<InventoryItem> inventory, bool forceRebuild = false);
    BuildIndexResult BuildModelNameIndex(IReadOnlyList<InventoryItem> inventory, bool forceRebuild = false);
    IFaissSearchService LoadInventoryIndex();
    IFaissSearchService LoadModelIndex();
    (List<string> Lookup, List<InventoryMetadata> Metadata) LoadInventoryData();
    (List<string> Lookup, List<ModelNameMetadata> Metadata) LoadModelData();
}

public interface IExcelService
{
    List<InventoryItem> LoadInventory(string filePath, string? sheetName = null);
    List<VendorPart> LoadVendorParts(string filePath, string? sheetName = null);
    void SaveMatchResults(string filePath, IReadOnlyList<MatchResult> results, string format = "comprehensive");
    void SaveKorberResults(string filePath, IReadOnlyList<MatchResult> results, MatchingSummary summary);
}
