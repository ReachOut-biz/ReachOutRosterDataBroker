using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using ReachOutRosterDataBroker.Models;
using ReachOutRosterDataBroker.Options;

namespace ReachOutRosterDataBroker.Services;

public interface IRosterRepository
{
    Task<RosterImportSummary> UpsertAsync(IReadOnlyList<RosterRow> rows, CancellationToken cancellationToken);
}

public sealed class RosterRepository : IRosterRepository
{
    private static readonly Regex TableNamePattern = new(@"^[A-Za-z0-9_]+(\.[A-Za-z0-9_]+)?$", RegexOptions.Compiled);

    private readonly RosterOptions _options;
    private readonly string _connectionString;

    public RosterRepository(IOptions<RosterOptions> options, IConfiguration configuration)
    {
        _options = options.Value;
        _connectionString = configuration.GetConnectionString("RosterDb") ?? string.Empty;
    }

    public async Task<RosterImportSummary> UpsertAsync(IReadOnlyList<RosterRow> rows, CancellationToken cancellationToken)
    {
        var table = QuoteTableName(_options.TableName);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var schema = await LoadSchemaAsync(connection, cancellationToken);
        var targetColumns = ResolveTargetColumns(schema);
        var keyColumn = targetColumns.First(c => c.Equals(_options.KeyColumn, StringComparison.OrdinalIgnoreCase));

        var warnings = new List<string>();
        var prepared = new List<Dictionary<string, object?>>();
        foreach (var row in rows)
        {
            if (TryPrepare(row, targetColumns, schema, keyColumn, warnings, out var values))
            {
                prepared.Add(values);
            }
        }

        var sql = BuildUpsertSql(table, targetColumns, keyColumn);
        var inserted = 0;
        var updated = 0;

        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 120 };
        for (var i = 0; i < targetColumns.Count; i++)
        {
            var info = schema[targetColumns[i]];
            var parameter = new SqlParameter($"@p{i}", info.SqlDbType);
            if (info.Size.HasValue)
            {
                parameter.Size = info.Size.Value;
            }

            command.Parameters.Add(parameter);
        }

        foreach (var values in prepared)
        {
            for (var i = 0; i < targetColumns.Count; i++)
            {
                command.Parameters[i].Value = values[targetColumns[i]] ?? DBNull.Value;
            }

            var wasInserted = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken)) == 1;
            if (wasInserted)
            {
                inserted++;
            }
            else
            {
                updated++;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return new RosterImportSummary(inserted, updated, warnings);
    }

    private static string BuildUpsertSql(string table, IReadOnlyList<string> columns, string keyColumn)
    {
        var keyIndex = columns.ToList().FindIndex(c => c.Equals(keyColumn, StringComparison.OrdinalIgnoreCase));

        var sql = new StringBuilder();
        sql.Append("UPDATE ").Append(table).Append(" SET ");
        sql.Append(string.Join(", ", columns
            .Select((c, i) => (c, i))
            .Where(x => x.i != keyIndex)
            .Select(x => $"[{x.c}] = @p{x.i}")));
        sql.Append($" WHERE [{keyColumn}] = @p{keyIndex}; ");
        sql.Append("IF @@ROWCOUNT = 0 BEGIN INSERT INTO ").Append(table).Append(" (");
        sql.Append(string.Join(", ", columns.Select(c => $"[{c}]")));
        sql.Append(") VALUES (");
        sql.Append(string.Join(", ", columns.Select((_, i) => $"@p{i}")));
        sql.Append("); SELECT 1; END ELSE SELECT 0;");
        return sql.ToString();
    }

    private List<string> ResolveTargetColumns(Dictionary<string, ColumnInfo> schema)
    {
        var requested = _options.ColumnMappings.Values
            .Concat(_options.StaticValues.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // FullName is derived from first + last name when the table has it and it is not mapped explicitly
        if (!requested.Contains("FullName", StringComparer.OrdinalIgnoreCase) && schema.ContainsKey("FullName")
            && requested.Contains("FirstName", StringComparer.OrdinalIgnoreCase)
            && requested.Contains("LastName", StringComparer.OrdinalIgnoreCase))
        {
            requested.Add("FullName");
        }

        var problems = new List<string>();
        var resolved = new List<string>();
        foreach (var name in requested)
        {
            if (!schema.TryGetValue(name, out var info))
            {
                problems.Add($"'{name}' does not exist in {_options.TableName}");
            }
            else if (info.IsComputed || info.IsIdentity)
            {
                problems.Add($"'{name}' is computed/identity and cannot be written");
            }
            else
            {
                resolved.Add(info.Name);
            }
        }

        if (!resolved.Contains(_options.KeyColumn, StringComparer.OrdinalIgnoreCase))
        {
            problems.Add($"KeyColumn '{_options.KeyColumn}' is not one of the mapped columns");
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException("Roster column configuration is invalid: " + string.Join("; ", problems) + ".");
        }

        return resolved;
    }

    private bool TryPrepare(
        RosterRow row,
        IReadOnlyList<string> columns,
        Dictionary<string, ColumnInfo> schema,
        string keyColumn,
        List<string> warnings,
        out Dictionary<string, object?> values)
    {
        values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        foreach (var column in columns)
        {
            object? raw;
            if (_options.StaticValues.TryGetValue(column, out var constant))
            {
                raw = constant;
            }
            else if (row.Values.TryGetValue(column, out var cell))
            {
                raw = cell;
            }
            else if (column.Equals("FullName", StringComparison.OrdinalIgnoreCase))
            {
                raw = string.Join(' ', new[] { row.Values.GetValueOrDefault("FirstName"), row.Values.GetValueOrDefault("LastName") }
                    .Select(v => v?.ToString())
                    .Where(v => !string.IsNullOrWhiteSpace(v)));
                if ((string)raw == string.Empty)
                {
                    raw = null;
                }
            }
            else
            {
                raw = null;
            }

            if (!TryConvert(raw, schema[column], out var converted, out var problem))
            {
                warnings.Add($"Row {row.RowNumber}: skipped, {column}: {problem}");
                return false;
            }

            if (converted is string text && schema[column].MaxLength is int max && text.Length > max)
            {
                if (column.Equals(keyColumn, StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add($"Row {row.RowNumber}: skipped, key '{text}' is longer than the {max} characters allowed in {column}.");
                    return false;
                }

                warnings.Add($"Row {row.RowNumber}: {column} truncated to {max} characters.");
                converted = text[..max];
            }

            values[column] = converted;
        }

        return true;
    }

    private static bool TryConvert(object? raw, ColumnInfo info, out object? converted, out string problem)
    {
        converted = null;
        problem = string.Empty;

        if (raw is null)
        {
            return true;
        }

        switch (info.SqlDbType)
        {
            case SqlDbType.DateTime or SqlDbType.DateTime2 or SqlDbType.SmallDateTime or SqlDbType.Date:
                if (raw is DateTime date)
                {
                    converted = date;
                    return true;
                }

                if (DateTime.TryParse(raw.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                {
                    converted = parsed;
                    return true;
                }

                problem = $"'{raw}' is not a valid date";
                return false;

            case SqlDbType.Int or SqlDbType.BigInt or SqlDbType.SmallInt or SqlDbType.TinyInt:
                if (long.TryParse(raw.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                {
                    converted = info.SqlDbType == SqlDbType.BigInt ? number : (object)(int)number;
                    return true;
                }

                problem = $"'{raw}' is not a valid whole number";
                return false;

            case SqlDbType.Bit:
                if (raw is bool flag)
                {
                    converted = flag;
                    return true;
                }

                if (bool.TryParse(raw.ToString(), out var parsedFlag))
                {
                    converted = parsedFlag;
                    return true;
                }

                problem = $"'{raw}' is not a valid boolean";
                return false;

            default:
                converted = raw is DateTime dt ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : raw.ToString();
                return true;
        }
    }

    private async Task<Dictionary<string, ColumnInfo>> LoadSchemaAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        const string sql = @"
            SELECT c.name, t.name AS type_name, c.max_length, c.is_computed, c.is_identity
            FROM sys.columns c
            INNER JOIN sys.types t ON t.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID(@table)";

        var schema = new Dictionary<string, ColumnInfo>(StringComparer.OrdinalIgnoreCase);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@table", SqlDbType.NVarChar, 256).Value = _options.TableName;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var typeName = reader.GetString(1);
            if (!Enum.TryParse<SqlDbType>(typeName, ignoreCase: true, out var sqlDbType))
            {
                sqlDbType = SqlDbType.NVarChar;
            }

            var bytes = (int)reader.GetInt16(2);
            int? size = sqlDbType switch
            {
                SqlDbType.VarChar or SqlDbType.Char => bytes,
                SqlDbType.NVarChar or SqlDbType.NChar => bytes < 0 ? bytes : bytes / 2,
                _ => null
            };

            schema[reader.GetString(0)] = new ColumnInfo(reader.GetString(0), sqlDbType, size, reader.GetBoolean(3), reader.GetBoolean(4));
        }

        if (schema.Count == 0)
        {
            throw new InvalidOperationException($"Table {_options.TableName} was not found or has no readable columns.");
        }

        return schema;
    }

    private static string QuoteTableName(string tableName)
    {
        if (!TableNamePattern.IsMatch(tableName))
        {
            throw new InvalidOperationException($"Roster:TableName '{tableName}' is not a valid [schema.]table name.");
        }

        return string.Join('.', tableName.Split('.').Select(part => $"[{part}]"));
    }

    private sealed record ColumnInfo(string Name, SqlDbType SqlDbType, int? Size, bool IsComputed, bool IsIdentity)
    {
        // -1 means (max); no length limit to enforce
        public int? MaxLength => Size is > 0 ? Size : null;
    }
}
