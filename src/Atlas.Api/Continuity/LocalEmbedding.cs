using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Numerics;

namespace Atlas.Api.Continuity;

/// <summary>Read-only shared WordPiece weights. All user text and derived vectors stay in the project index.</summary>
internal sealed class LocalEmbedding
{
    private const int Width = 256;
    private readonly Dictionary<string, int> vocabulary;
    private readonly float[] weights;
    private static readonly Lazy<LocalEmbedding?> Instance = new(Load);
    public static LocalEmbedding? Model => Instance.Value;
    public static string Status => Model is null ? "Local terms, paths and aliases · embeddings unavailable"
        : "Local embeddings · potion-base-8M · no cloud calls";

    private LocalEmbedding(byte[] vocab, byte[] model)
    {
        vocabulary = Encoding.UTF8.GetString(vocab).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select((word, i) => (word, i)).ToDictionary(x => x.word, x => x.i, StringComparer.Ordinal);
        // Both resources are pinned byte-for-byte. The SafeTensors file is one little-endian F32 matrix.
        weights = MemoryMarshal.Cast<byte, float>(model.AsSpan(88)).ToArray();
    }

    private static LocalEmbedding? Load()
    {
        static byte[]? Read(string name, string hash)
        {
            using var input = typeof(LocalEmbedding).Assembly.GetManifestResourceStream("AtlasEmbedding/" + name);
            if (input is null) return null;
            byte[] data = new byte[input.Length];
            input.ReadExactly(data);
            return Convert.ToHexStringLower(SHA256.HashData(data)) == hash ? data : null;
        }
        if (!BitConverter.IsLittleEndian) return null;
        var vocab = Read("vocab.txt", "1394523a67ddd404a825428018c0582a6998bcfa044ecbcbf1f4d71adb94c61c");
        var data = Read("model.safetensors", "f65d0f325faadc1e121c319e2faa41170d3fa07d8c89abd48ca5358d9a223de2");
        return vocab == null || data == null ? null : new(vocab, data);
    }

    public float[]? Encode(IEnumerable<string> terms)
    {
        var result = new float[Width];
        Span<int> ids = stackalloc int[32];
        foreach (var original in terms.Take(32))
        {
            if (original.Length is 0 or > 64) continue;
            var word = original.IsNormalized(NormalizationForm.FormD) ? original :
                new string(original.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
            int start = 0, count = 0;
            while (start < word.Length && count < ids.Length)
            {
                int end = word.Length;
                for (; end > start; end--)
                {
                    var piece = start == 0 ? word[..end] : "##" + word[start..end];
                    if (!vocabulary.TryGetValue(piece, out var id)) continue;
                    ids[count++] = id;
                    break;
                }
                if (end == start) break;
                start = end;
            }
            if (start != word.Length) continue;
            foreach (var id in ids[..count])
                for (int i = 0; i < Width; i++) result[i] += weights[id * Width + i];
        }
        var magnitude = MathF.Sqrt(Dot(result, result));
        if (magnitude < 1e-6f) return null;
        for (int i = 0; i < Width; i++) result[i] /= magnitude;
        return result;
    }

    public static float Dot(float[] left, float[] right)
    {
        float sum = 0;
        for (int i = 0; i < Width; i += Vector<float>.Count)
            sum += Vector.Dot(new Vector<float>(left, i), new Vector<float>(right, i));
        return sum;
    }
}
