using Atlas.Tests;

namespace Atlas.Portable.Tests;

public sealed class InitializationTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("atlas-init-").FullName;
    private string Atlas => Path.Join(root, ".atlas");
    private string Git(params string[] args) => GitFixture.Run(root, args);
    private static readonly Lesson Sample = new("capacity", "procedure", "Bookings", "Room size",
        "Check the seating plan.", "Facilities handbook", "policy");

    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public void A_new_repository_starts_with_only_store_metadata_and_never_commits_on_rerun()
    {
        File.WriteAllText(Path.Join(root, "notes.md"), "Private notes");
        var store = new Store(root);
        var state = store.Init();
        Assert.Equal("created", state.History);
        Assert.Contains("private settings", state.Warning);
        Assert.Equal(Git("rev-parse", "HEAD"), state.InitialCommit);
        Assert.Equal("1", Git("rev-list", "--count", "HEAD"));
        Assert.Equal([".atlas/.gitignore", ".atlas/README.md", ".atlas/atlas.json"],
            Git("ls-tree", "-r", "--name-only", "HEAD").Split('\n', StringSplitOptions.TrimEntries));
        Assert.Empty(Git("remote"));
        Assert.False(File.Exists(Path.Join(root, ".git", "hooks", "post-commit")));

        File.WriteAllText(Path.Join(Atlas, "records", "lesson.md.lock"), "");
        File.WriteAllText(Path.Join(Atlas, "atlas.json.tmp"), "");
        Directory.CreateDirectory(Path.Join(Atlas, ".pending"));
        File.WriteAllText(Path.Join(Atlas, ".pending", "private.json"), """{"id":"private","kind":"meeting"}""");
        store.Save(Sample);
        var again = store.Init();
        Assert.Equal("reused", again.History);
        Assert.Null(again.Warning);
        Assert.Null(again.InitialCommit);
        Assert.Equal(state.InitialCommit, Git("rev-parse", "HEAD"));
        Assert.Empty(Git("diff", "--cached", "--name-only"));
        Assert.Equal(".atlas/records/capacity.md", Git("ls-files", "--others", "--exclude-standard", "--", ".atlas"));
        Assert.Equal("Private notes", File.ReadAllText(Path.Join(root, "notes.md")));
    }

    [Fact]
    public void Adopting_a_standalone_store_preserves_records_and_custom_files_outside_the_baseline()
    {
        Directory.CreateDirectory(Path.Join(Atlas, "records"));
        var manifest = Path.Join(Atlas, "atlas.json");
        const string original = "\uFEFF{\"schema\":1}\r\n";
        File.WriteAllText(manifest, original);
        File.WriteAllText(Path.Join(Atlas, "records", "capacity.md"), Store.Render(Sample));
        var readme = Path.Join(Atlas, "README.md");
        var ignore = Path.Join(Atlas, ".gitignore");
        File.WriteAllText(readme, "Team conventions.");
        File.WriteAllText(ignore, "private/\n");

        var store = new Store(root);
        store.Init();
        store.Init();
        Assert.Equal(".atlas/atlas.json", Git("ls-tree", "-r", "--name-only", "HEAD"));
        Assert.Equal(".atlas/atlas.json", Git("ls-files"));
        Assert.Equal(Git("hash-object", "--no-filters", manifest), Git("rev-parse", "HEAD:.atlas/atlas.json"));
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(original), File.ReadAllBytes(manifest));
        Assert.Equal(Sample, Assert.Single(store.ReadAll()));
        Assert.Equal("Team conventions.", File.ReadAllText(readme));
        Assert.Equal("private/\n", File.ReadAllText(ignore));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reuse_leaves_the_parent_repository_head_index_and_working_files_untouched(bool nested)
    {
        Git("init", "--template=");
        Git("commit", "--allow-empty", "-m", "existing history");
        var head = Git("rev-parse", "HEAD");
        var file = Path.Join(root, "work.txt");
        File.WriteAllText(file, "staged");
        Git("add", "work.txt");
        File.WriteAllText(file, "unstaged");
        var index = Git("ls-files", "--stage");
        var folder = nested ? Directory.CreateDirectory(Path.Join(root, "team notes")).FullName : root;

        var result = new Store(folder).Init();
        Assert.Equal("reused", result.History);
        Assert.Null(result.InitialCommit);
        Assert.Equal(head, Git("rev-parse", "HEAD"));
        Assert.Equal(index, Git("ls-files", "--stage"));
        Assert.Equal("unstaged", File.ReadAllText(file));
        Assert.True(File.Exists(Path.Join(folder, ".atlas", "atlas.json")));
        if (nested) Assert.False(Path.Exists(Path.Join(folder, ".git")));
    }

    [Fact]
    public void An_existing_unborn_branch_stays_unborn()
    {
        Git("init", "--template=");
        var result = new Store(root).Init();
        Assert.Equal("reused", result.History);
        Assert.Null(result.InitialCommit);
        Assert.Empty(Git("rev-list", "--all"));
        Assert.Empty(Git("ls-files"));
    }

    [Fact]
    public void A_linked_worktree_keeps_its_git_pointer_and_detached_head()
    {
        Git("init", "--template=");
        Git("commit", "--allow-empty", "-m", "existing history");
        var linked = Path.Join(root, "linked");
        Git("worktree", "add", "--detach", linked, "HEAD");
        var marker = Path.Join(linked, ".git");
        var pointer = File.ReadAllText(marker);
        var head = Git("rev-parse", "HEAD");
        Assert.Equal("reused", new Store(linked).Init().History);
        Assert.Equal(pointer, File.ReadAllText(marker));
        Assert.Equal(head, GitFixture.Run(linked, "rev-parse", "HEAD"));
        Assert.Empty(GitFixture.Run(linked, "ls-files"));
    }

    [Theory]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("broken")]
    public void An_unreadable_branch_is_never_mistaken_for_an_empty_checkout(string value)
    {
        Git("init", "--template=", "--initial-branch=existing");
        File.WriteAllText(Path.Join(root, ".git", "refs", "heads", "existing"), value + "\n");
        Assert.Throws<InvalidDataException>(() => new Store(root).Init());
        Assert.False(Path.Exists(Atlas));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ignored_expertise_is_reported_without_rewriting_project_rules(bool reuse)
    {
        if (reuse) Git("init", "--template=");
        var rules = Path.Join(root, ".gitignore");
        File.WriteAllText(rules, ".atlas/\n");
        var result = new Store(root).Init();
        Assert.Contains("Git ignore rules", result.Warning);
        Assert.Equal(!reuse, result.Warning!.Contains("private settings"));
        Assert.Equal(".atlas/\n", File.ReadAllText(rules));
        Assert.Empty(Git("diff", "--cached", "--name-only"));
    }

    [Fact]
    public void A_bare_repository_is_not_converted_to_a_worktree()
    {
        Git("init", "--bare", "--template=");
        Assert.Throws<InvalidDataException>(() => new Store(root).Init());
        Assert.False(Path.Exists(Path.Join(root, ".git")));
        Assert.False(Path.Exists(Atlas));
        Assert.Equal("true", Git("rev-parse", "--is-bare-repository"));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void A_broken_repository_marker_prevents_initialization_even_inside_another_checkout(
        bool directory, bool insideCheckout)
    {
        if (insideCheckout) Git("init", "--template=");
        var folder = Directory.CreateDirectory(Path.Join(root, "broken")).FullName;
        var marker = Path.Join(folder, ".git");
        if (directory)
        {
            Directory.CreateDirectory(marker);
            File.WriteAllText(Path.Join(marker, "HEAD"), "broken");
        }
        else File.WriteAllText(marker, "gitdir: missing\n");
        var child = Directory.CreateDirectory(Path.Join(folder, "child")).FullName;
        Assert.Throws<InvalidDataException>(() => new Store(child).Init());
        Assert.False(Path.Exists(Path.Join(child, ".git")));
        Assert.False(Path.Exists(Path.Join(child, ".atlas")));
        if (directory) Assert.Equal("broken", File.ReadAllText(Path.Join(marker, "HEAD")));
        else Assert.Equal("gitdir: missing\n", File.ReadAllText(marker));
    }

    [Fact]
    public void Empty_placeholder_in_an_ancestor_is_left_alone_and_never_reinitialized()
    {
        var marker = Directory.CreateDirectory(Path.Join(root, ".git")).FullName;
        Assert.Throws<InvalidDataException>(() => new Store(root).Init());
        var child = Directory.CreateDirectory(Path.Join(root, "scratch", "project")).FullName;
        Assert.Equal("created", new Store(child).Init().History);
        Assert.True(Directory.Exists(Path.Join(child, ".git")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(marker));
    }

    [Theory]
    [InlineData(".atlas")]
    [InlineData(".atlas/records")]
    [InlineData(".atlas/specialists")]
    [InlineData(".atlas/dependencies")]
    public void A_separate_repository_inside_the_store_is_rejected_before_writing(string path)
    {
        Git("init", "--template=", path);
        Assert.Throws<InvalidDataException>(() => new Store(root).Init());
        Assert.False(Path.Exists(Path.Join(root, ".git")));
        Assert.False(Path.Exists(Path.Join(Atlas, "atlas.json")));
        var nested = Path.GetFullPath(path, root);
        Assert.Equal(Path.Join(nested, ".git"), Assert.Single(Directory.EnumerateFileSystemEntries(nested)));
    }

    [Fact]
    public void A_symbolic_link_to_another_git_directory_is_not_a_worktree_pointer()
    {
        if (OperatingSystem.IsWindows()) return;
        Git("init", "--template=");
        var child = Directory.CreateDirectory(Path.Join(root, "child")).FullName;
        Directory.CreateSymbolicLink(Path.Join(child, ".git"), Path.Join(root, ".git"));
        Assert.Throws<InvalidDataException>(() => new Store(child).Init());
        Assert.False(Path.Exists(Path.Join(child, ".atlas")));
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("atlas.json")]
    [InlineData(".gitignore")]
    public void Linked_metadata_is_rejected_before_creating_git_history(string name)
    {
        if (OperatingSystem.IsWindows()) return;
        Directory.CreateDirectory(Atlas);
        var target = Path.Join(root, "outside");
        File.CreateSymbolicLink(Path.Join(Atlas, name), target);
        Assert.Throws<InvalidDataException>(() => new Store(root).Init());
        Assert.False(Path.Exists(Path.Join(root, ".git")));
        Assert.False(File.Exists(target));
    }
}
