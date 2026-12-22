using Atlas.Api.Continuity;
using Microsoft.Extensions.Configuration;

namespace Atlas.Api.Tests;

public sealed class RepositoryModeTests
{
    [Fact]
    public async Task Checkout_binding_supports_agent_context_and_preserves_shared_files_on_delete()
    {
        var temp = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var root = Directory.CreateDirectory(Path.Join(temp, "checkout")).FullName;
            File.WriteAllText(Path.Join(root, "AGENTS.md"), "Existing guidance");
            var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
            config["Atlas:DataPath"] = Path.Join(temp, "local");
            using var settings = new AtlasData(config);
            var registry = new ProjectRegistry(settings);
            var project = registry.Create("Demo", root, "local", new(Writable:true), repositoryMode:true).Project;
            var saved = await KnowledgeEndpoints.Write(registry, project,
                new("empty", "first", Changes:[new("Build", "procedure", "Run focused tests")]), false, default);
            var reopened = new ProjectRegistry(settings);
            var page = await KnowledgeEndpoints.Read(reopened, project, "context", new(Task:"focused"), false, default);
            Assert.Contains(saved.Head, LibraryText.Encode(page));
            Assert.Contains("Run focused tests", LibraryText.Encode(page));
            reopened.Delete(project.Id);
            Assert.Contains("Existing guidance", File.ReadAllText(Path.Join(root, "AGENTS.md")));
            Assert.True(File.Exists(Path.Join(root, ".atlas/tools/atlas.py")));
            Assert.Single(Directory.GetFiles(Path.Join(root, ".atlas/knowledge")));
        }
        finally { Directory.Delete(temp, true); }
    }
}
