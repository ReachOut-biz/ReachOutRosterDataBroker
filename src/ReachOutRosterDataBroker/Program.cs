using NLog;
using ReachOutRosterDataBroker;
using ReachOutRosterDataBroker.Options;
using ReachOutRosterDataBroker.Services;

var logger = LogManager.GetLogger(AppLog.StandardLogger);

try
{
    Run(args);
}
catch (Exception ex)
{
    logger.Error(ex, "Fatal error in Main. {0}", ex.Message);
    throw;
}
finally
{
    LogManager.Shutdown();
}

static void Run(string[] args)
{
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        Args = args,
        ContentRootPath = AppContext.BaseDirectory
    });

    // All logging goes through NLog's standardlogger (see AppLog), so the Microsoft logging providers are not used
    builder.Logging.ClearProviders();

    builder.Services.AddWindowsService(o => o.ServiceName = "ReachOutRosterDataBroker");

    builder.Services.AddOptions<BrokerOptions>()
        .Bind(builder.Configuration.GetSection(BrokerOptions.SectionName))
        .Validate(o => o.JobIntervalMinutes >= 1, "Broker:JobIntervalMinutes must be at least 1.")
        .ValidateOnStart();

    builder.Services.AddOptions<FtpOptions>()
        .Bind(builder.Configuration.GetSection(FtpOptions.SectionName))
        .Validate(o => !string.IsNullOrWhiteSpace(o.Host), "Ftp:Host is required.")
        .Validate(o => Enum.TryParse<FluentFTP.FtpEncryptionMode>(o.EncryptionMode, true, out _), "Ftp:EncryptionMode is invalid.")
        .Validate(o => !string.IsNullOrWhiteSpace(o.FilePattern), "Ftp:FilePattern is required.")
        .ValidateOnStart();

    if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("RosterDb")))
    {
        throw new InvalidOperationException("ConnectionStrings:RosterDb is required.");
    }

    builder.Services.AddSingleton<IRosterFileSource, FtpRosterFileSource>();
    builder.Services.AddSingleton<IRosterExcelReader, RosterExcelReader>();
    builder.Services.AddSingleton<IRosterRepository, RosterRepository>();
    builder.Services.AddSingleton<IRosterFileImportRepository, RosterFileImportRepository>();
    builder.Services.AddSingleton<RosterImportJob>();
    builder.Services.AddHostedService<RosterBrokerWorker>();

    builder.Build().Run();
}
