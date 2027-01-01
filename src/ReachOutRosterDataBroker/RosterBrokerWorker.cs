using Microsoft.Extensions.Options;
using NLog;
using ReachOutRosterDataBroker.Options;
using ReachOutRosterDataBroker.Services;

namespace ReachOutRosterDataBroker;

public sealed class RosterBrokerWorker : BackgroundService
{
    private static readonly Logger Logger = LogManager.GetLogger(AppLog.StandardLogger);

    private readonly RosterImportJob _job;
    private readonly BrokerOptions _options;

    public RosterBrokerWorker(RosterImportJob job, IOptions<BrokerOptions> options)
    {
        _job = job;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(_options.JobIntervalMinutes);
        Logger.Info("Service Started. Job runs every {0} minute(s).", _options.JobIntervalMinutes);

        try
        {
            if (_options.RunOnStartup)
            {
                await RunOnceAsync(stoppingToken);
            }

            // Runs never overlap: the next wait only begins after the previous run has finished
            using var timer = new PeriodicTimer(interval);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunOnceAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }

        Logger.Info("Service Stopped.");
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            Logger.Info("Starting Roster Import.");
            await _job.RunAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Never let one failed cycle (e.g. FTP unreachable) take down the service
            Logger.Error(ex, "Fatal error in RunOnceAsync. {0}", ex.Message);
        }
    }
}
