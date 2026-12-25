namespace HymnProjector.Models;

public enum IssueSeverity { Warning, Error }

public sealed record ParseIssue(IssueSeverity Severity, string Message);

public sealed class ParseResult
{
    public List<Hymn> Hymns { get; } = new();
    public List<ParseIssue> Issues { get; } = new();
}
