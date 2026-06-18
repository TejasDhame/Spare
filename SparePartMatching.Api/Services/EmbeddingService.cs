using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;
using SparePartMatching.Api.Configuration;

namespace SparePartMatching.Api.Services;

public class EmbeddingService : IDisposable
{
    private readonly MatchingSettings _settings;
    private readonly ILogger<EmbeddingService> _logger;
    private readonly object _lock = new();
    private InferenceSession? _session;
    private Tokenizer? _tokenizer;
    private bool _disposed;

    public EmbeddingService(IOptions<MatchingSettings> settings, ILogger<EmbeddingService> logger)
    {
        _settings = settings.Value;
        _logger = logger;
    }

    public bool ModelAvailable
    {
        get
        {
            var modelPath = Path.Combine(_settings.EmbeddingModelPath, "model.onnx");
            var vocabPath = Path.Combine(_settings.EmbeddingModelPath, "vocab.json");
            var mergesPath = Path.Combine(_settings.EmbeddingModelPath, "merges.txt");
            return File.Exists(modelPath) && File.Exists(vocabPath) && File.Exists(mergesPath);
        }
    }

    public void EnsureModelLoaded()
    {
        lock (_lock)
        {
            if (_session is not null)
                return;

            var modelPath = Path.Combine(_settings.EmbeddingModelPath, "model.onnx");
            var vocabPath = Path.Combine(_settings.EmbeddingModelPath, "vocab.json");
            var mergesPath = Path.Combine(_settings.EmbeddingModelPath, "merges.txt");

            if (!File.Exists(modelPath) || !File.Exists(vocabPath) || !File.Exists(mergesPath))
            {
                throw new InvalidOperationException(
                    $"Embedding model not found at '{_settings.EmbeddingModelPath}'. " +
                    "Download BAAI/bge-small-en-v1.5 ONNX model with vocab.json and merges.txt. " +
                    "See README.md for setup instructions.");
            }

            _logger.LogInformation("Loading embedding model from {Path}...", _settings.EmbeddingModelPath);
            _tokenizer = BpeTokenizer.Create(vocabPath, mergesPath);
            _session = new InferenceSession(modelPath);
            _logger.LogInformation("Embedding model loaded successfully.");
        }
    }

    public IReadOnlyList<float[]> EmbedBatch(IReadOnlyList<string> texts)
    {
        EnsureModelLoaded();

        var results = new List<float[]>(texts.Count);
        foreach (var text in texts)
            results.Add(EmbedSingle(text));

        return results;
    }

    public float[] EmbedSingle(string text)
    {
        EnsureModelLoaded();

        const int maxLength = 512;
        var inputIds = _tokenizer!.EncodeToIds(text).Take(maxLength).Select(id => (long)id).ToArray();
        var attentionMask = Enumerable.Repeat(1L, inputIds.Length).ToArray();
        var tokenTypeIds = new long[inputIds.Length];

        var padLength = maxLength - inputIds.Length;
        if (padLength > 0)
        {
            inputIds = inputIds.Concat(Enumerable.Repeat(0L, padLength)).ToArray();
            attentionMask = attentionMask.Concat(Enumerable.Repeat(0L, padLength)).ToArray();
            tokenTypeIds = tokenTypeIds.Concat(Enumerable.Repeat(0L, padLength)).ToArray();
        }

        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("input_ids",
                new DenseTensor<long>(inputIds, [1, inputIds.Length])),
            NamedOnnxValue.CreateFromTensor("attention_mask",
                new DenseTensor<long>(attentionMask, [1, attentionMask.Length]))
        };

        var inputNames = _session!.InputMetadata.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (inputNames.Contains("token_type_ids"))
        {
            inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids",
                new DenseTensor<long>(tokenTypeIds, [1, tokenTypeIds.Length])));
        }

        using var output = _session.Run(inputs);
        var tensor = output.First().AsTensor<float>();
        return MeanPoolAndNormalize(tensor, attentionMask);
    }

    private static float[] MeanPoolAndNormalize(Tensor<float> hiddenStates, long[] attentionMask)
    {
        var seqLen = attentionMask.Length;
        var hiddenSize = hiddenStates.Dimensions[^1];
        var pooled = new float[hiddenSize];
        var tokenCount = 0f;

        for (var i = 0; i < seqLen; i++)
        {
            if (attentionMask[i] == 0)
                continue;

            tokenCount++;
            for (var j = 0; j < hiddenSize; j++)
                pooled[j] += hiddenStates[0, i, j];
        }

        if (tokenCount > 0)
        {
            for (var j = 0; j < hiddenSize; j++)
                pooled[j] /= tokenCount;
        }

        var norm = Math.Sqrt(pooled.Sum(v => v * v));
        if (norm > 0)
        {
            for (var j = 0; j < hiddenSize; j++)
                pooled[j] /= (float)norm;
        }

        return pooled;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _session?.Dispose();
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}
