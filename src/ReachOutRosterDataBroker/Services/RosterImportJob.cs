using NLog;
using ReachOutRosterDataBroker.Models;

namespace ReachOutRosterDataBroker.Services;

public sealed class RosterImportJob
{
    private static readonly Logger Logger = LogManager.GetLogger(AppLog.StandardLogger);

    private readonly IRosterFileSource _source;
    private readonly IRosterExcelReader _reader;
    private readonly IRosterRepository _repository;
    private readonly IRosterFileImportRepository _fileImports;

    public RosterImportJob(
        IRosterFileSource source,
        IRosterExcelReader reader,
        IRosterRepository repository,
        IRosterFileImportRepository fileImports)
    {
        _source = source;
        _reader = reader;
        _repository = repository;
        _fileImports = fileImports;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await using var session = await _source.OpenAsync(cancellationToken);
        var files = await session.ListFilesAsync(cancellationToken);

        if (files.Count == 0)
        {
            Logger.Info("No roster files waiting on the FTP server.");
            return;
        }

        Logger.Info("Found {0} roster file(s) to process.", files.Count);

        foreach (var file in files)
        {
            await ProcessFileAsync(session, file, cancellationToken);
        }
    }

    private async Task ProcessFileAsync(IRosterFileSession session, RemoteFile file, CancellationToken cancellationToken)
    {
        // Every row not added (and the reason a file is rejected), saved to bl_RosterFileImports.ErrorDetails
        var errors = new List<string>();
        try
        {
            if (await _fileImports.IsProcessedAsync(file, cancellationToken))
            {
                // Imported earlier but the move to the processed folder failed; do not import it again
                Logger.Info("'{0}' was already processed, moving it to the processed folder.", file.Name);
                await TryMoveAsync(() => session.MoveToProcessedAsync(file, cancellationToken), file, "processed");
                return;
            }

            // A file older than the newest one already imported (e.g. one left for retry while a newer file went
            // through) would overwrite newer roster data, so it is recorded as skipped instead of imported
            var fileDate = RosterFileImportRepository.ModifiedDate(file);
            var lastImportedDate = await _fileImports.GetLastImportedDateAsync(cancellationToken);
            if (fileDate < lastImportedDate)
            {
                var reason = $"Not imported, the file was modified on {fileDate:yyyy-MM-dd HH:mm:ss}, before the last imported file ({lastImportedDate:yyyy-MM-dd HH:mm:ss}).";
                Logger.Warn("{0}: {1}", file.Name, reason);
                if (await TryRecordAsync(file, RosterFileStatus.Skipped, new[] { reason }))
                {
                    await TryMoveAsync(() => session.MoveToProcessedAsync(file, cancellationToken), file, "processed");
                }

                return;
            }

            Logger.Info("Processing '{0}' ({1} bytes).", file.Name, file.Size);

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

            errors.AddRange(read.SkippedRows);

            var users = RosterUserMapper.ToEntities(read.Rows);
            if (users.Count == 0)
            {
                throw new RosterFileException("The file contains no valid roster rows.");
            }

            var summary = await _repository.UpsertAsync(users, cancellationToken);
            errors.AddRange(summary.Errors);

            LogErrors(file, errors);
            Logger.Info(
                "Imported '{0}': {1} inserted, {2} updated, {3} new user(s) created, {4} row(s) not added.",
                file.Name, summary.Inserted, summary.Updated, summary.UsersCreated, errors.Count);

            if (await TryRecordAsync(file, errors.Count == 0 ? RosterFileStatus.Processed : RosterFileStatus.ProcessedWithErrors, errors))
            {
                await TryMoveAsync(() => session.MoveToProcessedAsync(file, cancellationToken), file, "processed");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (RosterFileException ex)
        {
            LogErrors(file, errors);
            Logger.Error(ex, "Roster file '{0}' was rejected. {1}", file.Name, ex.Message);
            errors.Insert(0, ex.Message);
            if (await TryRecordAsync(file, RosterFileStatus.Failed, errors))
            {
                await TryMoveAsync(() => session.MoveToFailedAsync(file, cancellationToken), file, "failed");
            }
        }
        catch (Exception ex)
        {
            // Likely transient (FTP/database unavailable): leave the file in place so the next cycle retries it
            Logger.Error(ex, "Fatal error in ProcessFileAsync for '{0}', it will be retried on the next cycle. {1}", file.Name, ex.Message);
        }
    }

    private static void LogErrors(RemoteFile file, IEnumerable<string> errors)
    {
        foreach (var error in errors)
        {
            Logger.Error("{0}: {1}", file.Name, error);
        }
    }

    // Writes the file's row to bl_RosterFileImports. When it cannot be saved the file is left in place, so the next
    // cycle processes it again (the upsert is repeatable) and records it then.
    private async Task<bool> TryRecordAsync(RemoteFile file, string status, IReadOnlyCollection<string> errors)
    {
        try
        {
            await _fileImports.AddAsync(new RosterFileImport
            {
                FileName = file.Name,
                FileSize = file.Size,
                FileModifiedDate = RosterFileImportRepository.ModifiedDate(file),
                Status = status,
                ErrorCount = errors.Count,
                ErrorDetails = errors.Count == 0 ? null : string.Join(Environment.NewLine, errors)
            }, CancellationToken.None);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Fatal error in TryRecordAsync, could not save '{0}' to bl_RosterFileImports, it will be retried on the next cycle. {1}", file.Name, ex.Message);
            return false;
        }
    }

    private static async Task TryMoveAsync(Func<Task> move, RemoteFile file, string destination)
    {
        try
        {
            await move();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An already imported file being re-imported is harmless (upsert), but surface it
            Logger.Error(ex, "Fatal error in TryMoveAsync, could not move '{0}' to the {1} folder. {2}", file.Name, destination, ex.Message);
        }
    }
}
