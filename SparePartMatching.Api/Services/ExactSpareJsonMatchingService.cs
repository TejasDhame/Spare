using Microsoft.Extensions.Options;
using SparePartMatching.Api.Models;
using SparePartMatching.Core.Configuration;
using SparePartMatching.Core.Interfaces;
using SparePartMatching.Core.Models;

namespace SparePartMatching.Api.Services;

public interface IExactSpareJsonMatchingService
{
    ExactSpareJsonMatchingResponse MatchExact(IReadOnlyList<ExactSpareJsonRequest> request);
}

public class ExactSpareJsonMatchingService(
    IExactSpareMatchingService exactMatchingService,
    IExcelService excelService,
    IOptions<MatchingSettings> settings) : IExactSpareJsonMatchingService
{
    private readonly MatchingSettings _settings = settings.Value;

    public ExactSpareJsonMatchingResponse MatchExact(IReadOnlyList<ExactSpareJsonRequest> request)
    {
        var inventory = excelService.LoadInventory(_settings.ExcelFilePath, _settings.InventorySheetName);
        if (inventory.Count == 0)
        {
            return new ExactSpareJsonMatchingResponse
            {
                Results = [],
                Summary = null,
                InventoryCount = 0,
                SpareCount = request.Count
            };
        }

        var spares = request
            .Select(item => new VendorPart(
                item.PartNumber,
                item.Description,
                item.Description,
                string.Empty))
            .ToList();

        var (results, summary) = exactMatchingService.MatchExactSpares(spares, inventory);

        return new ExactSpareJsonMatchingResponse
        {
            Results = results,
            Summary = summary,
            InventoryCount = inventory.Count,
            SpareCount = spares.Count
        };
    }
}
