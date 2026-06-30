using System.Text.RegularExpressions;
using SparePartMatching.Core.Interfaces;
using SparePartMatching.Core.Models;

namespace SparePartMatching.Application.Services;

public partial class TextProcessingService : ITextProcessingService
{
    private static readonly HashSet<string> TechnicalStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "MM", "CM", "KG", "BAR", "AIR", "AND", "THE", "FOR",
        "DIA", "DEEP", "GROOVE", "BALL", "BEARING"
    };

    public string CleanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Equals("nan", StringComparison.OrdinalIgnoreCase))
            return string.Empty;

        text = text.ToLowerInvariant();
        text = text.Replace("|", " ")
            .Replace("-", " ")
            .Replace("/", " ")
            .Replace("_", " ")
            .Replace(",", " ")
            .Replace(".", " ");

        text = PunctuationRegex().Replace(text, " ");
        text = WhitespaceRegex().Replace(text, " ");
        return text.Trim();
    }

    public string NormalizeArticle(string? article)
    {
        if (string.IsNullOrWhiteSpace(article))
            return string.Empty;

        return ArticleNormalizeRegex().Replace(article.ToUpperInvariant(), "");
    }

    public bool ArticleFoundInModel(string? spareArticle, string? modelName)
    {
        return GetArticleModelMatchQuality(spareArticle, modelName) == ArticleModelMatchQuality.ExactInModel;
    }

    public ArticleModelMatchQuality GetArticleModelMatchQuality(string? spareArticle, string? modelName)
    {
        if (string.IsNullOrWhiteSpace(spareArticle) || string.IsNullOrWhiteSpace(modelName))
            return ArticleModelMatchQuality.None;

        var normalizedArticle = NormalizeArticle(spareArticle);
        var normalizedModel = NormalizeArticle(modelName);

        if (string.IsNullOrEmpty(normalizedArticle))
            return ArticleModelMatchQuality.None;

        if (normalizedModel.Equals(normalizedArticle, StringComparison.OrdinalIgnoreCase))
            return ArticleModelMatchQuality.ExactInModel;

        if (normalizedModel.EndsWith(normalizedArticle, StringComparison.OrdinalIgnoreCase))
        {
            var prefix = normalizedModel[..^normalizedArticle.Length];
            if (prefix.Length <= 2)
                return ArticleModelMatchQuality.ExactInModel;
        }

        if (normalizedModel.Contains(normalizedArticle, StringComparison.OrdinalIgnoreCase))
            return ArticleModelMatchQuality.PartialInModel;

        return ArticleModelMatchQuality.None;
    }

    public int GetArticleModelMatchRank(string? spareArticle, string? modelName)
    {
        var quality = GetArticleModelMatchQuality(spareArticle, modelName);
        if (quality == ArticleModelMatchQuality.None)
            return 0;

        var normalizedArticle = NormalizeArticle(spareArticle);
        var normalizedModel = NormalizeArticle(modelName);
        var lengthDelta = Math.Abs(normalizedModel.Length - normalizedArticle.Length);

        return quality switch
        {
            ArticleModelMatchQuality.ExactInModel => 1000 - lengthDelta,
            ArticleModelMatchQuality.PartialInModel => 500 - lengthDelta,
            _ => 0
        };
    }

    public string ExtractMainNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var nums = NumberRegex().Matches(text)
            .Select(m => m.Value)
            .Where(n => n.Length > 0)
            .ToList();

        if (nums.Count == 0)
            return string.Empty;

        return nums.OrderByDescending(n => n.Length).First();
    }

    public (double Score, string MatchType) NumberMatchScore(string? spareArticle, string? modelName)
    {
        var articleQuality = GetArticleModelMatchQuality(spareArticle, modelName);
        if (articleQuality == ArticleModelMatchQuality.ExactInModel)
            return (100, "EXACT_ARTICLE_FOUND_IN_MODEL");

        var spareNum = ExtractMainNumber(spareArticle);
        var modelNum = ExtractMainNumber(modelName);

        if (articleQuality == ArticleModelMatchQuality.PartialInModel)
            return (95, "partial");

        if (string.IsNullOrEmpty(spareNum) || string.IsNullOrEmpty(modelNum))
            return (0, "none");

        if (spareNum == modelNum)
            return (100, "exact");

        if (modelName?.Contains(spareNum, StringComparison.OrdinalIgnoreCase) == true)
            return (95, "partial");

        if (spareArticle?.Contains(modelNum, StringComparison.OrdinalIgnoreCase) == true)
            return (95, "partial");

        return (0, "none");
    }

    public HashSet<string> ExtractTechnicalTokens(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        text = text.ToUpperInvariant();
        text = DiameterRegex1().Replace(text, "DIA$1");
        text = DiameterRegex2().Replace(text, "DIA$1");
        text = DiameterRegex3().Replace(text, "DIA$1");
        text = DiameterRegex4().Replace(text, "DIA$1");
        text = DiameterRegex5().Replace(text, "DIA$1.$2");
        text = MmWordRegex().Replace(text, "");
        text = text.Replace("*", "X");
        text = XSpacingRegex().Replace(text, "X");
        text = DecimalCommaRegex().Replace(text, "$1.$2");

        var tokens = TokenRegex().Matches(text).Select(m => m.Value);
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var token in tokens)
        {
            if (token.Length < 2 || TechnicalStopwords.Contains(token))
                continue;
            result.Add(token);
        }

        return result;
    }

    public HashSet<string> ExtractDimensions(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        text = text.ToLowerInvariant();
        text = LowerDiameterRegex1().Replace(text, "dia$1");
        text = LowerDiameterRegex2().Replace(text, "dia$1");
        text = LowerDiameterRegex3().Replace(text, "dia$1");
        text = LowerDiameterRegex4().Replace(text, "dia$1.$2");
        text = text.Replace("*", "x").Replace(",", "x");
        text = LowerDecimalRegex().Replace(text, "$1.$2");
        text = LowerMmRegex().Replace(text, "");
        text = LowerInchRegex().Replace(text, "");
        text = LowerInWordRegex().Replace(text, "");
        text = LowerXSpacingRegex().Replace(text, "x");
        text = WhitespaceRegex().Replace(text, " ").Trim();

        var dimensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in DiaTwoDimRegex().Matches(text))
            dimensions.Add($"dia{m.Groups[1].Value}x{m.Groups[2].Value}");

        foreach (Match m in DiaOneDimRegex().Matches(text))
            dimensions.Add($"dia{m.Groups[1].Value}");

        foreach (Match m in ThreeDimRegex().Matches(text))
            dimensions.Add($"{m.Groups[1].Value}x{m.Groups[2].Value}x{m.Groups[3].Value}");

        foreach (Match m in MultiDimRegex().Matches(text))
        {
            if (m.Value.Contains('x') && m.Value.Length < 20)
                dimensions.Add(m.Value);
        }

        foreach (Match m in SingleNumberRegex().Matches(text))
        {
            if (double.TryParse(m.Value, out var val) && val is >= 1 and <= 500)
                dimensions.Add(m.Value);
        }

        return dimensions;
    }

    public Dictionary<string, string> ExtractSpecifications(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new Dictionary<string, string>();

        var txt = text.ToUpperInvariant();
        var specs = new Dictionary<string, string>();

        var voltageMatch = VoltageRegex().Match(txt);
        if (voltageMatch.Success)
            specs["voltage"] = $"{voltageMatch.Groups[1].Value}V";

        var materialMatch = MaterialRegex().Match(txt);
        if (materialMatch.Success)
            specs["material"] = materialMatch.Groups[1].Value;

        var pressureMatch = PressureRegex().Match(txt);
        if (pressureMatch.Success)
            specs["pressure"] = $"{pressureMatch.Groups[1].Value}{pressureMatch.Groups[2].Value}";

        return specs;
    }

    public HashSet<string> ExtractCodes(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var upper = text.ToUpperInvariant();
        var noSpaces = upper.Replace(" ", "").Replace("-", "").Replace(".", "");
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in AlphanumericRegex().Matches(noSpaces))
        {
            var token = m.Value;
            var hasAlpha = token.Any(char.IsLetter);
            var hasDigit = token.Any(char.IsDigit);
            if (hasAlpha && hasDigit && token.Length >= 3)
                codes.Add(token);
        }

        foreach (Match m in HyphenatedCodeRegex().Matches(upper))
            codes.Add(m.Value.Replace("-", "").Replace(".", ""));

        return codes;
    }

    public string CreateMasterText(InventoryItem row)
    {
        var fields = new[]
        {
            row.Itemdesc ?? "",
            row.Itemnum ?? "",
            row.Manufacturer ?? "",
            row.Vendor ?? "",
            row.ItemLongDesc ?? ""
        };
        return CleanText(string.Join(" ", fields));
    }

    public string CreateModelText(InventoryItem row) =>
        CleanText($"{row.ModelName} {row.MfgName} {row.ItemLongDesc}");

    [GeneratedRegex(@"[^A-Z0-9]")]
    private static partial Regex ArticleNormalizeRegex();

    [GeneratedRegex(@"[()\[\]{};:+*=]")]
    private static partial Regex PunctuationRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"ø\s*(\d+(?:[.,]\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex DiameterRegex1();

    [GeneratedRegex(@"DIA\s*(\d+(?:[.,]\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex DiameterRegex2();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*MM\s*DIA", RegexOptions.IgnoreCase)]
    private static partial Regex DiameterRegex3();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*DIA", RegexOptions.IgnoreCase)]
    private static partial Regex DiameterRegex4();

    [GeneratedRegex(@"\b0(\d+)\s+(\d+)")]
    private static partial Regex DiameterRegex5();

    [GeneratedRegex(@"\bMM\b", RegexOptions.IgnoreCase)]
    private static partial Regex MmWordRegex();

    [GeneratedRegex(@"\s*X\s*")]
    private static partial Regex XSpacingRegex();

    [GeneratedRegex(@"(\d+),(\d+)")]
    private static partial Regex DecimalCommaRegex();

    [GeneratedRegex(@"[A-Z0-9]+(?:[-\.][A-Z0-9]+)*")]
    private static partial Regex TokenRegex();

    [GeneratedRegex(@"ø\s*(\d+(?:[.,]\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex LowerDiameterRegex1();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*mm\s*dia", RegexOptions.IgnoreCase)]
    private static partial Regex LowerDiameterRegex2();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*dia", RegexOptions.IgnoreCase)]
    private static partial Regex LowerDiameterRegex3();

    [GeneratedRegex(@"\b0(\d+)\s+(\d+)")]
    private static partial Regex LowerDiameterRegex4();

    [GeneratedRegex(@"(\d+)[.,](\d+)")]
    private static partial Regex LowerDecimalRegex();

    [GeneratedRegex(@"\bmm\b", RegexOptions.IgnoreCase)]
    private static partial Regex LowerMmRegex();

    [GeneratedRegex(@"\binch\b", RegexOptions.IgnoreCase)]
    private static partial Regex LowerInchRegex();

    [GeneratedRegex(@"\bin\b", RegexOptions.IgnoreCase)]
    private static partial Regex LowerInWordRegex();

    [GeneratedRegex(@"\s*x\s*")]
    private static partial Regex LowerXSpacingRegex();

    [GeneratedRegex(@"dia(\d+(?:\.\d+)?)x(\d+(?:\.\d+)?)")]
    private static partial Regex DiaTwoDimRegex();

    [GeneratedRegex(@"dia(\d+(?:\.\d+)?)")]
    private static partial Regex DiaOneDimRegex();

    [GeneratedRegex(@"(\d+(?:\.\d+)?)x(\d+(?:\.\d+)?)x(\d+(?:\.\d+)?)")]
    private static partial Regex ThreeDimRegex();

    [GeneratedRegex(@"(\d+(?:\.\d+)?x\d+(?:\.\d+)?(?:x\d+(?:\.\d+)?)?)")]
    private static partial Regex MultiDimRegex();

    [GeneratedRegex(@"\b(\d+(?:\.\d+)?)\b")]
    private static partial Regex SingleNumberRegex();

    [GeneratedRegex(@"(\d+)\s*(V|VOLTS)", RegexOptions.IgnoreCase)]
    private static partial Regex VoltageRegex();

    [GeneratedRegex(@"\b(VA|STG|AL|ST|SS|STEEL)\b")]
    private static partial Regex MaterialRegex();

    [GeneratedRegex(@"(\d+)\s*(LB|BAR|PSI)", RegexOptions.IgnoreCase)]
    private static partial Regex PressureRegex();

    [GeneratedRegex(@"[A-Z0-9]{2,}")]
    private static partial Regex AlphanumericRegex();

    [GeneratedRegex(@"[A-Z0-9]+[-\.][A-Z0-9]+")]
    private static partial Regex HyphenatedCodeRegex();
}
