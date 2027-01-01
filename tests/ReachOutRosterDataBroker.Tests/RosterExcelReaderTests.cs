using ReachOutRosterDataBroker.Models;
using static ReachOutRosterDataBroker.Tests.TestHelpers;

namespace ReachOutRosterDataBroker.Tests;

public class RosterExcelReaderTests
{
    [Fact]
    public void Read_MapsSheetColumnsToRow()
    {
        using var file = BuildWorkbook("Master Roster", Headers, Person("Laura", "Anderson", "laura_anderson@vrtx.com"));

        var result = CreateReader().Read(file);

        var row = Assert.Single(result.Rows);
        Assert.Equal("Laura", row.FirstName);
        Assert.Equal("Anderson", row.LastName);
        Assert.Equal("PTAM", row.Role);
        Assert.Equal("+1 (828) 9894784", row.Phone);
        Assert.Equal("12 E Owl Creek Lane", row.AddressLine1);
        Assert.Null(row.AddressLine2);
        Assert.Equal("Fairview", row.City);
        Assert.Equal("North Carolina", row.StateProvince);
        Assert.Equal("28730", row.PostalCode);
        Assert.Equal("United States of America", row.Country);
        Assert.Equal("laura_anderson@vrtx.com", row.WorkEmail);
    }

    [Fact]
    public void Read_KeepsAddressLine2AsProvided()
    {
        using var file = BuildWorkbook("Master Roster", Headers,
            Person("A", "One", "a@vrtx.com", line2: 0),
            Person("B", "Two", "b@vrtx.com", line2: "Apt 4"));

        var result = CreateReader().Read(file);

        Assert.Equal("0", result.Rows[0].AddressLine2);
        Assert.Equal("Apt 4", result.Rows[1].AddressLine2);
    }

    [Fact]
    public void Read_KeepsNumericPostalCodeAsProvided()
    {
        using var file = BuildWorkbook("Master Roster", Headers, Person("A", "One", "a@vrtx.com", zip: 2134));

        var result = CreateReader().Read(file);

        Assert.Equal("2134", result.Rows[0].PostalCode);
    }

    [Fact]
    public void Read_SkipsBlankRowsAndRowsWithoutEmail()
    {
        using var file = BuildWorkbook("Master Roster", Headers,
            Person("A", "One", "a@vrtx.com"),
            new object?[Headers.Length],
            Person("C", "Three", ""));

        var result = CreateReader().Read(file);

        Assert.Single(result.Rows);
        Assert.Contains("Row 4 (C Three) not added", Assert.Single(result.SkippedRows));
    }

    [Fact]
    public void Read_ThrowsWhenSheetIsMissing()
    {
        using var file = BuildWorkbook("Other", Headers, Person("A", "One", "a@vrtx.com"));

        var ex = Assert.Throws<RosterFileException>(() => CreateReader().Read(file));

        Assert.Contains("Master Roster", ex.Message);
    }

    [Fact]
    public void Read_ThrowsWhenMappedColumnIsMissing()
    {
        var headers = Headers.Where(h => h != "Work Email").ToArray();
        using var file = BuildWorkbook("Master Roster", headers, new object?[] { "A", "One" });

        var ex = Assert.Throws<RosterFileException>(() => CreateReader().Read(file));

        Assert.Contains("Work Email", ex.Message);
    }
}
