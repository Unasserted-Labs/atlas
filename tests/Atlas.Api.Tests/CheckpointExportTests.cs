using System.Security.Cryptography;
using System.Text.Json;
using Atlas.Api.Continuity;
using Atlas.Portable;

namespace Atlas.Api.Tests;

public sealed class CheckpointExportTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("atlas-export-").FullName;
    private string Source => Path.Join(directory, "old checkout");
    private string Target => Path.Join(directory, "private archive.git");
    public void Dispose() => AtlasFactory.RemoveFixture(directory);

    private GitHistory Fixture()
    {
        Directory.CreateDirectory(Path.Join(Source, "nested", ".atlas"));
        var git = new GitHistory(Source);
        git.GitRead("init", "--quiet", "--template=", "-b", "main");
        File.WriteAllText(Path.Join(Source, "code"), "ordinary project");
        git.GitRead("add", "code");
        git.GitRead("-c", "user.name=Test", "-c", "user.email=test@localhost", "commit", "-m", "Ordinary history");
        return git;
    }

    private int Export(string? to = null) => CheckpointExport.Run(
        ["export-checkpoints", "--from", Path.Join(Source, "nested"), "--to", to ?? Target]);

    [Fact]
    public void Exports_packed_and_loose_forks_with_original_ancestry_without_touching_the_checkout()
    {
        var git = Fixture();
        var head = git.Resolve("HEAD");
        git.GitRead("rm", "--cached", "code");
        Directory.CreateDirectory(Path.Join(Source, ".atlas"));
        var file = Path.Join(Source, ".atlas", "checkpoint.json");
        string Pin(string summary, params string[] parents)
        {
            File.WriteAllText(file, summary);
            git.GitRead("add", ".atlas");
            return git.GitRead(["-c", "user.name=Test", "-c", "user.email=test@localhost", "commit-tree",
                git.GitRead("write-tree").Trim(), "-m", summary, .. parents]).Trim();
        }
        var first = Pin("First");
        var main = Pin("Next", "-p", first);
        var fork = Pin("Fork", "-p", first);
        var merge = Pin("Merge", "-p", main, "-p", fork);
        git.GitRead("update-ref", "refs/atlas/a/main", merge);
        git.GitRead("update-ref", "refs/atlas/a/topic/fork", fork);
        git.GitRead("pack-refs", "--all");
        git.GitRead("update-ref", "refs/atlas/b/main", fork);
        File.WriteAllText(file, "unstaged edit");
        string[] Snapshot() => Directory.EnumerateFiles(Source, "*", SearchOption.AllDirectories).Order()
            .Select(f => f + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))).ToArray();
        var packs = Path.Join(Source, ".git", "objects", "pack");
        Directory.SetLastWriteTimeUtc(packs, new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var written = Directory.GetLastWriteTimeUtc(packs);
        var before = Snapshot();
        Assert.Equal(0, Export());
        Assert.Equal(before, Snapshot());
        Assert.Equal(written, Directory.GetLastWriteTimeUtc(packs));
        Assert.False(Path.Exists(Path.Join(Target, "objects", "info", "alternates")));

        // Remove the fixture checkout before checking that the archive stands alone.
        AtlasFactory.RemoveFixture(Source);
        var archived = new GitHistory(Target);
        archived.GitRead("fsck", "--full", "--strict");
        var map = JsonSerializer.Deserialize<CheckpointExport.Tip[]>(
            File.ReadAllText(Path.Join(Target, CheckpointExport.MapFile)), JsonSerializerOptions.Web)!;
        Assert.Equal(["refs/atlas/a/main", "refs/atlas/a/topic/fork", "refs/atlas/b/main"], map.Select(t => t.Source));
        Assert.Equal([merge, fork, fork], map.Select(t => t.Commit));
        Assert.Equal(map.Select(t => $"refs/heads/{t.Branch} {t.Commit}"),
            archived.GitRead("for-each-ref", "--format=%(refname) %(objectname)").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Empty(archived.GitRead("remote"));
        Assert.Equal(merge, archived.Resolve("HEAD"));
        Assert.Equal(first, archived.Resolve("HEAD^1^"));
        Assert.Equal(fork, archived.Resolve("HEAD^2"));
        Assert.Equal("Next", archived.GitRead("show", main + ":.atlas/checkpoint.json"));
        Assert.Throws<InvalidDataException>(() => archived.Resolve(head));
    }

    [Theory]
    [InlineData("none")]
    [InlineData("shallow")]
    [InlineData("broken")]
    [InlineData("blob")]
    public void Incomplete_or_invalid_sources_leave_no_partial_archive(string fault)
    {
        var git = Fixture();
        if (fault != "none") git.GitRead("update-ref", "refs/atlas/a/main", "HEAD");
        if (fault == "shallow") File.WriteAllText(Path.Join(Source, ".git", "shallow"), git.Resolve("HEAD") + "\n");
        if (fault == "broken") File.WriteAllText(Path.Join(Source, ".git", "refs", "atlas", "broken"), "invalid\n");
        if (fault == "blob") git.GitRead("update-ref", "refs/atlas/b/main", "HEAD:code");
        Assert.Equal(1, Export());
        Assert.False(Path.Exists(Target));
        Assert.Empty(Directory.EnumerateDirectories(directory, ".atlas-export-*"));
    }

    [Fact]
    public void Rejects_a_dangling_link_instead_of_silently_omitting_a_ref()
    {
        if (OperatingSystem.IsWindows()) return; // Creating symlinks can require elevated permissions.
        var git = Fixture();
        git.GitRead("update-ref", "refs/atlas/a/main", "HEAD");
        File.CreateSymbolicLink(Path.Join(Source, ".git", "refs", "atlas", "a", "fork"), "missing");
        Assert.Equal(1, Export());
        Assert.False(Path.Exists(Target));
    }

    [Fact]
    public void Refuses_existing_paths_and_destinations_inside_any_checkout()
    {
        Fixture().GitRead("update-ref", "refs/atlas/a/main", "HEAD");
        var other = Directory.CreateDirectory(Path.Join(directory, "other")).FullName;
        new GitHistory(other).GitRead("init", "--quiet", "--template=", "-b", "other");
        Directory.CreateDirectory(Target);
        Assert.Equal(1, Export());
        Assert.Empty(Directory.EnumerateFileSystemEntries(Target));
        foreach (var path in new[] { Source, other })
        {
            var destination = Path.Join(path, "private");
            Assert.Equal(1, Export(destination));
            Assert.False(Path.Exists(destination));
        }
    }
}
