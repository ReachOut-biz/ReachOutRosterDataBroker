using FluentFTP;
using Microsoft.Extensions.Options;
using ReachOutRosterDataBroker.Models;
using ReachOutRosterDataBroker.Options;
using System.IO.Enumeration;

namespace ReachOutRosterDataBroker.Services;

public interface IRosterFileSource
{
    Task<IRosterFileSession> OpenAsync(CancellationToken cancellationToken);
}

public interface IRosterFileSession : IAsyncDisposable
{
    Task<IReadOnlyList<RemoteFile>> ListFilesAsync(CancellationToken cancellationToken);

    Task<byte[]> DownloadAsync(RemoteFile file, CancellationToken cancellationToken);

    Task MoveToProcessedAsync(RemoteFile file, CancellationToken cancellationToken);

    Task MoveToFailedAsync(RemoteFile file, CancellationToken cancellationToken);
}

public sealed class FtpRosterFileSource : IRosterFileSource
{
    private readonly FtpOptions _options;

    public FtpRosterFileSource(IOptions<FtpOptions> options)
    {
        _options = options.Value;
    }

    public async Task<IRosterFileSession> OpenAsync(CancellationToken cancellationToken)
    {
        var client = new AsyncFtpClient(_options.Host, _options.Username, _options.Password, _options.Port);
        client.Config.EncryptionMode = Enum.Parse<FtpEncryptionMode>(_options.EncryptionMode, ignoreCase: true);
        client.Config.ValidateAnyCertificate = _options.AcceptAnyCertificate;
        client.Config.ConnectTimeout = _options.ConnectTimeoutSeconds * 1000;
        client.Config.DataConnectionConnectTimeout = _options.ConnectTimeoutSeconds * 1000;

        try
        {
            await client.Connect(cancellationToken);
        }
        catch
        {
            client.Dispose();
            throw;
        }

        return new FtpSession(client, _options);
    }

    private sealed class FtpSession : IRosterFileSession
    {
        private readonly AsyncFtpClient _client;
        private readonly FtpOptions _options;

        public FtpSession(AsyncFtpClient client, FtpOptions options)
        {
            _client = client;
            _options = options;
        }

        public async Task<IReadOnlyList<RemoteFile>> ListFilesAsync(CancellationToken cancellationToken)
        {
            var listing = await _client.GetListing(_options.RemoteFolder, cancellationToken);
            return listing
                .Where(i => i.Type == FtpObjectType.File
                    && FileSystemName.MatchesSimpleExpression(_options.FilePattern, i.Name, ignoreCase: true))
                .OrderBy(i => i.Modified)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .Select(i => new RemoteFile(i.FullName, i.Name, i.Size, i.Modified))
                .ToList();
        }

        public async Task<byte[]> DownloadAsync(RemoteFile file, CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();
            var ok = await _client.DownloadStream(buffer, file.FullPath, token: cancellationToken);
            if (!ok)
            {
                throw new IOException($"FTP download of '{file.FullPath}' failed.");
            }

            return buffer.ToArray();
        }

        public Task MoveToProcessedAsync(RemoteFile file, CancellationToken cancellationToken) =>
            MoveAsync(file, _options.ProcessedFolder, cancellationToken);

        public Task MoveToFailedAsync(RemoteFile file, CancellationToken cancellationToken) =>
            MoveAsync(file, _options.FailedFolder, cancellationToken);

        public ValueTask DisposeAsync()
        {
            _client.Dispose();
            return ValueTask.CompletedTask;
        }

        private async Task MoveAsync(RemoteFile file, string folder, CancellationToken cancellationToken)
        {
            var targetFolder = folder.StartsWith('/')
                ? folder.TrimEnd('/')
                : $"{_options.RemoteFolder.TrimEnd('/')}/{folder.Trim('/')}";

            await _client.CreateDirectory(targetFolder, cancellationToken);

            // Timestamp prefix keeps a re-delivered file with the same name from overwriting the earlier archive
            var target = $"{targetFolder}/{DateTime.UtcNow:yyyyMMddHHmmss}_{file.Name}";
            await _client.MoveFile(file.FullPath, target, FtpRemoteExists.Overwrite, cancellationToken);
        }
    }
}
