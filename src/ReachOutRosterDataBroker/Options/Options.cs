namespace ReachOutRosterDataBroker.Options;

public sealed class BrokerOptions
{
    public const string SectionName = "Broker";

    public int JobIntervalMinutes { get; set; } = 15;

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
