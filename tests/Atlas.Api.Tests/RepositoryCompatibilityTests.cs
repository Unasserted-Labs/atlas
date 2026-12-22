using System.Diagnostics;
using System.Text.Json;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed class RepositoryCompatibilityTests
{
    [Fact]
    public void Python_and_dotnet_follow_shared_corrections_in_both_directions()
    {
        var source = new DirectoryInfo(AppContext.BaseDirectory);
        while (source != null && !File.Exists(Path.Join(source.FullName, "Atlas.slnx"))) source = source.Parent;
        var checkout = Directory.CreateTempSubdirectory().FullName;
        var state = Directory.CreateTempSubdirectory().FullName;
        var folder = Path.Join(checkout, ".atlas");
        Directory.CreateDirectory(Path.Join(folder, "knowledge"));
        File.WriteAllText(Path.Join(folder, "atlas.json"), """{"format":1}""");
        const string id = "1234567890abcdef1234567890abcdef";
        File.Copy(Path.Join(source!.FullName, "tests/portable/sample.json"), Path.Join(folder, "knowledge", id + ".json"));

        JsonElement Run(string command, string query, string? input = null)
        {
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
            {
                WorkingDirectory = checkout, RedirectStandardOutput = true, RedirectStandardInput = true,
                ArgumentList = { "-I", Path.Join(source.FullName, ".atlas/tools/atlas.py"), command, query }
            };
            using var process = Process.Start(start)!;
            if (input != null) process.StandardInput.Write(input);
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
            return JsonSerializer.Deserialize<JsonElement>(output);
        }

        try
        {
            var repo = new KnowledgeRepository(state, "demo", checkout);
            repo.Initialize();
            var head = repo.Head("main");
            Assert.Equal(head, Run("context", "checks").GetProperty("head").GetString());
            var request = new CheckpointRequest(head, "share", Changes: [
                new("Imports", "link", "", Basis:"", Check:"", Limitations:"", AppliesWhen:"", LinkId: id + "-0")]);
            var saved = repo.Commit("main", "owner", new(null,null,null), request);
            Assert.Equal(saved, repo.Commit("main", "owner", new(null,null,null), request));
            Assert.Equal(saved.Head, Run("context", "checks").GetProperty("head").GetString());
            var corrected = Run("contribute", "--stdin", """
                {"specialist":"Testing","kind":"correction","text":"Use the focused suite.",
                 "supersedes":"1234567890abcdef1234567890abcdef-0"}
                """);
            var next = new KnowledgeRepository(state, "demo", checkout);
            var current = next.Head("main");
            Assert.Equal(corrected.GetProperty("head").GetString(), current);
            var found = JsonSerializer.SerializeToElement(next.Search(current,
                new(Query:"pagination", Specialist:"Imports"), true), LibraryText.Json);
            var cli = Run("search", "pagination");
            Assert.Equal(cli.GetProperty("records")[0].GetProperty("id").GetString(),
                found.GetProperty("records")[0].GetProperty("id").GetString());
            Assert.Equal("Use the focused suite.", found.GetProperty("records")[0].GetProperty("text").GetString());
        }
        finally
        {
            Directory.Delete(checkout, true);
            Directory.Delete(state, true);
        }
    }
}
