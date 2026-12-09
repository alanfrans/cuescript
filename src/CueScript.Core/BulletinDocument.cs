namespace CueScript;

/// <summary>
/// The parsed order of service from a bulletin page, file, or pasted text.
/// </summary>
public sealed class BulletinDocument
{
    public BulletinDocument(string title, IReadOnlyList<string> lines, string source, string? dateLabel = null)
    {
        Title = title;
        Lines = lines;
        Source = source;
        DateLabel = dateLabel;
    }

    public string Title { get; }

    public string? DateLabel { get; }

    /// <summary>URL, file path, or a short label such as "pasted text".</summary>
    public string Source { get; }

    public IReadOnlyList<string> Lines { get; }
}
