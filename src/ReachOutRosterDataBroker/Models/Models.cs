namespace ReachOutRosterDataBroker.Models;

// Values are keyed by database column name. Strings are trimmed; empty cells are null.
public sealed record RosterRow(int RowNumber, IReadOnlyDictionary<string, object?> Values);

public sealed record RosterReadResult(IReadOnlyList<RosterRow> Rows, IReadOnlyList<string> Warnings);

public sealed record RosterImportSummary(int Inserted, int Updated, IReadOnlyList<string> Warnings)
{
    public int Total => Inserted + Updated;
}

public sealed record RemoteFile(string FullPath, string Name, long Size, DateTime Modified);

// The file itself is unusable (wrong layout, no valid rows). Retrying will not help, so it is moved aside.
public sealed class RosterFileException : Exception
{
    public RosterFileException(string message) : base(message)
    {
    }
}
