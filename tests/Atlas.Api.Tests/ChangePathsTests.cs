using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed class ChangePathsTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory().FullName;
    private readonly string root;
    private readonly string source;

    public ChangePathsTests()
    {
        root = Path.Join(temp, "app");
        Directory.CreateDirectory(Path.Join(root, ".git", "objects"));
        File.WriteAllText(Path.Join(root, ".git", "HEAD"), "ref: refs/heads/main\n");
        source = Directory.CreateDirectory(Path.Join(root, "src")).FullName;
    }

    [Fact]
    public void Normalizes_to_repo_relative_paths_and_deduplicates_from_cwd()
    {
        var file = Path.Join(source, "My File.cs");
        File.WriteAllText(file, "unused");
        var paths = ChangePaths.Relative(root, source, [file, "My File.cs", "deleted.cs", "./deleted.cs"]);
        Assert.Equal(new[] { "src/My File.cs", "src/deleted.cs" }, paths);
        Assert.Equal(32, ChangePaths.Relative(root, source, Enumerable.Range(0, 64).Select(i => i + ".cs").ToArray()).Length);
    }

    [Fact]
    public void Sensitive_ambiguous_external_and_nested_paths_are_not_indexed()
    {
        var child = Directory.CreateDirectory(Path.Join(root, "nested")).FullName;
        File.WriteAllText(Path.Join(child, ".git"), "gitdir: ../.git/modules/nested");
        Assert.Empty(ChangePaths.Relative(root, root, [null!, "", "src", ".git/HEAD", "src/../file.cs",
            "../external.cs", Path.Join(temp, "unauthorized.cs"), "nested/child.cs", "src/.env.development",
            "src/local.env", "src/token.txt", "src/api-key.txt", "src/secret.pem", "src/config.pfx", "src/secrets.json",
            "//host/drop.txt", "src/my.cs:subresource", "src/evil\nname.cs", "src/" + new string('a', 600),
            "src/atlas_project_1234567890123456789012345678901234567890123"]));
        Assert.Empty(ChangePaths.Relative(root, child, [Path.Join(root, "app.cs")]));
        Assert.Empty(ChangePaths.Relative(root, source, null));
    }

    [Fact]
    public void Links_to_files_and_directories_are_excluded()
    {
        if (OperatingSystem.IsWindows()) return;
        File.CreateSymbolicLink(Path.Join(source, "missing.cs"), Path.Join(temp, "missing"));
        Directory.CreateSymbolicLink(Path.Join(source, "linked"), temp);
        Assert.Empty(ChangePaths.Relative(root, source, ["missing.cs", "linked/external.cs"]));
    }

    public void Dispose() => Directory.Delete(temp, true);
}
