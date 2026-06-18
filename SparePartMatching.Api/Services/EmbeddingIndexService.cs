using System.Text.Json;
using Microsoft.Extensions.Options;
using SparePartMatching.Api.Configuration;
using SparePartMatching.Api.Models;

namespace SparePartMatching.Api.Services;

public class EmbeddingIndexService
{
    private readonly MatchingSettings _settings;
    private readonly TextProcessingService _textProcessing;
    private readonly EmbeddingService _embeddingService;
    private readonly ILogger<EmbeddingIndexService> _logger;

    private string InventoryIndexFile => Path.Combine(_settings.IndexFolder, "inventory_bge.faiss");
    private string InventoryLookupFile => Path.Combine(_settings.IndexFolder, "inventory_lookup.json");
    private string InventoryMetadataFile => Path.Combine(_settings.IndexFolder, "inventory_metadata.json");
    private string InventoryVectorsFile => Path.Combine(_settings.IndexFolder, "inventory_vectors.bin");

    private string ModelIndexFile => Path.Combine(_settings.IndexFolder, "model_name_bge.faiss");
    private string ModelLookupFile => Path.Combine(_settings.IndexFolder, "model_name_lookup.json");
    private string ModelMetadataFile => Path.Combine(_settings.IndexFolder, "model_name_metadata.json");
    private string ModelVectorsFile => Path.Combine(_settings.IndexFolder, "model_name_vectors.bin");

    public EmbeddingIndexService(
        IOptions<MatchingSettings> settings,
        TextProcessingService textProcessing,
        EmbeddingService embeddingService,
        ILogger<EmbeddingIndexService> logger)
    {
        _settings = settings.Value;
        _textProcessing = textProcessing;
        _embeddingService = embeddingService;
        _logger = logger;
    }

    public bool InventoryEmbeddingsExist() =>
        File.Exists(InventoryVectorsFile) &&
        File.Exists(InventoryLookupFile) &&
        File.Exists(InventoryMetadataFile) &&
        new FileInfo(InventoryVectorsFile).Length > 1000;

    public bool ModelEmbeddingsExist() =>
        File.Exists(ModelVectorsFile) &&
        File.Exists(ModelLookupFile) &&
        File.Exists(ModelMetadataFile) &&
        new FileInfo(ModelVectorsFile).Length > 1000;

    public IReadOnlyList<EmbeddingFileInfo> GetEmbeddingFilesInfo()
    {
        var files = new (string Path, string Name)[]
        {
            (InventoryIndexFile, "FAISS Index (Inventory)"),
            (InventoryLookupFile, "Lookup Table (Inventory)"),
            (InventoryMetadataFile, "Metadata (Inventory)"),
            (ModelIndexFile, "FAISS Index (Model Names)"),
            (ModelLookupFile, "Lookup Table (Model Names)"),
            (ModelMetadataFile, "Metadata (Model Names)")
        };

        return files.Select(f =>
        {
            if (File.Exists(f.Path))
            {
                var info = new FileInfo(f.Path);
                return new EmbeddingFileInfo(
                    f.Name,
                    true,
                    f.Path,
                    Math.Round(info.Length / (1024.0 * 1024.0), 2),
                    info.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"));
            }

            return new EmbeddingFileInfo(f.Name, false, f.Path, 0, "N/A");
        }).ToList();
    }

    public BuildIndexResult BuildInventoryIndex(IReadOnlyList<InventoryItem> inventory, bool forceRebuild = false)
    {
        if (!forceRebuild && InventoryEmbeddingsExist())
        {
            _logger.LogInformation("Inventory embeddings already exist - skipping creation");
            var index = LoadInventoryIndex();
            return new BuildIndexResult(
                "Inventory",
                false,
                index.Count,
                _settings.EmbeddingDimension,
                GetEmbeddingFilesInfo());
        }

        Directory.CreateDirectory(_settings.IndexFolder);

        var lookup = new List<string>();
        var metadata = new List<InventoryMetadata>();
        var vectors = new List<float[]>();

        var batchSize = _settings.EmbeddingBatchSize;
        var total = inventory.Count;

        _logger.LogInformation("Building inventory index for {Count} items...", total);

        for (var start = 0; start < total; start += batchSize)
        {
            var end = Math.Min(start + batchSize, total);
            var batchTexts = new List<string>();

            for (var idx = start; idx < end; idx++)
            {
                var row = inventory[idx];
                var text = _textProcessing.CreateMasterText(row);
                batchTexts.Add(text);
                lookup.Add(text);
                metadata.Add(new InventoryMetadata(
                    idx,
                    row.Itemnum,
                    row.Itemdesc,
                    row.Manufacturer,
                    row.Vendor));
            }

            var embeddings = _embeddingService.EmbedBatch(batchTexts);
            vectors.AddRange(embeddings);

            _logger.LogInformation("  Batch {Current}/{Total} ({End}/{TotalItems} items)",
                start / batchSize + 1,
                (total + batchSize - 1) / batchSize,
                end,
                total);
        }

        SaveVectors(InventoryVectorsFile, vectors);
        SaveJson(InventoryLookupFile, lookup);
        SaveJson(InventoryMetadataFile, metadata);
        TouchMarkerFile(InventoryIndexFile);

        return new BuildIndexResult(
            "Inventory",
            true,
            vectors.Count,
            _settings.EmbeddingDimension,
            GetEmbeddingFilesInfo());
    }

    public BuildIndexResult BuildModelNameIndex(IReadOnlyList<InventoryItem> inventory, bool forceRebuild = false)
    {
        if (!forceRebuild && ModelEmbeddingsExist())
        {
            _logger.LogInformation("Model name embeddings already exist - skipping creation");
            var index = LoadModelIndex();
            return new BuildIndexResult(
                "ModelName",
                false,
                index.Count,
                _settings.EmbeddingDimension,
                GetEmbeddingFilesInfo());
        }

        Directory.CreateDirectory(_settings.IndexFolder);

        var validItems = inventory
            .Where(i => !string.IsNullOrWhiteSpace(i.ModelName))
            .ToList();

        var lookup = new List<string>();
        var metadata = new List<ModelNameMetadata>();
        var vectors = new List<float[]>();

        var batchSize = _settings.EmbeddingBatchSize;
        var total = validItems.Count;

        _logger.LogInformation("Building model name index for {Count} model names...", total);

        for (var start = 0; start < total; start += batchSize)
        {
            var end = Math.Min(start + batchSize, total);
            var batchTexts = new List<string>();

            for (var idx = start; idx < end; idx++)
            {
                var row = validItems[idx];
                var text = _textProcessing.CreateModelText(row);
                batchTexts.Add(text);
                lookup.Add(text);
                metadata.Add(new ModelNameMetadata(
                    idx,
                    row.ModelName,
                    row.MfgName,
                    row.ItemNbr,
                    row.ItemLongDesc));
            }

            var embeddings = _embeddingService.EmbedBatch(batchTexts);
            vectors.AddRange(embeddings);

            _logger.LogInformation("  Batch {Current}/{Total} ({End}/{TotalItems} model names)",
                start / batchSize + 1,
                (total + batchSize - 1) / batchSize,
                end,
                total);
        }

        SaveVectors(ModelVectorsFile, vectors);
        SaveJson(ModelLookupFile, lookup);
        SaveJson(ModelMetadataFile, metadata);
        TouchMarkerFile(ModelIndexFile);

        return new BuildIndexResult(
            "ModelName",
            true,
            vectors.Count,
            _settings.EmbeddingDimension,
            GetEmbeddingFilesInfo());
    }

    public VectorIndex LoadInventoryIndex()
    {
        if (!InventoryEmbeddingsExist())
            throw new InvalidOperationException("Inventory index not found. Run build inventory index first.");

        var vectors = LoadVectors(InventoryVectorsFile);
        var index = new VectorIndex();
        index.LoadVectors(vectors);
        _logger.LogInformation("Inventory index loaded: {Count} items", index.Count);
        return index;
    }

    public VectorIndex LoadModelIndex()
    {
        if (!ModelEmbeddingsExist())
            throw new InvalidOperationException("Model name index not found. Run build model name index first.");

        var vectors = LoadVectors(ModelVectorsFile);
        var index = new VectorIndex();
        index.LoadVectors(vectors);
        _logger.LogInformation("Model name index loaded: {Count} model names", index.Count);
        return index;
    }

    public (List<string> Lookup, List<InventoryMetadata> Metadata) LoadInventoryData()
    {
        return (
            LoadJson<List<string>>(InventoryLookupFile) ?? [],
            LoadJson<List<InventoryMetadata>>(InventoryMetadataFile) ?? []);
    }

    public (List<string> Lookup, List<ModelNameMetadata> Metadata) LoadModelData()
    {
        return (
            LoadJson<List<string>>(ModelLookupFile) ?? [],
            LoadJson<List<ModelNameMetadata>>(ModelMetadataFile) ?? []);
    }

    private static void SaveJson<T>(string path, T data)
    {
        var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = false });
        File.WriteAllText(path, json);
    }

    private static T? LoadJson<T>(string path)
    {
        if (!File.Exists(path))
            return default;

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<T>(json);
    }

    private static void SaveVectors(string path, IReadOnlyList<float[]> vectors)
    {
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);

        writer.Write(vectors.Count);
        writer.Write(vectors.Count > 0 ? vectors[0].Length : 0);

        foreach (var vector in vectors)
            foreach (var value in vector)
                writer.Write(value);
    }

    private static float[][] LoadVectors(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);

        var count = reader.ReadInt32();
        var dimension = reader.ReadInt32();
        var vectors = new float[count][];

        for (var i = 0; i < count; i++)
        {
            vectors[i] = new float[dimension];
            for (var j = 0; j < dimension; j++)
                vectors[i][j] = reader.ReadSingle();
        }

        return vectors;
    }

    private static void TouchMarkerFile(string path)
    {
        File.WriteAllText(path, "vector index stored in companion .bin file");
    }
}
