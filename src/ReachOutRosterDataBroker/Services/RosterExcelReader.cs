using System.Globalization;
using ExcelDataReader;
using ReachOutRosterDataBroker.Models;

namespace ReachOutRosterDataBroker.Services;

public interface IRosterExcelReader
{
    RosterReadResult Read(Stream stream);
}

public sealed class RosterExcelReader : IRosterExcelReader
{
    public const string SheetName = "Master Roster";

    // Column headers expected in the first row of the sheet
    public static class Headers
    {
        public const string FirstName = "First Name";
        public const string LastName = "Last Name";
        public const string Role = "Role";
        public const string Phone = "Phone - Primary Home";
        public const string AddressLine1 = "Primary Home Address - Line 1";
        public const string AddressLine2 = "Primary Home Address - Line 2";
        public const string City = "Primary Home Address - City";
        public const string StateProvince = "Primary Home State/Province";
        public const string PostalCode = "Primary Home Address - Postal Code";
        public const string Country = "Primary Home Address - Country";
        public const string WorkEmail = "Work Email";

        public static readonly string[] All =
        {
            FirstName, LastName, Role, Phone, AddressLine1, AddressLine2, City, StateProvince, PostalCode, Country, WorkEmail
        };
    }

    static RosterExcelReader()
    {
        // ExcelDataReader needs code page encodings (e.g. 1252) that .NET does not register by default
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
    }

    public RosterReadResult Read(Stream stream)
    {
        using var reader = ExcelReaderFactory.CreateReader(stream);
        SelectSheet(reader);

        var columns = ReadHeaderRow(reader);
        var skippedRows = new List<string>();
        var rows = new List<RosterFileRow>();
        var rowNumber = 1;

        while (reader.Read())
        {
            rowNumber++;
            var cells = Headers.All.ToDictionary(h => h, h => columns[h] < reader.FieldCount ? Normalize(reader.GetValue(columns[h])) : null);
            if (cells.Values.All(v => v is null))
            {
                continue;
            }

            var email = cells[Headers.WorkEmail];
            if (email is null)
            {
                skippedRows.Add($"Row {rowNumber} ({cells[Headers.FirstName]} {cells[Headers.LastName]}) not added, '{Headers.WorkEmail}' is empty.");
                continue;
            }

            rows.Add(new RosterFileRow(
                cells[Headers.FirstName],
                cells[Headers.LastName],
                cells[Headers.Role],
                cells[Headers.Phone],
                cells[Headers.AddressLine1],
                cells[Headers.AddressLine2],
                cells[Headers.City],
                cells[Headers.StateProvince],
                cells[Headers.PostalCode],
                cells[Headers.Country],
                email));
        }

        return new RosterReadResult(rows, skippedRows);
    }

    private static void SelectSheet(IExcelDataReader reader)
    {
        var names = new List<string>();
        do
        {
            if (string.Equals(reader.Name, SheetName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            names.Add(reader.Name);
        }
        while (reader.NextResult());

        throw new RosterFileException($"Sheet '{SheetName}' was not found. Sheets in file: {string.Join(", ", names)}.");
    }

    // Returns header -> column index for every expected header
    private static Dictionary<string, int> ReadHeaderRow(IExcelDataReader reader)
    {
        if (!reader.Read())
        {
            throw new RosterFileException("The sheet is empty; no header row found.");
        }

        var found = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            var text = Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)?.Trim();
            if (!string.IsNullOrEmpty(text))
            {
                found.TryAdd(text, i);
            }
        }

        var missing = Headers.All.Where(h => !found.ContainsKey(h)).ToList();
        if (missing.Count > 0)
        {
            throw new RosterFileException($"Expected column(s) not found in the header row: {string.Join(", ", missing)}.");
        }

        return Headers.All.ToDictionary(h => h, h => found[h]);
    }

    // Trimmed cell text; empty cells become null
    private static string? Normalize(object? raw)
    {
        var text = Convert.ToString(raw, CultureInfo.InvariantCulture)?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
