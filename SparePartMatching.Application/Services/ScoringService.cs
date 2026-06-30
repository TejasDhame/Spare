using FuzzySharp;
using SparePartMatching.Core.Interfaces;
using SparePartMatching.Core.Models;

namespace SparePartMatching.Application.Services;

public class ScoringService(ITextProcessingService textProcessing) : IScoringService
{
    public TechnicalScore ComprehensiveScoreCandidate(
        string spareName,
        string spareDetails,
        string candidateText)
    {
        var queryFull = textProcessing.CleanText($"{spareName} {spareDetails}");
        var candidateClean = textProcessing.CleanText(candidateText);

        var qTokens = textProcessing.ExtractTechnicalTokens(queryFull);
        var cTokens = textProcessing.ExtractTechnicalTokens(candidateClean);
        var qDims = textProcessing.ExtractDimensions(queryFull);
        var cDims = textProcessing.ExtractDimensions(candidateClean);
        var qSpecs = textProcessing.ExtractSpecifications(queryFull);
        var cSpecs = textProcessing.ExtractSpecifications(candidateClean);
        var qCodes = textProcessing.ExtractCodes(queryFull);
        var cCodes = textProcessing.ExtractCodes(candidateClean);

        var tokenCoverage = qTokens.Count > 0
            ? qTokens.Intersect(cTokens).Count() / (double)qTokens.Count * 100
            : 50.0;

        var detailsPresent = !string.IsNullOrWhiteSpace(spareDetails) &&
                             !spareDetails.Equals("nan", StringComparison.OrdinalIgnoreCase);

        var detailsScore = detailsPresent
            ? Fuzz.TokenSetRatio(textProcessing.CleanText(spareDetails), candidateClean)
            : 40.0;

        var nameScore = !string.IsNullOrWhiteSpace(spareName)
            ? Fuzz.TokenSetRatio(textProcessing.CleanText(spareName), candidateClean)
            : 0;

        var dimensionScore = 50.0;
        var dimensionPenalty = 0.0;
        var dimensionBonus = 0.0;

        if (qDims.Count > 0 && cDims.Count > 0)
        {
            var exactDimMatches = qDims.Intersect(cDims).ToHashSet();
            if (exactDimMatches.Count > 0)
            {
                if (exactDimMatches.Count == qDims.Count)
                {
                    dimensionScore = 100.0;
                    dimensionBonus = 15;
                }
                else
                {
                    dimensionScore = exactDimMatches.Count / (double)qDims.Count * 100;
                }
            }
            else
            {
                dimensionScore = 0.0;
                dimensionPenalty = -30;
            }
        }
        else if (qDims.Count > 0)
        {
            dimensionScore = 30.0;
            dimensionPenalty = -15;
        }

        var specScore = 50.0;
        var specPenalty = 0.0;
        var specBonus = 0.0;

        if (qSpecs.Count > 0 && cSpecs.Count > 0)
        {
            var matchingSpecs = qSpecs.Count(kv => cSpecs.TryGetValue(kv.Key, out var val) && val == kv.Value);
            if (matchingSpecs > 0)
            {
                specScore = matchingSpecs / (double)qSpecs.Count * 100;
                if (matchingSpecs == qSpecs.Count)
                    specBonus = 10;
                else if (matchingSpecs > qSpecs.Count / 2.0)
                    specBonus = 5;
            }

            if (qSpecs.Any(kv => cSpecs.TryGetValue(kv.Key, out var val) && val != kv.Value))
                specPenalty = -20;
        }

        var codeScore = 50.0;
        if (qCodes.Count > 0 && cCodes.Count > 0)
            codeScore = qCodes.Intersect(cCodes).Any() ? 100.0 : 20.0;
        else if (qCodes.Count > 0)
            codeScore = 30.0;

        var finalScore =
            tokenCoverage * 0.20 +
            detailsScore * 0.20 +
            dimensionScore * 0.25 +
            specScore * 0.15 +
            codeScore * 0.10 +
            nameScore * 0.10;

        finalScore += dimensionPenalty + specPenalty + dimensionBonus + specBonus;

        if (!detailsPresent)
            finalScore = Math.Min(finalScore, 85.0);
        if (dimensionPenalty == -30)
            finalScore = Math.Min(finalScore, 60.0);
        if (specPenalty == -20)
            finalScore = Math.Min(finalScore, 50.0);

        finalScore = Math.Clamp(finalScore, 0.0, 100.0);

        return new TechnicalScore(
            Math.Round(finalScore, 2, MidpointRounding.AwayFromZero),
            Math.Round(tokenCoverage, 2, MidpointRounding.AwayFromZero),
            Math.Round(detailsScore, 2, MidpointRounding.AwayFromZero),
            Math.Round((double)nameScore, 2, MidpointRounding.AwayFromZero),
            Math.Round(dimensionScore, 2, MidpointRounding.AwayFromZero),
            Math.Round(specScore, 2, MidpointRounding.AwayFromZero),
            Math.Round(codeScore, 2, MidpointRounding.AwayFromZero));
    }
}
