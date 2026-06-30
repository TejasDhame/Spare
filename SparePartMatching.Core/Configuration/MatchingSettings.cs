namespace SparePartMatching.Core.Configuration;

public class MatchingSettings
{
    public const string SectionName = "Matching";

    public string IndexFolder { get; set; } = "embeddings_new";
    public string ExcelFilePath { get; set; } = "Book1.xlsx";
    public string InventorySheetName { get; set; } = "Inventory_Data";
    public string VendorPartsSheetName { get; set; } = "Korber_Partdata";
    public string OutputFormat { get; set; } = "korber";
    public string EmbeddingModelPath { get; set; } = "models/bge-small-en-v1.5";
    public string EmbeddingModelName { get; set; } = "BAAI/bge-small-en-v1.5";
    public int EmbeddingDimension { get; set; } = 384;
    public int TopK { get; set; } = 50;
    public int ExactNameMatchThreshold { get; set; } = 100;
    public int HighConfidenceThreshold { get; set; } = 75;
    public int ConfidenceThreshold { get; set; } = 50;
    public int EmbeddingBatchSize { get; set; } = 64;
}
