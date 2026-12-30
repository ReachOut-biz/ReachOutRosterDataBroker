using Microsoft.Extensions.Options;
using ReachOutRosterDataBroker.Options;
using ReachOutRosterDataBroker.Services;

namespace ReachOutRosterDataBroker;

public sealed class RosterBrokerWorker : BackgroundService
{
    private readonly RosterImportJob _job;
    private readonly BrokerOptions _options;
    private readonly ILogger<RosterBrokerWorker> _logger;

    public RosterBrokerWorker(RosterImportJob job, IOptions<BrokerOptions> options, ILogger<RosterBrokerWorker> logger)
    {
        _job = job;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(_options.PollFrequencyMinutes);
        _logger.LogInformation("Service started. Polling every {Interval}.", interval);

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

        _logger.LogInformation("Service stopped.");
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation("Starting roster import cycle.");
            await _job.RunAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Never let one failed cycle (e.g. FTP unreachable) take down the service
            _logger.LogError(ex, "Roster import cycle failed.");
        }
    }
}
