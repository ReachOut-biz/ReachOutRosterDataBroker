using ReachOutRosterDataBroker.Models;
using ReachOutRosterDataBroker.Services;

namespace ReachOutRosterDataBroker.Tests;

public class RosterImportJobTests
{
    private static readonly RemoteFile File1 = new("/roster/a.xlsx", "a.xlsx", 10, DateTime.UtcNow);

    [Fact]
    public async Task RunAsync_ImportsFileAndMovesItToProcessed()
    {
        var session = new FakeSession(File1);
        var repository = new FakeRepository();
        var fileImports = new FakeFileImports();
        var job = CreateJob(session, new FakeReader(), repository, fileImports);

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(1, repository.Calls);
        Assert.Equal(new[] { "processed:a.xlsx" }, session.Moves);
        var record = Assert.Single(fileImports.Added);
        Assert.Equal("a.xlsx", record.FileName);
        Assert.Equal(RosterFileStatus.Processed, record.Status);
        Assert.Equal(0, record.ErrorCount);
        Assert.Null(record.ErrorDetails);
    }

    [Fact]
    public async Task RunAsync_RecordsRowsNotAddedAsProcessedWithErrors()
    {
        var session = new FakeSession(File1);
        var reader = new FakeReader { SkippedRows = new[] { "Row 3 (B Two) not added, 'Work Email' is empty." } };
        var repository = new FakeRepository { Errors = new[] { "Row not added to bl_RosterUsers for 'a@vrtx.com' (A One). constraint" } };
        var fileImports = new FakeFileImports();
        var job = CreateJob(session, reader, repository, fileImports);

        await job.RunAsync(CancellationToken.None);

        var record = Assert.Single(fileImports.Added);
        Assert.Equal(RosterFileStatus.ProcessedWithErrors, record.Status);
        Assert.Equal(2, record.ErrorCount);
        Assert.Contains("Row 3 (B Two)", record.ErrorDetails);
        Assert.Contains("a@vrtx.com", record.ErrorDetails);
        Assert.Equal(new[] { "processed:a.xlsx" }, session.Moves);
    }

    [Fact]
    public async Task RunAsync_SkipsFileThatWasAlreadyProcessed()
    {
        var session = new FakeSession(File1);
        var repository = new FakeRepository();
        var fileImports = new FakeFileImports { AlreadyProcessed = true };
        var job = CreateJob(session, new FakeReader(), repository, fileImports);

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(0, repository.Calls);
        Assert.Empty(fileImports.Added);
        Assert.Equal(new[] { "processed:a.xlsx" }, session.Moves);
    }

    [Fact]
    public async Task RunAsync_MovesRejectedFileToFailedWithoutImporting()
    {
        var session = new FakeSession(File1);
        var repository = new FakeRepository();
        var fileImports = new FakeFileImports();
        var job = CreateJob(session, new FakeReader { Throw = new RosterFileException("bad layout") }, repository, fileImports);

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(0, repository.Calls);
        Assert.Equal(new[] { "failed:a.xlsx" }, session.Moves);
        var record = Assert.Single(fileImports.Added);
        Assert.Equal(RosterFileStatus.Failed, record.Status);
        Assert.Equal(1, record.ErrorCount);
        Assert.Equal("bad layout", record.ErrorDetails);
    }

    [Fact]
    public async Task RunAsync_LeavesImportedFileInPlaceWhenHistoryCannotBeSaved()
    {
        var session = new FakeSession(File1);
        var repository = new FakeRepository();
        var fileImports = new FakeFileImports { ThrowOnAdd = true };
        var job = CreateJob(session, new FakeReader(), repository, fileImports);

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(1, repository.Calls);
        Assert.Empty(session.Moves);
    }

    [Fact]
    public async Task RunAsync_SkipsFileOlderThanLastImportedFile()
    {
        var session = new FakeSession(File1);
        var repository = new FakeRepository();
        var fileImports = new FakeFileImports { LastImportedDate = File1.Modified.AddMinutes(1) };
        var job = CreateJob(session, new FakeReader(), repository, fileImports);

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(0, repository.Calls);
        Assert.Equal(new[] { "processed:a.xlsx" }, session.Moves);
        var record = Assert.Single(fileImports.Added);
        Assert.Equal(RosterFileStatus.Skipped, record.Status);
        Assert.Contains("before the last imported file", record.ErrorDetails);
    }

    [Fact]
    public async Task RunAsync_ImportsFileNewerThanLastImportedFile()
    {
        var session = new FakeSession(File1);
        var repository = new FakeRepository();
        var fileImports = new FakeFileImports { LastImportedDate = File1.Modified.AddMinutes(-1) };
        var job = CreateJob(session, new FakeReader(), repository, fileImports);

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(1, repository.Calls);
        Assert.Equal(RosterFileStatus.Processed, Assert.Single(fileImports.Added).Status);
    }

    [Fact]
    public async Task RunAsync_LeavesRejectedFileInPlaceWhenHistoryCannotBeSaved()
    {
        var session = new FakeSession(File1);
        var fileImports = new FakeFileImports { ThrowOnAdd = true };
        var job = CreateJob(session, new FakeReader { Throw = new RosterFileException("bad layout") }, new FakeRepository(), fileImports);

        await job.RunAsync(CancellationToken.None);

        Assert.Empty(session.Moves);
    }

    [Fact]
    public async Task RunAsync_LeavesFileInPlaceWhenDatabaseFails()
    {
        var session = new FakeSession(File1);
        var repository = new FakeRepository { Throw = new InvalidOperationException("db down") };
        var fileImports = new FakeFileImports();
        var job = CreateJob(session, new FakeReader(), repository, fileImports);

        await job.RunAsync(CancellationToken.None);

        Assert.Empty(session.Moves);
        Assert.Empty(fileImports.Added);
    }

    [Fact]
    public async Task RunAsync_ContinuesWithNextFileAfterFailure()
    {
        var second = new RemoteFile("/roster/b.xlsx", "b.xlsx", 10, DateTime.UtcNow);
        var session = new FakeSession(File1, second);
        var repository = new FakeRepository { ThrowOnFirstCall = true };
        var job = CreateJob(session, new FakeReader(), repository);

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(new[] { "processed:b.xlsx" }, session.Moves);
    }

    [Fact]
    public async Task RunAsync_RejectsFileWithNoValidRows()
    {
        var session = new FakeSession(File1);
        var fileImports = new FakeFileImports();
        var reader = new FakeReader { Rows = Array.Empty<RosterFileRow>(), SkippedRows = new[] { "Row 2 (A One) not added, 'Work Email' is empty." } };
        var job = CreateJob(session, reader, new FakeRepository(), fileImports);

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(new[] { "failed:a.xlsx" }, session.Moves);
        var record = Assert.Single(fileImports.Added);
        Assert.Equal(RosterFileStatus.Failed, record.Status);
        Assert.Equal(2, record.ErrorCount);
    }

    private static RosterImportJob CreateJob(FakeSession session, FakeReader reader, FakeRepository repository, FakeFileImports? fileImports = null) =>
        new(new FakeSource(session), reader, repository, fileImports ?? new FakeFileImports());

    private sealed class FakeFileImports : IRosterFileImportRepository
    {
        public bool AlreadyProcessed { get; init; }

        public bool ThrowOnAdd { get; init; }

        public List<RosterFileImport> Added { get; } = new();

        public Task<bool> IsProcessedAsync(RemoteFile file, CancellationToken cancellationToken) => Task.FromResult(AlreadyProcessed);

        public DateTime? LastImportedDate { get; init; }

        public Task<DateTime?> GetLastImportedDateAsync(CancellationToken cancellationToken) => Task.FromResult(LastImportedDate);

        public Task AddAsync(RosterFileImport fileImport, CancellationToken cancellationToken)
        {
            if (ThrowOnAdd)
            {
                throw new InvalidOperationException("history table missing");
            }

            Added.Add(fileImport);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSource(FakeSession session) : IRosterFileSource
    {
        public Task<IRosterFileSession> OpenAsync(CancellationToken cancellationToken) => Task.FromResult<IRosterFileSession>(session);
    }

    private sealed class FakeSession(params RemoteFile[] files) : IRosterFileSession
    {
        public List<string> Moves { get; } = new();

        public Task<IReadOnlyList<RemoteFile>> ListFilesAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RemoteFile>>(files);

        public Task<byte[]> DownloadAsync(RemoteFile file, CancellationToken cancellationToken) => Task.FromResult(new byte[] { 1 });

        public Task MoveToProcessedAsync(RemoteFile file, CancellationToken cancellationToken)
        {
            Moves.Add($"processed:{file.Name}");
            return Task.CompletedTask;
        }

        public Task MoveToFailedAsync(RemoteFile file, CancellationToken cancellationToken)
        {
            Moves.Add($"failed:{file.Name}");
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeReader : IRosterExcelReader
    {
        public Exception? Throw { get; init; }

        public IReadOnlyList<RosterFileRow> Rows { get; init; } = new[]
        {
            new RosterFileRow("A", "One", "PTAM", null, null, null, null, null, null, null, "a@vrtx.com")
        };

        public IReadOnlyList<string> SkippedRows { get; init; } = Array.Empty<string>();

        public RosterReadResult Read(Stream stream) =>
            Throw is null ? new RosterReadResult(Rows, SkippedRows) : throw Throw;
    }

    private sealed class FakeRepository : IRosterRepository
    {
        public int Calls { get; private set; }

        public Exception? Throw { get; init; }

        public bool ThrowOnFirstCall { get; init; }

        public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

        public Task<RosterImportSummary> UpsertAsync(IReadOnlyList<RosterUser> users, CancellationToken cancellationToken)
        {
            Calls++;
            if (Throw is not null || (ThrowOnFirstCall && Calls == 1))
            {
                throw Throw ?? new InvalidOperationException("db down");
            }

            return Task.FromResult(new RosterImportSummary(users.Count - Errors.Count, 0, 0, Errors));
        }
    }
}
