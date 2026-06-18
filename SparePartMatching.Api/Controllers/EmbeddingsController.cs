using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SparePartMatching.Api.Configuration;
using SparePartMatching.Api.Models;
using SparePartMatching.Api.Services;

namespace SparePartMatching.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class EmbeddingsController(
    EmbeddingIndexService embeddingIndexService,
    EmbeddingService embeddingService,
    ExcelDataService excelDataService,
    IOptions<MatchingSettings> settings,
    ILogger<EmbeddingsController> logger) : ControllerBase
{
    private readonly MatchingSettings _settings = settings.Value;

    [HttpGet("status")]
    public ActionResult<object> GetStatus()
    {
        return Ok(new
        {
            modelAvailable = embeddingService.ModelAvailable,
            modelPath = _settings.EmbeddingModelPath,
            inventoryEmbeddingsExist = embeddingIndexService.InventoryEmbeddingsExist(),
            modelEmbeddingsExist = embeddingIndexService.ModelEmbeddingsExist(),
            files = embeddingIndexService.GetEmbeddingFilesInfo()
        });
    }

    [HttpPost("build")]
    public ActionResult<object> BuildEmbeddings([FromBody] BuildEmbeddingsRequest? request = null)
    {
        request ??= new BuildEmbeddingsRequest();
        var filePath = string.IsNullOrWhiteSpace(request.ExcelFilePath)
            ? _settings.ExcelFilePath
            : request.ExcelFilePath;

        if (!System.IO.File.Exists(filePath))
            return NotFound(new { message = $"Excel file not found: {filePath}" });

        if (!embeddingService.ModelAvailable)
        {
            return BadRequest(new
            {
                message = "Embedding model not found. Place ONNX model files in the configured model path.",
                modelPath = _settings.EmbeddingModelPath,
                requiredFiles = new[] { "model.onnx", "vocab.json", "merges.txt" }
            });
        }

        var inventory = excelDataService.LoadInventory(filePath, _settings.InventorySheetName);
        var results = new List<BuildIndexResult>();

        try
        {
            if (!request.ModelOnly)
            {
                logger.LogInformation("Building inventory embeddings...");
                results.Add(embeddingIndexService.BuildInventoryIndex(inventory, request.ForceRebuild));
            }

            logger.LogInformation("Building model name embeddings...");
            results.Add(embeddingIndexService.BuildModelNameIndex(
                inventory,
                request.ForceRebuild || request.ModelOnly));

            return Ok(new { results, files = embeddingIndexService.GetEmbeddingFilesInfo() });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to build embeddings");
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpPost("search/inventory")]
    public ActionResult<object> SearchInventory([FromBody] string query, [FromQuery] int? topK = null)
    {
        if (!embeddingIndexService.InventoryEmbeddingsExist())
            return BadRequest(new { message = "Inventory embeddings not built. Call POST /api/embeddings/build first." });

        var k = topK ?? _settings.TopK;
        var index = embeddingIndexService.LoadInventoryIndex();
        var (lookup, metadata) = embeddingIndexService.LoadInventoryData();

        var queryVector = embeddingService.EmbedSingle(query);
        var (indices, scores) = index.Search(queryVector, k);

        var results = indices.Select((idx, i) => new
        {
            index = idx,
            score = Math.Round(scores[i], 4),
            lookupText = lookup.ElementAtOrDefault(idx),
            metadata = metadata.ElementAtOrDefault(idx)
        });

        return Ok(results);
    }

    [HttpPost("search/model")]
    public ActionResult<object> SearchModelNames([FromBody] string query, [FromQuery] int? topK = null)
    {
        if (!embeddingIndexService.ModelEmbeddingsExist())
            return BadRequest(new { message = "Model name embeddings not built. Call POST /api/embeddings/build first." });

        var k = topK ?? _settings.TopK;
        var index = embeddingIndexService.LoadModelIndex();
        var (lookup, metadata) = embeddingIndexService.LoadModelData();

        var queryVector = embeddingService.EmbedSingle(query);
        var (indices, scores) = index.Search(queryVector, k);

        var results = indices.Select((idx, i) => new
        {
            index = idx,
            score = Math.Round(scores[i], 4),
            lookupText = lookup.ElementAtOrDefault(idx),
            metadata = metadata.ElementAtOrDefault(idx)
        });

        return Ok(results);
    }
}
