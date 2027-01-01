namespace ReachOutRosterDataBroker.Models;

// One data row of the "Master Roster" sheet as provided in the file. Text is trimmed; empty cells are null.
public sealed record RosterFileRow(
    string? FirstName,
    string? LastName,
    string? Role,
    string? Phone,
    string? AddressLine1,
    string? AddressLine2,
    string? City,
    string? StateProvince,
    string? PostalCode,
    string? Country,
    string WorkEmail);

public sealed record RosterReadResult(IReadOnlyList<RosterFileRow> Rows, IReadOnlyList<string> SkippedRows);

// Errors: one message per row that could not be added
public sealed record RosterImportSummary(int Inserted, int Updated, int UsersCreated, IReadOnlyList<string> Errors);

public sealed record RemoteFile(string FullPath, string Name, long Size, DateTime Modified);

// The file itself is unusable (wrong layout, no valid rows). Retrying will not help, so it is moved aside.
public sealed class RosterFileException : Exception
{
    public RosterFileException(string message) : base(message)
    {
    }
}
