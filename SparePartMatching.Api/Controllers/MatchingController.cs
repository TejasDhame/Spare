using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SparePartMatching.Api.Models;
using SparePartMatching.Api.Services;
using SparePartMatching.Core.Configuration;
using SparePartMatching.Core.Interfaces;
using SparePartMatching.Core.Models;

namespace SparePartMatching.Api.Controllers;

[ApiController]
[Route("api/matching")]
public class MatchingController(
    ISpareMatchingService matchingService,
    IExcelService excelService,
    IEmbeddingService embeddingService,
    IEmbeddingIndexService embeddingIndexService,
    MatchingJobState jobState,
    IOptions<MatchingSettings> settings,
    ILogger<MatchingController> logger) : ControllerBase
{
    private readonly MatchingSettings _settings = settings.Value;

    [HttpGet("status")]
    public ActionResult<MatchingJobStatus> GetStatus()
    {
        var status = jobState.GetStatus();
        return Ok(status with
        {
            ModelAvailable = embeddingService.ModelAvailable,
            InventoryIndexReady = embeddingIndexService.InventoryEmbeddingsExist(),
            ModelIndexReady = embeddingIndexService.ModelEmbeddingsExist()
        });
    }

    [HttpPost("rebuild-index")]
    public ActionResult<object> RebuildIndex([FromBody] RebuildIndexRequest? request = null)
    {
        request ??= new RebuildIndexRequest();
        var filePath = ResolveExcelPath(request.ExcelFilePath);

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

        jobState.SetRunning("Rebuilding embedding index...");

        try
        {
            var inventorySheet = request.InventorySheetName ?? _settings.InventorySheetName;
            var inventory = excelService.LoadInventory(filePath, inventorySheet);
            var results = new List<BuildIndexResult>();

            if (!request.ModelOnly)
            {
                logger.LogInformation("Building inventory embeddings...");
                results.Add(embeddingIndexService.BuildInventoryIndex(inventory, request.ForceRebuild));
            }

            logger.LogInformation("Building model name embeddings...");
            results.Add(embeddingIndexService.BuildModelNameIndex(
                inventory,
                request.ForceRebuild || request.ModelOnly));

            jobState.SetIdle(new MatchingJobStatus(
                "Idle",
                embeddingService.ModelAvailable,
                embeddingIndexService.InventoryEmbeddingsExist(),
                embeddingIndexService.ModelEmbeddingsExist(),
                inventory.Count,
                null,
                null,
                DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC"),
                "Index rebuild complete"));

            return Ok(new { results, files = embeddingIndexService.GetEmbeddingFilesInfo() });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to rebuild index");
            jobState.Update(s => s with { State = "Error", Message = ex.Message });
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpPost("run")]
    public ActionResult<object> RunFullMatching([FromBody] RunMatchingRequest? request = null)
    {
        request ??= new RunMatchingRequest();
        var filePath = ResolveExcelPath(request.ExcelFilePath);
        var outputFormat = request.OutputFormat ?? _settings.OutputFormat;
        var outputDir = request.OutputDirectory ?? Directory.GetCurrentDirectory();

        if (!System.IO.File.Exists(filePath))
            return NotFound(new { message = $"Excel file not found: {filePath}" });

        jobState.SetRunning($"Matching from {Path.GetFileName(filePath)}...");

        try
        {
            logger.LogInformation("Starting full matching from {File}", filePath);

            var inventorySheet = request.InventorySheetName ?? _settings.InventorySheetName;
            var vendorSheet = request.VendorPartsSheetName ?? _settings.VendorPartsSheetName;

            var inventory = excelService.LoadInventory(filePath, inventorySheet);
            var spares = excelService.LoadVendorParts(filePath, vendorSheet);

            if (request.RebuildEmbeddings && embeddingService.ModelAvailable)
            {
                logger.LogInformation("Rebuilding embeddings before matching...");
                embeddingIndexService.BuildInventoryIndex(inventory, forceRebuild: true);
                embeddingIndexService.BuildModelNameIndex(inventory, forceRebuild: true);
            }

            var (results, summary) = matchingService.MatchAllSpares(spares, inventory);

            var outputFiles = new Dictionary<string, string>();
            if (request.SaveResultsToExcel)
            {
                Directory.CreateDirectory(outputDir);

                var mainOutput = Path.Combine(outputDir, "spare_matches_exact_comprehensive.xlsx");
                var matchesOutput = Path.Combine(outputDir, "matches_only.xlsx");
                var noMatchesOutput = Path.Combine(outputDir, "no_matches.xlsx");
                var korberOutput = Path.Combine(outputDir, "Korber_Results.xlsx");

                excelService.SaveMatchResults(mainOutput, results, "comprehensive");
                excelService.SaveMatchResults(
                    matchesOutput,
                    results.Where(r => r.MatchStatus == "MATCH").ToList(),
                    "comprehensive");
                excelService.SaveMatchResults(
                    noMatchesOutput,
                    results.Where(r => r.MatchStatus == "NO_MATCH").ToList(),
                    "comprehensive");

                if (outputFormat.Equals("korber", StringComparison.OrdinalIgnoreCase))
                    excelService.SaveKorberResults(korberOutput, results, summary);

                outputFiles["all"] = mainOutput;
                outputFiles["matches"] = matchesOutput;
                outputFiles["noMatches"] = noMatchesOutput;
                if (outputFormat.Equals("korber", StringComparison.OrdinalIgnoreCase))
                    outputFiles["korberResults"] = korberOutput;
            }

            jobState.SetIdle(new MatchingJobStatus(
                "Idle",
                embeddingService.ModelAvailable,
                embeddingIndexService.InventoryEmbeddingsExist(),
                embeddingIndexService.ModelEmbeddingsExist(),
                inventory.Count,
                spares.Count,
                summary.TotalMatches,
                DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC"),
                "Matching complete"));

            return Ok(new { results, summary, outputFiles });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Matching run failed");
            jobState.Update(s => s with { State = "Error", Message = ex.Message });
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpPost("single")]
    public ActionResult<MatchResult> MatchSingle(
        [FromBody] MatchSpareRequest request,
        [FromQuery] string? excelFilePath = null,
        [FromQuery] string? inventorySheetName = null)
    {
        var filePath = ResolveExcelPath(excelFilePath);
        if (!System.IO.File.Exists(filePath))
            return NotFound(new { message = $"Excel file not found: {filePath}" });

        var inventory = excelService.LoadInventory(filePath, inventorySheetName ?? _settings.InventorySheetName);
        var spare = new VendorPart(
            request.SpareArticle,
            request.SpareDesc,
            request.SparePartName,
            request.SparePartDetails);

        var index = matchingService.BuildInventoryIndex(inventory);
        var matches = matchingService.MatchSpareWithNumberPriority(spare, inventory, index);

        if (matches.Count == 0)
            return Ok(CreateNoMatch(spare));

        var best = matches.MaxBy(m => m.FinalScore)!;
        if (best.MatchStatus != "MATCH")
            return Ok(CreateNoMatch(spare));

        return Ok(new MatchResult(
            spare.SpareArticle,
            spare.SpareDesc,
            spare.SparePartName,
            spare.SparePartDetails,
            best.ItemNbr ?? "",
            best.ItemLongDesc ?? "",
            best.MfgName ?? "",
            best.ModelName ?? "",
            best.NumberMatchScore,
            best.MatchType,
            Math.Round(best.NameScore, 2),
            Math.Round(best.DescScore, 2),
            Math.Round(best.TokenCoverage ?? 0, 2),
            Math.Round(best.DimensionScore ?? 0, 2),
            Math.Round(best.SpecScore ?? 0, 2),
            Math.Round(best.CodeScore ?? 0, 2),
            Math.Round(best.EmbeddingScore ?? 0, 2),
            best.FinalScore,
            best.MatchConfidence,
            "MATCH"));
    }

    [HttpPost("batch")]
    public ActionResult<object> MatchBatch(
        [FromBody] MatchBatchRequest request,
        [FromQuery] string? excelFilePath = null)
    {
        var filePath = ResolveExcelPath(excelFilePath);
        if (!System.IO.File.Exists(filePath))
            return NotFound(new { message = $"Excel file not found: {filePath}" });

        var inventory = excelService.LoadInventory(filePath, _settings.InventorySheetName);
        var spares = request.Spares
            .Select(s => new VendorPart(s.SpareArticle, s.SpareDesc, s.SparePartName, s.SparePartDetails))
            .ToList();

        var (results, summary) = matchingService.MatchAllSpares(spares, inventory);
        return Ok(new { results, summary });
    }

    [HttpGet("settings")]
    public ActionResult<MatchingSettings> GetSettings() => Ok(_settings);

    private string ResolveExcelPath(string? overridePath) =>
        string.IsNullOrWhiteSpace(overridePath) ? _settings.ExcelFilePath : overridePath;

    private static MatchResult CreateNoMatch(VendorPart spare) =>
        new(
            spare.SpareArticle,
            spare.SpareDesc,
            spare.SparePartName,
            spare.SparePartDetails,
            "NO MATCH", "NO MATCH", "NO MATCH", "NO MATCH",
            0, "none", 0, 0, 0, 0, 0, 0, 0, 0, "NONE", "NO_MATCH");
}
