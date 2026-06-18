using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SparePartMatching.Api.Configuration;
using SparePartMatching.Api.Models;
using SparePartMatching.Api.Services;

namespace SparePartMatching.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class MatchingController(
    MatchingService matchingService,
    ExcelDataService excelDataService,
    IOptions<MatchingSettings> settings,
    ILogger<MatchingController> logger) : ControllerBase
{
    private readonly MatchingSettings _settings = settings.Value;

    [HttpPost("single")]
    public ActionResult<SpareMatchResult> MatchSingle(
        [FromBody] MatchSpareRequest request,
        [FromQuery] string? excelFilePath = null)
    {
        var filePath = ResolveExcelPath(excelFilePath);
        if (!System.IO.File.Exists(filePath))
            return NotFound(new { message = $"Excel file not found: {filePath}" });

        var inventory = excelDataService.LoadInventory(filePath, _settings.InventorySheetName);
        var spare = new SparePart(request.SpareArticle, request.SparePartName, request.SparePartDetails);

        var matches = matchingService.MatchSpareWithNumberPriority(spare, inventory);
        if (matches.Count == 0)
            return Ok(CreateNoMatch(spare));

        var best = matches.MaxBy(m => m.FinalScore)!;
        if (best.MatchStatus != "MATCH")
            return Ok(CreateNoMatch(spare));

        return Ok(new SpareMatchResult(
            spare.SpareArticle,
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

        var inventory = excelDataService.LoadInventory(filePath, _settings.InventorySheetName);
        var spares = request.Spares
            .Select(s => new SparePart(s.SpareArticle, s.SparePartName, s.SparePartDetails))
            .ToList();

        var (results, summary) = matchingService.MatchAllSpares(spares, inventory);
        return Ok(new { results, summary });
    }

    [HttpPost("run")]
    public ActionResult<object> RunFullMatching([FromBody] RunMatchingRequest? request = null)
    {
        request ??= new RunMatchingRequest();
        var filePath = ResolveExcelPath(request.ExcelFilePath);

        if (!System.IO.File.Exists(filePath))
            return NotFound(new { message = $"Excel file not found: {filePath}" });

        logger.LogInformation("Starting full matching from {File}", filePath);

        var inventory = excelDataService.LoadInventory(filePath, _settings.InventorySheetName);
        var spares = excelDataService.LoadSpareParts(filePath, _settings.VendorPartsSheetName);

        var (results, summary) = matchingService.MatchAllSpares(spares, inventory);

        var outputFiles = new Dictionary<string, string>();
        if (request.SaveResultsToExcel)
        {
            var mainOutput = "spare_matches_exact_comprehensive.xlsx";
            var matchesOutput = "matches_only.xlsx";
            var noMatchesOutput = "no_matches.xlsx";

            excelDataService.SaveMatchResults(mainOutput, results);
            excelDataService.SaveMatchResults(
                matchesOutput,
                results.Where(r => r.MatchStatus == "MATCH").ToList());
            excelDataService.SaveMatchResults(
                noMatchesOutput,
                results.Where(r => r.MatchStatus == "NO_MATCH").ToList());

            outputFiles["all"] = mainOutput;
            outputFiles["matches"] = matchesOutput;
            outputFiles["noMatches"] = noMatchesOutput;
        }

        return Ok(new { results, summary, outputFiles });
    }

    [HttpGet("settings")]
    public ActionResult<MatchingSettings> GetSettings() => Ok(_settings);

    private string ResolveExcelPath(string? overridePath) =>
        string.IsNullOrWhiteSpace(overridePath) ? _settings.ExcelFilePath : overridePath;

    private static SpareMatchResult CreateNoMatch(SparePart spare) =>
        new(
            spare.SpareArticle,
            spare.SparePartName,
            spare.SparePartDetails,
            "NO MATCH", "NO MATCH", "NO MATCH", "NO MATCH",
            0, "none", 0, 0, 0, 0, 0, 0, 0, "NONE", "NO_MATCH");
}
