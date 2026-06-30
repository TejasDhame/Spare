using FuzzySharp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SparePartMatching.Core.Configuration;
using SparePartMatching.Core.Interfaces;
using SparePartMatching.Core.Models;

namespace SparePartMatching.Application.Services;

public class ExactSpareMatchingService(
    ITextProcessingService textProcessing,
    IOptions<MatchingSettings> settings,
    ILogger<ExactSpareMatchingService> logger) : IExactSpareMatchingService
{
    private readonly MatchingSettings _settings = settings.Value;

    public (List<MatchResult> Results, MatchingSummary Summary) MatchExactSpares(
        IReadOnlyList<VendorPart> spares,
        IReadOnlyList<InventoryItem> inventory)
    {
        logger.LogInformation(
            "Starting JSON exact matching: {SpareCount} spares against {InventoryCount} inventory items",
            spares.Count,
            inventory.Count);

        var index = BuildInventoryIndex(inventory);
        var results = new List<MatchResult>();
        var exactCount = 0;

        foreach (var spare in spares)
        {
            var exactMatches = FindExactMatches(spare, inventory, index);
            var bestMatch = exactMatches
                .OrderByDescending(m => textProcessing.GetArticleModelMatchRank(spare.SpareArticle, m.ModelName))
                .ThenByDescending(m => m.NameScore)
                .ThenByDescending(m => m.DescScore)
                .FirstOrDefault();

            if (bestMatch is null)
            {
                results.Add(CreateNoMatchResult(spare));
                continue;
            }

            results.Add(ToResult(spare, bestMatch));
            exactCount++;
        }

        var total = spares.Count;
        var noMatchCount = total - exactCount;
        var summary = new MatchingSummary(
            total,
            exactCount,
            0,
            exactCount,
            noMatchCount,
            total > 0 ? exactCount / (double)total * 100 : 0,
            0,
            total > 0 ? exactCount / (double)total * 100 : 0,
            total > 0 ? noMatchCount / (double)total * 100 : 0,
            null);

        return (results, summary);
    }

    private List<CandidateMatch> FindExactMatches(
        VendorPart spare,
        IReadOnlyList<InventoryItem> inventory,
        InventoryIndex index)
    {
        var candidateIndices = GetCandidateIndices(spare, inventory, index);
        var candidates = candidateIndices.Count > 0
            ? candidateIndices.Select(i => inventory[i])
            : inventory;

        var exactMatches = new List<CandidateMatch>();

        foreach (var item in candidates)
        {
            var modelName = item.ModelName ?? "";
            var itemLongDesc = item.ItemLongDesc ?? "";
            var mfgName = item.MfgName ?? "";
            var (numScore, matchType) = textProcessing.NumberMatchScore(spare.SpareArticle, modelName);

            var descScore = Fuzz.TokenSetRatio(
                textProcessing.CleanText($"{spare.SparePartName} {spare.SparePartDetails}"),
                textProcessing.CleanText(itemLongDesc));

            var nameScore = Fuzz.TokenSetRatio(
                textProcessing.CleanText(spare.SparePartName),
                textProcessing.CleanText(itemLongDesc));

            var exactByNumberAndText =
                numScore >= 95 &&
                nameScore >= _settings.ExactNameMatchThreshold &&
                descScore >= _settings.ExactNameMatchThreshold;

            var exactByArticleInModel = matchType == "EXACT_ARTICLE_FOUND_IN_MODEL";

            if (!exactByNumberAndText && !exactByArticleInModel)
                continue;

            exactMatches.Add(new CandidateMatch(
                item.RowIndex,
                item.ItemNbr,
                itemLongDesc,
                mfgName,
                modelName,
                numScore,
                matchType,
                nameScore,
                descScore,
                null, null, null, null, null,
                100,
                "EXACT",
                "MATCH"));
        }

        return exactMatches;
    }

    private InventoryIndex BuildInventoryIndex(IReadOnlyList<InventoryItem> inventory)
    {
        var index = new InventoryIndex();

        for (var i = 0; i < inventory.Count; i++)
        {
            var item = inventory[i];
            var mainNumber = textProcessing.ExtractMainNumber(item.ModelName);
            if (!string.IsNullOrWhiteSpace(mainNumber))
            {
                if (!index.ByMainNumber.TryGetValue(mainNumber, out var mainNumberItems))
                {
                    mainNumberItems = [];
                    index.ByMainNumber[mainNumber] = mainNumberItems;
                }

                mainNumberItems.Add(i);
            }

            var normalizedArticle = textProcessing.NormalizeArticle(item.ModelName);
            if (string.IsNullOrWhiteSpace(normalizedArticle))
                continue;

            if (!index.ByArticleInModel.TryGetValue(normalizedArticle, out var articleItems))
            {
                articleItems = [];
                index.ByArticleInModel[normalizedArticle] = articleItems;
            }

            articleItems.Add(i);
        }

        return index;
    }

    private HashSet<int> GetCandidateIndices(
        VendorPart spare,
        IReadOnlyList<InventoryItem> inventory,
        InventoryIndex index)
    {
        var indices = new HashSet<int>();
        var spareNumber = textProcessing.ExtractMainNumber(spare.SpareArticle);
        var normalizedArticle = textProcessing.NormalizeArticle(spare.SpareArticle);

        if (!string.IsNullOrWhiteSpace(normalizedArticle))
        {
            foreach (var (article, articleIndices) in index.ByArticleInModel)
            {
                if (!article.Contains(normalizedArticle, StringComparison.OrdinalIgnoreCase) &&
                    !normalizedArticle.Contains(article, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                foreach (var articleIndex in articleIndices)
                    indices.Add(articleIndex);
            }
        }

        if (string.IsNullOrWhiteSpace(spareNumber))
            return indices;

        if (index.ByMainNumber.TryGetValue(spareNumber, out var exactNumberIndices))
        {
            foreach (var exactNumberIndex in exactNumberIndices)
                indices.Add(exactNumberIndex);
        }

        foreach (var (mainNumber, mainNumberIndices) in index.ByMainNumber)
        {
            if (!mainNumber.Contains(spareNumber, StringComparison.OrdinalIgnoreCase) &&
                !spareNumber.Contains(mainNumber, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var mainNumberIndex in mainNumberIndices)
                indices.Add(mainNumberIndex);
        }

        if (indices.Count > 0)
            return indices;

        for (var i = 0; i < inventory.Count; i++)
        {
            if (textProcessing.ArticleFoundInModel(spare.SpareArticle, inventory[i].ModelName))
                indices.Add(i);
        }

        return indices;
    }

    private static MatchResult ToResult(VendorPart spare, CandidateMatch match) =>
        new(
            spare.SpareArticle,
            spare.SpareDesc,
            spare.SparePartName,
            spare.SparePartDetails,
            match.ItemNbr ?? "",
            match.ItemLongDesc ?? "",
            match.MfgName ?? "",
            match.ModelName ?? "",
            match.NumberMatchScore,
            match.MatchType,
            Math.Round(match.NameScore, 2),
            Math.Round(match.DescScore, 2),
            0, 0, 0, 0, 0,
            match.FinalScore,
            match.MatchConfidence,
            match.MatchStatus);

    private static MatchResult CreateNoMatchResult(VendorPart spare) =>
        new(
            spare.SpareArticle,
            spare.SpareDesc,
            spare.SparePartName,
            spare.SparePartDetails,
            "NO MATCH",
            "NO MATCH",
            "NO MATCH",
            "NO MATCH",
            0,
            "none",
            0, 0, 0, 0, 0, 0, 0,
            0,
            "NONE",
            "NO_MATCH");
}
