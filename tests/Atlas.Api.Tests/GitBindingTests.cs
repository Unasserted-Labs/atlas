using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed class GitBindingTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory().FullName;
    private readonly string root;
    private const string Hash = "0123456789012345678901234567890123456789";

    public GitBindingTests()
    {
        root = Path.Join(temp, "first repo");
        Directory.CreateDirectory(Path.Join(root, ".git", "objects"));
        Directory.CreateDirectory(Path.Join(root, ".git", "refs", "heads"));
        File.WriteAllText(Path.Join(root, ".git", "HEAD"), "ref: refs/heads/main\n");
    }

    public void Dispose() => Directory.Delete(temp, recursive: true);

    [Fact]
    public void Only_the_selected_checkout_and_existing_descendants_are_bound()
    {
        var bound = GitBinding.ValidateRoot(root + Path.DirectorySeparatorChar);
        var child = Directory.CreateDirectory(Path.Join(root, "src", "source")).FullName;
        Assert.True(GitBinding.Contains(bound, root));
        Assert.True(GitBinding.Contains(bound, child));
        Assert.False(GitBinding.Contains(bound, Directory.CreateDirectory(root + "2").FullName));
        Assert.False(GitBinding.Contains(bound, Path.Join(root, ".git", "refs")));
        Assert.False(GitBinding.Contains(bound, Path.Join(root, "nonexistent")));
        Assert.False(GitBinding.Contains(bound, Path.Join(child, "..")));
        Assert.Equal(child, GitBinding.ValidateRoot(child));
        File.WriteAllText(Path.Join(root, "src", ".git"), "gitdir: ../.git/modules/src");
        Assert.False(GitBinding.Contains(bound, child));
        File.Delete(Path.Join(root, "src", ".git"));
        Directory.CreateDirectory(Path.Join(root, "src", ".git"));
        Assert.False(GitBinding.Contains(bound, child));
        Directory.Delete(Path.Join(root, ".git"), recursive: true);
        Assert.True(GitBinding.Contains(bound, root));
        Assert.False(GitBinding.Contains(bound, child));
        Directory.Delete(Path.Join(root, "src", ".git"));
        Assert.True(GitBinding.Contains(bound, child));
        Directory.Delete(root, recursive: true);
        Assert.False(GitBinding.Contains(bound, root));
    }

    [Fact]
    public void Missing_folders_and_invalid_git_markers_have_distinct_errors()
    {
        var missing = Assert.Throws<AtlasProblem>(() => GitBinding.ValidateRoot(Path.Join(root, "missing")));
        Assert.Contains("does not exist", missing.Message);
        var folder = Directory.CreateDirectory(Path.Join(temp, "broken")).FullName;
        File.WriteAllText(Path.Join(folder, ".git"), "gitdir: ../some-other-checkout");
        var invalid = Assert.Throws<AtlasProblem>(() => GitBinding.ValidateRoot(folder));
        Assert.Contains(".git metadata", invalid.Message);
        Assert.False(GitBinding.Contains(folder, folder));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("//server/project")]
    [InlineData(@"\\server\project")]
    public void Ambiguous_or_remote_paths_are_rejected(string other)
    {
        Assert.Throws<AtlasProblem>(() => GitBinding.ValidateRoot(other));
        Assert.False(GitBinding.Contains(root, other));
    }

    [Fact]
    public void Linked_directories_do_not_expand_the_binding()
    {
        if (OperatingSystem.IsWindows()) return; // Creating symlinks can require developer mode.
        var link = Path.Join(root, "linked");
        Directory.CreateSymbolicLink(link, temp);
        Assert.False(GitBinding.Contains(root, link));
        Assert.False(GitBinding.Contains(root, Path.Join(link, "first repo")));
        var invalid = Assert.Throws<AtlasProblem>(() => GitBinding.ValidateRoot(Path.Join(link, "first repo")));
        Assert.Contains("symbolic links", invalid.Message);
    }

    [Fact]
    public void Worktrees_require_a_matching_backlink()
    {
        var sibling = Directory.CreateDirectory(Path.Join(temp, "linked tree")).FullName;
        var metadata = Directory.CreateDirectory(Path.Join(root, ".git", "worktrees", "linked")).FullName;
        File.WriteAllText(Path.Join(sibling, ".git"), "gitdir: " + Path.GetRelativePath(sibling, metadata));
        File.WriteAllText(Path.Join(metadata, "gitdir"), Path.GetRelativePath(metadata, Path.Join(sibling, ".git")));
        File.WriteAllText(Path.Join(metadata, "commondir"), "../..");
        File.WriteAllText(Path.Join(metadata, "HEAD"), Hash + "\n");
        Assert.False(GitBinding.Contains(root, sibling));
        var bound = GitBinding.ValidateRoot(sibling);
        Assert.True(GitBinding.Contains(bound, sibling));
        Assert.Equal(Hash, GitBinding.Checkout(bound).Head);
        File.WriteAllText(Path.Join(metadata, "gitdir"), Path.Join(root, ".git"));
        Assert.False(GitBinding.Contains(bound, sibling));
    }
}
