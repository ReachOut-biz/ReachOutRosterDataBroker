namespace ReachOutRosterDataBroker.Options;

public sealed class BrokerOptions
{
    public const string SectionName = "Broker";

    public int PollFrequencyMinutes { get; set; } = 15;

    public bool RunOnStartup { get; set; } = true;
}

public sealed class FtpOptions
{
    public const string SectionName = "Ftp";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 21;

    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    // None, Implicit, Explicit or Auto (FluentFTP FtpEncryptionMode)
    public string EncryptionMode { get; set; } = "Auto";

    public bool AcceptAnyCertificate { get; set; }

    public int ConnectTimeoutSeconds { get; set; } = 30;

    public string RemoteFolder { get; set; } = "/";

    public string FilePattern { get; set; } = "*.xlsx";

    // Relative paths are resolved against RemoteFolder
    public string ProcessedFolder { get; set; } = "processed";

    public string FailedFolder { get; set; } = "failed";
}

public sealed class RosterOptions
{
    public const string SectionName = "Roster";

    public string TableName { get; set; } = "dbo.bl_Roster";

    // Empty means the first sheet of the workbook
    public string SheetName { get; set; } = string.Empty;

    // 1-based row number holding the column headers
    public int HeaderRow { get; set; } = 1;

    // Database column used to match existing roster rows (update vs insert)
    public string KeyColumn { get; set; } = "Email";

    // Excel header -> database column
    public Dictionary<string, string> ColumnMappings { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Database column -> constant value written on every row
    public Dictionary<string, string> StaticValues { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Excel headers where a 0 cell means "no value" (Excel formulas often yield 0 for blanks)
    public List<string> ZeroAsEmptyColumns { get; set; } = new();

    // Excel header -> minimum length; numeric values are left padded with zeros (e.g. ZIP codes)
    public Dictionary<string, int> ZeroPadColumns { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
