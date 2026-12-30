using System.Text;
using Atlas.Portable;

namespace Atlas.Adapters.Git;

public sealed partial class GitAdapter : ISourceAdapter, ISearchAdapter
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly string root;
    private readonly GitHistory history;

    public GitAdapter(string root)
    {
        this.root = root;
        history = new GitHistory(root);
    }

    public bool IgnorePart(string word, string lower, int index, int count) =>
        RepositoryTerms.IgnorePart(word, lower, index, count);
}
