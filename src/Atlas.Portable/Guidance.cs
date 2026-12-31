using System.Security.Cryptography;
using System.Text;

namespace Atlas.Portable;

internal static class Guidance
{
    private const string Marker = "<!-- atlas:1 -->";
    private const string LegacyMarker = "<!-- atlas-repo:1 -->";
    private static readonly UTF8Encoding Utf8 = new(false, true);

    // The zero-install starter is also the template for both optional tools.
    internal static string Template(string name)
    {
        using var stream = typeof(Guidance).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("Missing ATLAS starter template.");
        using var reader = new StreamReader(stream, Utf8);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    internal static Initialization Initialize(string root, bool includeGuide = true)
    {
        var install = includeGuide ? Prepare(Path.Join(root, "AGENTS.md")) : null;
        var state = new Store(root).Init(includeGuide ? ["AGENTS.md"] : []);
        install?.Invoke();
        return state;
    }

    // Match only unmodified templates shipped by earlier previews, including
    // Windows checkouts. Keep their retired instructions out of the new starter.
    private static string Fingerprint(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Utf8.GetBytes(text.Replace("\r\n", "\n"))));

    internal static string? PreviousGuide(string path)
    {
        if (!Store.IsFile(path) || new FileInfo(path).Length is < 1900 or > 8192) return null;
        string text;
        try { text = Utf8.GetString(File.ReadAllBytes(path)); }
        catch (DecoderFallbackException) { return null; }
        if (Fingerprint(text) is not (
            "6ca92e6b47a1eeab31151a1eb7ff41da780dcc4b08c7044ed38797469c442ba4" or
            "5fc1b1dbcce819ca494cccdbe85359cfd3233d67339bcefa14644619549fa6a4" or
            "5c91aafabc4a5adefa03e926d6ae4b33cda0ab5691b1a39d066e584542db79ba" or
            "ee8864f368efa3d616978fba79bb52109a8efccaca5a96a264e7804adefd362f" or
            "2027f5503c4a64bea9c34bc001be33495329855e131e4567969f41a7bdb89083" or
            "4e1df72b7efa26dbaf484a84e8e2afaf18462157e5b7e1da952cf52d3e2ccc8c"))
            return null;
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
            throw new InvalidDataException("Cannot upgrade a read-only .atlas/README.md.");
        return text;
    }

    private static Action? Prepare(string path)
    {
        var existing = Store.IsFile(path);
        var bytes = existing ? ReadGuide(path) : [];
        Action PlanReplacement(string updated)
        {
            CheckWritable(path, bytes);
            return () => Replace(path, bytes, updated);
        }
        string original;
        try { original = Utf8.GetString(bytes); }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException("Guide must be UTF-8. Existing file preserved.");
        }
        if (original.Contains('\0')) throw new InvalidDataException("Refusing a binary or UTF-16 guide.");
        var newline = original.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var text = Template("AtlasDiscovery").TrimEnd('\n');
        var start = original.IndexOf(Marker, StringComparison.Ordinal);
        if (start < 0) start = original.IndexOf(LegacyMarker, StringComparison.Ordinal);
        if (start >= 0)
        {
            foreach (var ending in new[] { "\n", "\r\n" })
            {
                var current = text.ReplaceLineEndings(ending);
                if (original.AsSpan(start).StartsWith(current, StringComparison.Ordinal)) return null;
                // Exact lengths and fingerprints of previous discovery blocks.
                foreach (var (size, lines, hash) in new[]
                {
                    (610, 11, "500607e342fd5df2236860d2c266c7bbe342627fb45f8516583a4fb1003c1647"),
                    (384, 8, "34b69b62e077eadc912c7efd1cfd99fccd36ad544b32190841746a00d308bd74"),
                    (873, 13, "46b3d73e8e1628be2f1ccfeed5ca5e4d1486a96a290d2acefbcfea255be0485a"),
                    (889, 13, "2776a96f36f4e712982c32690b6282d364a07be6b07dec15be2a7dd6dd97cdb3"),
                    (900, 13, "e31cc56f569582552559fe9735e7cb96b11f0c1fd72434bff005d4e9626ec220"),
                    (566, 10, "57ccd8d4100daba5171a58d85213208873771952625a508d048ed2bef91a5575")
                })
                {
                    int end = start + size + (ending.Length - 1) * lines;
                    if (end > original.Length || end < original.Length && original[end] is not ('\r' or '\n')) continue;
                    if (Fingerprint(original[start..end]) == hash)
                        return PlanReplacement(original[..start] + current + original[end..]);
                }
            }
            throw new InvalidDataException("Existing ATLAS block uses different instructions. Review it manually.");
        }
        var block = text.ReplaceLineEndings(newline) + newline;
        if (existing)
            return PlanReplacement(original + (original.Length > 0 ? newline + newline : "") + block);
        return () =>
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(stream, Utf8);
            writer.Write(block);
        };
    }

    private static byte[] ReadGuide(string path, bool writable = false)
    {
        // Opening a POSIX FIFO for reading alone can wait forever for a writer.
        var access = writable || new FileInfo(path).Length == 0 ? FileAccess.ReadWrite : FileAccess.Read;
        using var stream = new FileStream(path, FileMode.Open, access, FileShare.Read);
        if (!stream.CanSeek) throw new InvalidDataException("Expected a regular guide file.");
        var length = stream.Length;
        if (length > 1024 * 1024)
            throw new InvalidDataException("Guide exceeds 1 MiB. Review manually or use --no-guide.");
        var bytes = new byte[length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static void CheckWritable(string path, byte[] expected)
    {
        if (!Store.IsFile(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
            throw new InvalidDataException("Cannot update a missing or read-only guide.");
        if (!ReadGuide(path, writable: true).SequenceEqual(expected))
            throw new InvalidDataException("Guide changed. Retry after reviewing your changes.");
    }

    private static void Replace(string path, byte[] bytes, string updated)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, updated, Utf8);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, File.GetUnixFileMode(path));
            CheckWritable(path, bytes);
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
