using System.Data;
using Microsoft.Data.SqlClient;
using ReachOutRosterDataBroker.Models;

namespace ReachOutRosterDataBroker.Services;

public interface IRosterFileImportRepository
{
    // True when this file (same name, size and modified time) was already imported
    Task<bool> IsProcessedAsync(RemoteFile file, CancellationToken cancellationToken);

    // Newest FileModifiedDate of the files imported so far (Processed or ProcessedWithErrors), null when none
    Task<DateTime?> GetLastImportedDateAsync(CancellationToken cancellationToken);

    Task AddAsync(RosterFileImport fileImport, CancellationToken cancellationToken);
}

public sealed class RosterFileImportRepository : IRosterFileImportRepository
{
    private const string IsProcessedSql = @"
        SELECT CASE WHEN EXISTS (
            SELECT 1
            FROM dbo.bl_RosterFileImports
            WHERE FileName = @FileName
              AND FileSize = @FileSize
              AND (FileModifiedDate = @FileModifiedDate OR (FileModifiedDate IS NULL AND @FileModifiedDate IS NULL))
              AND Status IN (@Processed, @ProcessedWithErrors)) THEN 1 ELSE 0 END;";

    private const string LastImportedDateSql = @"
        SELECT MAX(FileModifiedDate)
        FROM dbo.bl_RosterFileImports
        WHERE Status IN (@Processed, @ProcessedWithErrors);";

    private const string InsertSql = @"
        INSERT INTO dbo.bl_RosterFileImports (FileName, FileSize, FileModifiedDate, ProcessedDate, Status, ErrorCount, ErrorDetails)
        VALUES (@FileName, @FileSize, @FileModifiedDate, GETDATE(), @Status, @ErrorCount, @ErrorDetails);";

    private readonly string _connectionString;

    public RosterFileImportRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("RosterDb") ?? string.Empty;
    }

    public async Task<bool> IsProcessedAsync(RemoteFile file, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(IsProcessedSql, connection);
        AddFileParameters(command, file.Name, file.Size, ModifiedDate(file));
        AddImportedStatusParameters(command);

        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken)) == 1;
    }

    public async Task<DateTime?> GetLastImportedDateAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(LastImportedDateSql, connection);
        AddImportedStatusParameters(command);

        return await command.ExecuteScalarAsync(cancellationToken) is DateTime date ? date : null;
    }

    public async Task AddAsync(RosterFileImport fileImport, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(InsertSql, connection);
        AddFileParameters(command, fileImport.FileName, fileImport.FileSize, fileImport.FileModifiedDate);
        command.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = fileImport.Status;
        command.Parameters.Add("@ErrorCount", SqlDbType.Int).Value = fileImport.ErrorCount;
        command.Parameters.Add("@ErrorDetails", SqlDbType.NVarChar, -1).Value = (object?)fileImport.ErrorDetails ?? DBNull.Value;

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Some FTP servers do not report a modified time (FluentFTP returns DateTime.MinValue)
    public static DateTime? ModifiedDate(RemoteFile file) =>
        file.Modified == DateTime.MinValue ? null : file.Modified;

    private static void AddImportedStatusParameters(SqlCommand command)
    {
        command.Parameters.Add("@Processed", SqlDbType.NVarChar, 20).Value = RosterFileStatus.Processed;
        command.Parameters.Add("@ProcessedWithErrors", SqlDbType.NVarChar, 20).Value = RosterFileStatus.ProcessedWithErrors;
    }

    private static void AddFileParameters(SqlCommand command, string fileName, long fileSize, DateTime? modified)
    {
        command.Parameters.Add("@FileName", SqlDbType.NVarChar, 260).Value = fileName;
        command.Parameters.Add("@FileSize", SqlDbType.BigInt).Value = fileSize;
        command.Parameters.Add("@FileModifiedDate", SqlDbType.DateTime2).Value = (object?)modified ?? DBNull.Value;
    }
}
