namespace SparePartMatching.Api.Services;

public class VectorIndex
{
    private float[][] _vectors = [];
    private readonly object _lock = new();

    public int Count => _vectors.Length;

    public void Add(IReadOnlyList<float[]> vectors)
    {
        lock (_lock)
        {
            _vectors = vectors.Select(Normalize).ToArray();
        }
    }

    public (int[] Indices, float[] Scores) Search(float[] query, int topK)
    {
        lock (_lock)
        {
            if (_vectors.Length == 0)
                return ([], []);

            var normalizedQuery = Normalize(query);
            var scores = new float[_vectors.Length];

            for (var i = 0; i < _vectors.Length; i++)
            {
                scores[i] = DotProduct(normalizedQuery, _vectors[i]);
            }

            var topIndices = scores
                .Select((score, index) => (score, index))
                .OrderByDescending(x => x.score)
                .Take(topK)
                .ToArray();

            return (
                topIndices.Select(x => x.index).ToArray(),
                topIndices.Select(x => x.score).ToArray());
        }
    }

    public float[][] GetVectors()
    {
        lock (_lock)
        {
            return _vectors.Select(v => v.ToArray()).ToArray();
        }
    }

    public void LoadVectors(float[][] vectors)
    {
        lock (_lock)
        {
            _vectors = vectors;
        }
    }

    private static float[] Normalize(float[] vec)
    {
        var norm = Math.Sqrt(vec.Sum(v => v * v));
        if (norm == 0)
            return vec.ToArray();
        return vec.Select(v => (float)(v / norm)).ToArray();
    }

    private static float DotProduct(float[] a, float[] b)
    {
        var sum = 0f;
        var len = Math.Min(a.Length, b.Length);
        for (var i = 0; i < len; i++)
            sum += a[i] * b[i];
        return sum;
    }
}
