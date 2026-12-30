using System.Globalization;
using System.Net.Mail;
using ExcelDataReader;
using Microsoft.Extensions.Options;
using ReachOutRosterDataBroker.Models;
using ReachOutRosterDataBroker.Options;

namespace ReachOutRosterDataBroker.Services;

public interface IRosterExcelReader
{
    RosterReadResult Read(Stream stream);
}

public sealed class RosterExcelReader : IRosterExcelReader
{
    static RosterExcelReader()
    {
        // ExcelDataReader needs code page encodings (e.g. 1252) that .NET does not register by default
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
    }

    private readonly RosterOptions _options;

    public RosterExcelReader(IOptions<RosterOptions> options)
    {
        _options = options.Value;
    }

    public RosterReadResult Read(Stream stream)
    {
        using var reader = ExcelReaderFactory.CreateReader(stream);
        SelectSheet(reader);

        var headers = ReadHeaders(reader);
        var columnIndexes = ResolveMappedColumns(headers);
        var zeroAsEmpty = new HashSet<string>(_options.ZeroAsEmptyColumns, StringComparer.OrdinalIgnoreCase);

        var warnings = new List<string>();
        var rowsByKey = new Dictionary<string, RosterRow>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        var rowNumber = _options.HeaderRow;

        while (reader.Read())
        {
            rowNumber++;
            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            var hasData = false;

            foreach (var (excelHeader, (dbColumn, index)) in columnIndexes)
            {
                var value = index < reader.FieldCount ? Normalize(excelHeader, reader.GetValue(index), zeroAsEmpty) : null;
                values[dbColumn] = value;
                hasData |= value is not null;
            }

            if (!hasData)
            {
                continue;
            }

            var key = values.GetValueOrDefault(_options.KeyColumn) as string;
            if (string.IsNullOrEmpty(key))
            {
                warnings.Add($"Row {rowNumber}: skipped, '{_options.KeyColumn}' is empty.");
                continue;
            }

            if (_options.KeyColumn.Equals("Email", StringComparison.OrdinalIgnoreCase) && !MailAddress.TryCreate(key, out _))
            {
                warnings.Add($"Row {rowNumber}: skipped, '{key}' is not a valid email address.");
                continue;
            }

            if (rowsByKey.ContainsKey(key))
            {
                warnings.Add($"Row {rowsByKey[key].RowNumber}: superseded by duplicate '{key}' on row {rowNumber}.");
            }
            else
            {
                order.Add(key);
            }

            rowsByKey[key] = new RosterRow(rowNumber, values);
        }

        return new RosterReadResult(order.Select(k => rowsByKey[k]).ToList(), warnings);
    }

    private void SelectSheet(IExcelDataReader reader)
    {
        if (string.IsNullOrWhiteSpace(_options.SheetName))
        {
            return;
        }

        var names = new List<string>();
        do
        {
            if (string.Equals(reader.Name, _options.SheetName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            names.Add(reader.Name);
        }
        while (reader.NextResult());

        throw new RosterFileException($"Sheet '{_options.SheetName}' was not found. Sheets in file: {string.Join(", ", names)}.");
    }

    private Dictionary<string, int> ReadHeaders(IExcelDataReader reader)
    {
        for (var i = 0; i < _options.HeaderRow; i++)
        {
            if (!reader.Read())
            {
                throw new RosterFileException($"The sheet has fewer than {_options.HeaderRow} rows; no header row found.");
            }
        }

        var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            var text = Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)?.Trim();
            if (!string.IsNullOrEmpty(text))
            {
                headers.TryAdd(text, i);
            }
        }

        return headers;
    }

    private Dictionary<string, (string DbColumn, int Index)> ResolveMappedColumns(Dictionary<string, int> headers)
    {
        var resolved = new Dictionary<string, (string, int)>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();

        foreach (var (excelHeader, dbColumn) in _options.ColumnMappings)
        {
            if (headers.TryGetValue(excelHeader.Trim(), out var index))
            {
                resolved[excelHeader] = (dbColumn, index);
            }
            else
            {
                missing.Add(excelHeader);
            }
        }

        if (missing.Count > 0)
        {
            throw new RosterFileException($"Expected column(s) not found in header row {_options.HeaderRow}: {string.Join(", ", missing)}.");
        }

        return resolved;
    }

    private object? Normalize(string excelHeader, object? raw, HashSet<string> zeroAsEmpty)
    {
        switch (raw)
        {
            case null:
            case DBNull:
                return null;
            case DateTime date:
                return date;
            case bool flag:
                return flag;
        }

        var text = raw switch
        {
            string s => s.Trim(),
            double d => FormatNumber(d),
            float f => FormatNumber(f),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => Convert.ToString(raw, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty
        };

        if (text.Length == 0 || (text == "0" && zeroAsEmpty.Contains(excelHeader)))
        {
            return null;
        }

        if (_options.ZeroPadColumns.TryGetValue(excelHeader, out var width) && text.All(char.IsDigit))
        {
            text = text.PadLeft(width, '0');
        }

        return text;
    }

    private static string FormatNumber(double value) =>
        value == Math.Floor(value) && Math.Abs(value) < 1e15
            ? ((long)value).ToString(CultureInfo.InvariantCulture)
            : value.ToString("R", CultureInfo.InvariantCulture);
}
