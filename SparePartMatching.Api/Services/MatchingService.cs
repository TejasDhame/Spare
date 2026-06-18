using FuzzySharp;
using Microsoft.Extensions.Options;
using SparePartMatching.Api.Configuration;
using SparePartMatching.Api.Models;

namespace SparePartMatching.Api.Services;

public class MatchingService(
    TextProcessingService textProcessing,
    ScoringService scoring,
    IOptions<MatchingSettings> settings)
{
    private readonly MatchingSettings _settings = settings.Value;

    public List<CandidateMatch> MatchSpareWithNumberPriority(SparePart spare, IReadOnlyList<InventoryItem> inventory)
    {
        var spareArticle = spare.SpareArticle;
        var spareName = spare.SparePartName;
        var spareDetails = spare.SparePartDetails;
        var spareNum = textProcessing.ExtractMainNumber(spareArticle);

        IEnumerable<InventoryItem> candidates;
        if (string.IsNullOrEmpty(spareNum))
        {
            candidates = inventory;
        }
        else
        {
            var exact = inventory.Where(i =>
                textProcessing.ExtractMainNumber(i.ModelName) == spareNum);
            var partial = inventory.Where(i =>
                i.ModelName?.Contains(spareNum, StringComparison.OrdinalIgnoreCase) == true);

            var indices = exact.Select(i => i.RowIndex)
                .Union(partial.Select(i => i.RowIndex))
                .ToHashSet();

            candidates = inventory.Where(i => indices.Contains(i.RowIndex));
        }

        var candidateList = candidates.ToList();
        if (candidateList.Count == 0)
            candidateList = inventory.ToList();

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
                    null, null, null, null,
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
                scoreResult.FinalScore,
                "COMPREHENSIVE",
                scoreResult.FinalScore >= _settings.HighConfidenceThreshold ? "MATCH" : "NO_MATCH"));
        }

        return exactMatches.Concat(scoredMatches).ToList();
    }

    public (List<SpareMatchResult> Results, MatchingSummary Summary) MatchAllSpares(
        IReadOnlyList<SparePart> spares,
        IReadOnlyList<InventoryItem> inventory)
    {
        var results = new List<SpareMatchResult>();
        var exactCount = 0;
        var comprehensiveCount = 0;
        var noMatchCount = 0;

        foreach (var spare in spares)
        {
            var matches = MatchSpareWithNumberPriority(spare, inventory);

            if (matches.Count > 0)
            {
                var bestMatch = matches.MaxBy(m => m.FinalScore)!;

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

        return (results, summary);
    }

    private static ScoreDistribution? BuildScoreDistribution(List<SpareMatchResult> results)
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

    private static SpareMatchResult ToResult(SparePart spare, CandidateMatch match) =>
        new(
            spare.SpareArticle,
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
            match.FinalScore,
            match.MatchConfidence,
            "MATCH");

    private static SpareMatchResult CreateNoMatchResult(SparePart spare) =>
        new(
            spare.SpareArticle,
            spare.SparePartName,
            spare.SparePartDetails,
            "NO MATCH",
            "NO MATCH",
            "NO MATCH",
            "NO MATCH",
            0,
            "none",
            0, 0, 0, 0, 0, 0,
            0,
            "NONE",
            "NO_MATCH");
}
