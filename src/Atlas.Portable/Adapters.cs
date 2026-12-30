namespace Atlas.Portable;

/// <summary>Resolve a name once so reading records and checking evidence use the same snapshot.</summary>
public interface IHistoryAdapter
{
    string Resolve(string revision);
    IReadOnlyList<Lesson> ReadAt(string revision);
    string History(string id);
}

/// <summary>Interpret optional source locators and versions in the selected target.</summary>
public interface ISourceAdapter
{
    void ValidateSource(Lesson lesson);
    IEnumerable<Finding> CheckSources(IReadOnlyList<Lesson> records, string? revision);
}

/// <summary>Drop noisy parts of compound keywords in a particular domain.</summary>
public interface ISearchAdapter
{
    bool IgnorePart(string word, string lower, int index, int count);
}
