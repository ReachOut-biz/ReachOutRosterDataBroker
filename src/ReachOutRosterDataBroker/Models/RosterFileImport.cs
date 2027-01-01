namespace ReachOutRosterDataBroker.Models;

// dbo.bl_RosterFileImports
public sealed class RosterFileImport
{
    public int FileImportId { get; set; }

    public string FileName { get; set; } = string.Empty;

    public long FileSize { get; set; }

    public DateTime? FileModifiedDate { get; set; }

    public DateTime ProcessedDate { get; set; }

    public string Status { get; set; } = string.Empty;

    public int ErrorCount { get; set; }

    public string? ErrorDetails { get; set; }
}

public static class RosterFileStatus
{
    // Every row was added
    public const string Processed = "Processed";

    // Imported, but some rows were not added (see ErrorDetails)
    public const string ProcessedWithErrors = "ProcessedWithErrors";

    // The file was rejected (wrong layout, unreadable, no rows) and moved to the failed folder
    public const string Failed = "Failed";

    // Not imported because it is older than the last imported file (see ErrorDetails), moved to the processed folder
    public const string Skipped = "Skipped";
}
