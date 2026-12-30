namespace Atlas.Adapters.Git;

internal static class RepositoryTerms
{
    // Common source directories and file extensions alone are weak evidence of a match.
    public static bool IgnorePart(string word, string lower, int index, int count)
    {
        var slash = word.LastIndexOf('/');
        if (slash >= 0 && index == 0 && lower is "src" or "tests" or "lib") return true;
        return index == count - 1 && word.LastIndexOf('.') > slash &&
            lower is "cs" or "js" or "ts" or "tsx" or "jsx" or "cpp" or "h" or "py" or "rs" or "go" or "json" or "md";
    }
}
