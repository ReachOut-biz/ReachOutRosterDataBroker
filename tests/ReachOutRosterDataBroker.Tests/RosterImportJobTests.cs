using Microsoft.Extensions.Logging.Abstractions;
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
        var job = CreateJob(session, new FakeReader(), repository);

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(1, repository.Calls);
        Assert.Equal(new[] { "processed:a.xlsx" }, session.Moves);
    }

    [Fact]
    public async Task RunAsync_MovesRejectedFileToFailedWithoutImporting()
    {
        var session = new FakeSession(File1);
        var repository = new FakeRepository();
        var job = CreateJob(session, new FakeReader { Throw = new RosterFileException("bad layout") }, repository);

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(0, repository.Calls);
        Assert.Equal(new[] { "failed:a.xlsx" }, session.Moves);
    }

    [Fact]
    public async Task RunAsync_LeavesFileInPlaceWhenDatabaseFails()
    {
        var session = new FakeSession(File1);
        var repository = new FakeRepository { Throw = new InvalidOperationException("db down") };
        var job = CreateJob(session, new FakeReader(), repository);

        await job.RunAsync(CancellationToken.None);

        Assert.Empty(session.Moves);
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
        var job = CreateJob(session, new FakeReader { Rows = Array.Empty<RosterRow>() }, new FakeRepository());

        await job.RunAsync(CancellationToken.None);

        Assert.Equal(new[] { "failed:a.xlsx" }, session.Moves);
    }

    private static RosterImportJob CreateJob(FakeSession session, FakeReader reader, FakeRepository repository) =>
        new(new FakeSource(session), reader, repository, NullLogger<RosterImportJob>.Instance);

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

        public IReadOnlyList<RosterRow> Rows { get; init; } = new[] { new RosterRow(2, new Dictionary<string, object?> { ["Email"] = "a@vrtx.com" }) };

        public RosterReadResult Read(Stream stream) =>
            Throw is null ? new RosterReadResult(Rows, Array.Empty<string>()) : throw Throw;
    }

    private sealed class FakeRepository : IRosterRepository
    {
        public int Calls { get; private set; }

        public Exception? Throw { get; init; }

        public bool ThrowOnFirstCall { get; init; }

        public Task<RosterImportSummary> UpsertAsync(IReadOnlyList<RosterRow> rows, CancellationToken cancellationToken)
        {
            Calls++;
            if (Throw is not null || (ThrowOnFirstCall && Calls == 1))
            {
                throw Throw ?? new InvalidOperationException("db down");
            }

            return Task.FromResult(new RosterImportSummary(rows.Count, 0, Array.Empty<string>()));
        }
    }
}
