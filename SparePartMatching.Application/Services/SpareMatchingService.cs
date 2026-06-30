using FuzzySharp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SparePartMatching.Core.Configuration;
using SparePartMatching.Core.Interfaces;
using SparePartMatching.Core.Models;

namespace SparePartMatching.Application.Services;

public class SpareMatchingService(
    ITextProcessingService textProcessing,
    IScoringService scoring,
    IOptions<MatchingSettings> settings,
    ILogger<SpareMatchingService> logger) : ISpareMatchingService
{
    private readonly MatchingSettings _settings = settings.Value;

    public InventoryIndex BuildInventoryIndex(IReadOnlyList<InventoryItem> inventory)
    {
        logger.LogInformation("Building inventory lookup index for {Count} items...", inventory.Count);

        var index = new InventoryIndex();

        for (var i = 0; i < inventory.Count; i++)
        {
            var item = inventory[i];
            var mainNum = textProcessing.ExtractMainNumber(item.ModelName);
            if (!string.IsNullOrEmpty(mainNum))
            {
                if (!index.ByMainNumber.TryGetValue(mainNum, out var list))
                {
                    list = [];
                    index.ByMainNumber[mainNum] = list;
                }
                list.Add(i);
            }

            var normalizedArticle = textProcessing.NormalizeArticle(item.ModelName);
            if (!string.IsNullOrEmpty(normalizedArticle))
            {
                if (!index.ByArticleInModel.TryGetValue(normalizedArticle, out var articleList))
                {
                    articleList = [];
                    index.ByArticleInModel[normalizedArticle] = articleList;
                }
                articleList.Add(i);
            }
        }

        logger.LogInformation(
            "Inventory index built: {NumberKeys} number keys, {ArticleKeys} article keys",
            index.ByMainNumber.Count,
            index.ByArticleInModel.Count);

        return index;
    }

    public List<CandidateMatch> MatchSpareWithNumberPriority(
        VendorPart spare,
        IReadOnlyList<InventoryItem> inventory,
        InventoryIndex? index = null)
    {
        var spareArticle = spare.SpareArticle;
        var spareName = spare.SparePartName;
        var spareDetails = spare.SparePartDetails;
        var spareNum = textProcessing.ExtractMainNumber(spareArticle);
        var normalizedArticle = textProcessing.NormalizeArticle(spareArticle);

        HashSet<int> candidateIndices;

        if (index is not null)
        {
            candidateIndices = [];

            if (!string.IsNullOrEmpty(normalizedArticle))
            {
                foreach (var kv in index.ByArticleInModel)
                {
                    if (kv.Key.Contains(normalizedArticle, StringComparison.OrdinalIgnoreCase) ||
                        normalizedArticle.Contains(kv.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var idx in kv.Value)
                            candidateIndices.Add(idx);
                    }
                }
            }

            if (!string.IsNullOrEmpty(spareNum))
            {
                if (index.ByMainNumber.TryGetValue(spareNum, out var exactIndices))
                {
                    foreach (var idx in exactIndices)
                        candidateIndices.Add(idx);
                }

                foreach (var kv in index.ByMainNumber)
                {
                    if (kv.Key.Contains(spareNum, StringComparison.OrdinalIgnoreCase) ||
                        spareNum.Contains(kv.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var idx in kv.Value)
                            candidateIndices.Add(idx);
                    }
                }
            }
        }
        else
        {
            candidateIndices = GetCandidatesWithoutIndex(spareArticle, spareNum, inventory);
        }

        var candidateList = candidateIndices.Count > 0
            ? candidateIndices.Select(i => inventory[i]).ToList()
            : inventory.ToList();

        var exactMatches = new List<CandidateMatch>();
        var scoredMatches = new List<CandidateMatch>();

        foreach (var invRow in candidateList)
        {
            var modelName = invRow.ModelName ?? "";
            var itemLongDesc = invRow.ItemLongDesc ?? "";
            var mfgName = invRow.MfgName ?? "";

            var (numScore, matchType) = textProcessing.NumberMatchScore(spareArticle, modelName);

            var descScore = Fuzz.TokenSetRatio(
                textProcessing.CleanText($"{spareName} {spareDetails}"),
                textProcessing.CleanText(itemLongDesc));

            var nameScore = Fuzz.TokenSetRatio(
                textProcessing.CleanText(spareName),
                textProcessing.CleanText(itemLongDesc));

            if (numScore >= 95 &&
                nameScore >= _settings.ExactNameMatchThreshold &&
                descScore >= _settings.ExactNameMatchThreshold)
            {
                exactMatches.Add(new CandidateMatch(
                    invRow.RowIndex,
                    invRow.ItemNbr,
                    itemLongDesc,
                    mfgName,
                    modelName,
                    numScore,
                    matchType,
                    nameScore,
                    descScore,
                    null, null, null, null, null,
                    100.0,
                    "EXACT",
                    "MATCH"));
                continue;
            }

            if (matchType == "EXACT_ARTICLE_FOUND_IN_MODEL")
            {
                exactMatches.Add(new CandidateMatch(
                    invRow.RowIndex,
                    invRow.ItemNbr,
                    itemLongDesc,
                    mfgName,
                    modelName,
                    numScore,
                    matchType,
                    nameScore,
                    descScore,
                    null, null, null, null, null,
                    100.0,
                    "EXACT",
                    "MATCH"));
                continue;
            }

            var candidateText = $"{itemLongDesc} {modelName} {mfgName}";
            var scoreResult = scoring.ComprehensiveScoreCandidate(spareName, spareDetails, candidateText);

            scoredMatches.Add(new CandidateMatch(
                invRow.RowIndex,
                invRow.ItemNbr,
                itemLongDesc,
                mfgName,
                modelName,
                numScore,
                matchType,
                scoreResult.NameScore,
                scoreResult.DetailsScore,
                scoreResult.TokenCoverage,
                scoreResult.DimensionScore,
                scoreResult.SpecScore,
                scoreResult.CodeScore,
                scoreResult.EmbeddingScore,
                scoreResult.FinalScore,
                "COMPREHENSIVE",
                scoreResult.FinalScore >= _settings.HighConfidenceThreshold ? "MATCH" : "NO_MATCH"));
        }

        return exactMatches.Concat(scoredMatches).ToList();
    }

    public (List<MatchResult> Results, MatchingSummary Summary) MatchAllSpares(
        IReadOnlyList<VendorPart> spares,
        IReadOnlyList<InventoryItem> inventory)
    {
        logger.LogInformation(
            "Starting matching: {SpareCount} vendor parts against {InventoryCount} inventory items",
            spares.Count,
            inventory.Count);

        var index = BuildInventoryIndex(inventory);
        var results = new List<MatchResult>();
        var exactCount = 0;
        var comprehensiveCount = 0;
        var noMatchCount = 0;

        for (var i = 0; i < spares.Count; i++)
        {
            var spare = spares[i];
            if (i > 0 && i % 50 == 0)
                logger.LogInformation("Matching progress: {Current}/{Total}", i, spares.Count);

            var matches = MatchSpareWithNumberPriority(spare, inventory, index);

            if (matches.Count > 0)
            {
                var bestMatch = matches
                    .OrderByDescending(m => textProcessing.GetArticleModelMatchRank(spare.SpareArticle, m.ModelName))
                    .ThenByDescending(m => m.FinalScore)
                    .First();

                if (bestMatch.MatchStatus == "MATCH")
                {
                    results.Add(ToResult(spare, bestMatch));

                    if (bestMatch.MatchConfidence == "EXACT")
                        exactCount++;
                    else
                        comprehensiveCount++;
                }
                else
                {
                    results.Add(CreateNoMatchResult(spare));
                    noMatchCount++;
                }
            }
            else
            {
                results.Add(CreateNoMatchResult(spare));
                noMatchCount++;
            }
        }

        var total = spares.Count;
        var summary = new MatchingSummary(
            total,
            exactCount,
            comprehensiveCount,
            exactCount + comprehensiveCount,
            noMatchCount,
            total > 0 ? exactCount / (double)total * 100 : 0,
            total > 0 ? comprehensiveCount / (double)total * 100 : 0,
            total > 0 ? (exactCount + comprehensiveCount) / (double)total * 100 : 0,
            total > 0 ? noMatchCount / (double)total * 100 : 0,
            BuildScoreDistribution(results));

        logger.LogInformation(
            "Matching complete: {Exact} exact, {Comprehensive} comprehensive, {NoMatch} no match",
            exactCount,
            comprehensiveCount,
            noMatchCount);

        return (results, summary);
    }

    private HashSet<int> GetCandidatesWithoutIndex(
        string spareArticle,
        string spareNum,
        IReadOnlyList<InventoryItem> inventory)
    {
        var indices = new HashSet<int>();

        if (string.IsNullOrEmpty(spareNum))
            return indices;

        for (var i = 0; i < inventory.Count; i++)
        {
            var item = inventory[i];
            if (textProcessing.ExtractMainNumber(item.ModelName) == spareNum ||
                item.ModelName?.Contains(spareNum, StringComparison.OrdinalIgnoreCase) == true ||
                textProcessing.ArticleFoundInModel(spareArticle, item.ModelName))
            {
                indices.Add(i);
            }
        }

        return indices;
    }

    private static ScoreDistribution? BuildScoreDistribution(List<MatchResult> results)
    {
        var comprehensive = results
            .Where(r => r.MatchStatus == "MATCH" && r.MatchConfidence == "COMPREHENSIVE")
            .ToList();

        if (comprehensive.Count == 0)
            return null;

        return new ScoreDistribution(
            comprehensive.Count(r => r.FinalScore >= 90),
            comprehensive.Count(r => r.FinalScore is >= 80 and < 90),
            comprehensive.Count(r => r.FinalScore is >= 75 and < 80));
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
            Math.Round(match.TokenCoverage ?? 0, 2),
            Math.Round(match.DimensionScore ?? 0, 2),
            Math.Round(match.SpecScore ?? 0, 2),
            Math.Round(match.CodeScore ?? 0, 2),
            Math.Round(match.EmbeddingScore ?? 0, 2),
            match.FinalScore,
            match.MatchConfidence,
            "MATCH");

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
