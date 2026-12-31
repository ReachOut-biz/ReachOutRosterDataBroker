using ClosedXML.Excel;
using ReachOutRosterDataBroker.Services;

namespace ReachOutRosterDataBroker.Tests;

public static class TestHelpers
{
    public static RosterExcelReader CreateReader() => new();

    public static readonly string[] Headers =
    {
        "First Name", "Last Name", "Role", "Phone - Primary Home", "Primary Home Address - Line 1",
        "Primary Home Address - Line 2", "Primary Home Address - City", "Primary Home State/Province",
        "Primary Home Address - Postal Code", "Primary Home Address - Country", "Work Email"
    };

    public static MemoryStream BuildWorkbook(string sheetName, string[] headers, params object?[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(sheetName);
        for (var c = 0; c < headers.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
        }

        for (var r = 0; r < rows.Length; r++)
        {
            for (var c = 0; c < rows[r].Length; c++)
            {
                var value = rows[r][c];
                if (value is null)
                {
                    continue;
                }

                sheet.Cell(r + 2, c + 1).Value = value switch
                {
                    int i => i,
                    string s => s,
                    _ => throw new NotSupportedException()
                };
            }
        }

        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    public static object?[] Person(string first, string last, string email, object? line2 = null, object? zip = null) =>
        new object?[] { first, last, "PTAM", "+1 (828) 9894784", "12 E Owl Creek Lane", line2, "Fairview", "North Carolina", zip ?? "28730", "United States of America", email };
}
