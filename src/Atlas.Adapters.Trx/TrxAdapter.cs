using System.Globalization;
using System.Xml;
using Atlas.Portable;

namespace Atlas.Adapters.Trx;

public sealed class TrxAdapter(string root)
{
    private readonly string project = Path.GetFullPath(root);

    public Signal Observe(string id, string file)
    {
        Store.ValidateId(id);
        new Store(project).CheckManifest();
        if (!Store.IsFile(file)) throw new InvalidDataException("Expected a TRX result file.");
        try
        {
            // Stream past names, output and stack traces. Combine run counts with explicit skipped results.
            using var stream = File.OpenRead(file);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null
            });
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "TestRun")
                throw new InvalidDataException("Expected a TRX TestRun.");
            var ns = reader.NamespaceURI;
            Signal? result = null;
            bool inSummary = false, inResults = false;
            int skipped = 0;
            while (reader.Read())
            {
                if (reader.Depth == 1)
                {
                    var section = reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == ns;
                    inSummary = section && reader.LocalName == "ResultSummary";
                    inResults = section && reader.LocalName == "Results";
                }
                // VSTest can emit notExecuted="0" even when xUnit has skipped cases.
                // Count direct result rows only. Nested children may repeat their parent.
                if (inResults && reader.Depth == 2 && reader.NodeType == XmlNodeType.Element &&
                    reader.LocalName == "UnitTestResult" && reader.NamespaceURI == ns &&
                    reader.GetAttribute("outcome") == "NotExecuted") skipped++;
                if (!inSummary || reader.Depth != 2 || reader.NodeType != XmlNodeType.Element ||
                    reader.LocalName != "Counters" || reader.NamespaceURI != ns) continue;
                if (result != null) throw new InvalidDataException("Ambiguous TRX counters.");
                int Count(string name) => int.TryParse(reader.GetAttribute(name), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var value) ? value : throw new InvalidDataException("Invalid TRX counters.");
                result = new(id, "test", Count("passed"), Count("failed"), Count("notExecuted"));
            }
            if (result == null) throw new InvalidDataException("Missing TRX counters.");
            // A partial export may contain fewer rows than the summary. Never double-count.
            return new Events(project).Observe(result with { Skipped = Math.Max(skipped, result.Skipped.GetValueOrDefault()) });
        }
        catch (XmlException) { throw new InvalidDataException("Invalid TRX document."); }
    }
}
