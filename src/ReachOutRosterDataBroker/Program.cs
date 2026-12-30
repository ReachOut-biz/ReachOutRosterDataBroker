using NLog.Extensions.Logging;
using ReachOutRosterDataBroker;
using ReachOutRosterDataBroker.Options;
using ReachOutRosterDataBroker.Services;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

builder.Logging.ClearProviders();
builder.Logging.AddNLog();

builder.Services.AddWindowsService(o => o.ServiceName = "ReachOutRosterDataBroker");

builder.Services.AddOptions<BrokerOptions>()
    .Bind(builder.Configuration.GetSection(BrokerOptions.SectionName))
    .Validate(o => o.PollFrequencyMinutes >= 1, "Broker:PollFrequencyMinutes must be at least 1.")
    .ValidateOnStart();

builder.Services.AddOptions<FtpOptions>()
    .Bind(builder.Configuration.GetSection(FtpOptions.SectionName))
    .Validate(o => !string.IsNullOrWhiteSpace(o.Host), "Ftp:Host is required.")
    .Validate(o => Enum.TryParse<FluentFTP.FtpEncryptionMode>(o.EncryptionMode, true, out _), "Ftp:EncryptionMode is invalid.")
    .Validate(o => !string.IsNullOrWhiteSpace(o.FilePattern), "Ftp:FilePattern is required.")
    .ValidateOnStart();

builder.Services.AddOptions<RosterOptions>()
    .Bind(builder.Configuration.GetSection(RosterOptions.SectionName))
    .Validate(o => o.HeaderRow >= 1, "Roster:HeaderRow must be at least 1.")
    .Validate(o => o.ColumnMappings.Count > 0, "Roster:ColumnMappings must not be empty.")
    .Validate(o => !string.IsNullOrWhiteSpace(o.KeyColumn), "Roster:KeyColumn is required.")
    .ValidateOnStart();

if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("RosterDb")))
{
    throw new InvalidOperationException("ConnectionStrings:RosterDb is required.");
}

builder.Services.AddSingleton<IRosterFileSource, FtpRosterFileSource>();
builder.Services.AddSingleton<IRosterExcelReader, RosterExcelReader>();
builder.Services.AddSingleton<IRosterRepository, RosterRepository>();
builder.Services.AddSingleton<RosterImportJob>();
builder.Services.AddHostedService<RosterBrokerWorker>();

builder.Build().Run();
