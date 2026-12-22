namespace Atlas.Api.Continuity;

internal static class RepositorySetup
{
    // Attach to initialized checkouts without replacing their tools or editing instructions.
    internal static void Ensure(string root)
    {
        var folder = Path.Join(root, ".atlas");
        if (Directory.Exists(folder)) return;
        var agents = Path.Join(root, "AGENTS.md");
        if (new DirectoryInfo(folder).LinkTarget != null || new FileInfo(agents).LinkTarget != null)
            throw AtlasProblem.Invalid("Remove linked setup paths before initializing repository knowledge.");
        var guidance = Resource("Guidance").ReplaceLineEndings("\n");
        var old = File.Exists(agents) ? File.ReadAllText(agents).ReplaceLineEndings("\n") : "";
        if (old.Contains("<!-- atlas:") && !old.Contains(guidance.Trim()))
            throw AtlasProblem.Conflict("Review existing ATLAS guidance before initializing.");
        var temp = Path.Join(root, $".atlas-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            Directory.CreateDirectory(Path.Join(temp, "tools"));
            File.WriteAllText(Path.Join(temp, "tools", "atlas.py"), Resource("Tool"));
            File.WriteAllText(Path.Join(temp, "atlas.json"), "{\"format\":1}\n");
            File.WriteAllText(Path.Join(temp, "INSTRUCTIONS.md"), Resource("Instructions"));
            Directory.Move(temp, folder);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
        if (!old.Contains(guidance.Trim()))
            File.AppendAllText(agents, (old.Length == 0 ? "" : "\n\n") + guidance);
    }

    private static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(RepositorySetup).Assembly.GetManifestResourceStream("Portable." + name)!);
        return reader.ReadToEnd();
    }
}
