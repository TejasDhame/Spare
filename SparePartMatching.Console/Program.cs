using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SparePartMatching.Application;
using SparePartMatching.Core.Configuration;
using SparePartMatching.Core.Interfaces;
using SparePartMatching.Infrastructure;

var excelPath = args.Length > 0
    ? args[0]
    : Path.Combine("..", "SparePartMatching.Api", "Exel", "Lilly Spare Reconcilation Results_4June.xlsx");

if (!File.Exists(excelPath))
{
    Console.Error.WriteLine($"Excel file not found: {Path.GetFullPath(excelPath)}");
    return 1;
}

var services = new ServiceCollection();
services.AddLogging(b => b.AddConsole().SetMinimumLevel(LogLevel.Information));
services.Configure<MatchingSettings>(o =>
{
    o.InventorySheetName = "Inventory_Data";
    o.VendorPartsSheetName = "Korber_Partdata";
    o.HighConfidenceThreshold = 75;
});
services.AddApplication();
services.AddInfrastructure();

var provider = services.BuildServiceProvider();
var excel = provider.GetRequiredService<IExcelService>();
var matching = provider.GetRequiredService<ISpareMatchingService>();
var logger = provider.GetRequiredService<ILogger<Program>>();

logger.LogInformation("Loading data from {Path}", Path.GetFullPath(excelPath));
var sw = System.Diagnostics.Stopwatch.StartNew();

var inventory = excel.LoadInventory(excelPath, "Inventory_Data");
var spares = excel.LoadVendorParts(excelPath, "Korber_Partdata");

logger.LogInformation("Loaded {Inv} inventory, {Spare} spares. Starting match...", inventory.Count, spares.Count);

var (results, summary) = matching.MatchAllSpares(spares, inventory);
sw.Stop();

var outputDir = Path.Combine(Directory.GetCurrentDirectory(), "output");
Directory.CreateDirectory(outputDir);

excel.SaveMatchResults(Path.Combine(outputDir, "spare_matches_exact_comprehensive.xlsx"), results, "comprehensive");
excel.SaveMatchResults(
    Path.Combine(outputDir, "matches_only.xlsx"),
    results.Where(r => r.MatchStatus == "MATCH").ToList(),
    "comprehensive");
excel.SaveMatchResults(
    Path.Combine(outputDir, "no_matches.xlsx"),
    results.Where(r => r.MatchStatus == "NO_MATCH").ToList(),
    "comprehensive");
excel.SaveKorberResults(Path.Combine(outputDir, "Korber_Results.xlsx"), results, summary);

Console.WriteLine();
Console.WriteLine($"Completed in {sw.Elapsed.TotalSeconds:F1}s");
Console.WriteLine($"Total: {summary.TotalSpares} | Exact: {summary.ExactMatches} | Comprehensive: {summary.ComprehensiveMatches} | No Match: {summary.NoMatches}");
Console.WriteLine($"Output: {Path.GetFullPath(outputDir)}");

return 0;
