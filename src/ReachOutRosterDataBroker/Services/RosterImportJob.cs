using ReachOutRosterDataBroker.Models;

namespace ReachOutRosterDataBroker.Services;

public sealed class RosterImportJob
{
    private readonly IRosterFileSource _source;
    private readonly IRosterExcelReader _reader;
    private readonly IRosterRepository _repository;
    private readonly ILogger<RosterImportJob> _logger;

    public RosterImportJob(
        IRosterFileSource source,
        IRosterExcelReader reader,
        IRosterRepository repository,
        ILogger<RosterImportJob> logger)
    {
        _source = source;
        _reader = reader;
        _repository = repository;
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await using var session = await _source.OpenAsync(cancellationToken);
        var files = await session.ListFilesAsync(cancellationToken);

        if (files.Count == 0)
        {
            _logger.LogInformation("No roster files waiting on the FTP server.");
            return;
        }

        _logger.LogInformation("Found {Count} roster file(s) to process.", files.Count);

        foreach (var file in files)
        {
            await ProcessFileAsync(session, file, cancellationToken);
        }
    }

    private async Task ProcessFileAsync(IRosterFileSession session, RemoteFile file, CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogInformation("Processing '{File}' ({Size} bytes).", file.Name, file.Size);

            var bytes = await session.DownloadAsync(file, cancellationToken);
            RosterReadResult read;
            try
            {
                using var stream = new MemoryStream(bytes);
                read = _reader.Read(stream);
            }
            catch (Exception ex) when (ex is not RosterFileException and not OperationCanceledException)
            {
                // ExcelDataReader throws its own exception types for corrupt or unsupported workbooks
                throw new RosterFileException($"The file could not be read as an Excel workbook: {ex.Message}");
            }

            if (read.Rows.Count == 0)
            {
                throw new RosterFileException("The file contains no valid roster rows.");
            }

            LogWarnings(file, read.Warnings);
            var summary = await _repository.UpsertAsync(read.Rows, cancellationToken);
            LogWarnings(file, summary.Warnings);

            _logger.LogInformation(
                "Imported '{File}': {Inserted} inserted, {Updated} updated, {Warnings} warning(s).",
                file.Name, summary.Inserted, summary.Updated, read.Warnings.Count + summary.Warnings.Count);

            await TryMoveAsync(() => session.MoveToProcessedAsync(file, cancellationToken), file, "processed");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (RosterFileException ex)
        {
            _logger.LogError(ex, "Roster file '{File}' was rejected: {Reason}", file.Name, ex.Message);
            await TryMoveAsync(() => session.MoveToFailedAsync(file, cancellationToken), file, "failed");
        }
        catch (Exception ex)
        {
            // Likely transient (FTP/database unavailable): leave the file in place so the next cycle retries it
            _logger.LogError(ex, "Roster file '{File}' could not be imported; it will be retried on the next cycle.", file.Name);
        }
    }

    private void LogWarnings(RemoteFile file, IEnumerable<string> warnings)
    {
        foreach (var warning in warnings)
        {
            _logger.LogWarning("{File}: {Warning}", file.Name, warning);
        }
    }

    private async Task TryMoveAsync(Func<Task> move, RemoteFile file, string destination)
    {
        try
        {
            await move();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An already imported file being re-imported is harmless (upsert), but surface it
            _logger.LogError(ex, "Could not move '{File}' to the {Destination} folder.", file.Name, destination);
        }
    }
}
