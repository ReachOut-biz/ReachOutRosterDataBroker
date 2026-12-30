using ReachOutRosterDataBroker.Models;
using static ReachOutRosterDataBroker.Tests.TestHelpers;

namespace ReachOutRosterDataBroker.Tests;

public class RosterExcelReaderTests
{
    [Fact]
    public void Read_MapsExcelColumnsToDatabaseColumns()
    {
        using var file = BuildWorkbook("Master Roster", Headers, Person("Laura", "Anderson", "laura_anderson@vrtx.com"));

        var result = CreateReader().Read(file);

        var row = Assert.Single(result.Rows);
        Assert.Equal(2, row.RowNumber);
        Assert.Equal("Laura", row.Values["FirstName"]);
        Assert.Equal("Anderson", row.Values["LastName"]);
        Assert.Equal("PTAM", row.Values["JobTitle"]);
        Assert.Equal("+1 (828) 9894784", row.Values["PhoneNumber"]);
        Assert.Equal("12 E Owl Creek Lane", row.Values["AssayShippingStreetAddress1"]);
        Assert.Equal("Fairview", row.Values["AssayShippingCity"]);
        Assert.Equal("North Carolina", row.Values["AssayShippingState"]);
        Assert.Equal("28730", row.Values["AssayShippingPostalCode"]);
        Assert.Equal("laura_anderson@vrtx.com", row.Values["Email"]);
        Assert.DoesNotContain("Country", row.Values.Keys);
    }

    [Fact]
    public void Read_TreatsZeroInAddressLine2AsEmpty()
    {
        using var file = BuildWorkbook("Master Roster", Headers,
            Person("A", "One", "a@vrtx.com", line2: 0),
            Person("B", "Two", "b@vrtx.com", line2: "Apt 4"));

        var result = CreateReader().Read(file);

        Assert.Null(result.Rows[0].Values["AssayShippingStreetAddress2"]);
        Assert.Equal("Apt 4", result.Rows[1].Values["AssayShippingStreetAddress2"]);
    }

    [Fact]
    public void Read_PadsNumericPostalCodeWithLeadingZeros()
    {
        using var file = BuildWorkbook("Master Roster", Headers, Person("A", "One", "a@vrtx.com", zip: 2134));

        var result = CreateReader().Read(file);

        Assert.Equal("02134", result.Rows[0].Values["AssayShippingPostalCode"]);
    }

    [Fact]
    public void Read_SkipsBlankRowsAndRowsWithoutValidEmail()
    {
        using var file = BuildWorkbook("Master Roster", Headers,
            Person("A", "One", "a@vrtx.com"),
            new object?[Headers.Length],
            Person("B", "Two", "not-an-email"),
            Person("C", "Three", ""));

        var result = CreateReader().Read(file);

        Assert.Single(result.Rows);
        Assert.Equal(2, result.Warnings.Count);
    }

    [Fact]
    public void Read_LastDuplicateEmailWins()
    {
        using var file = BuildWorkbook("Master Roster", Headers,
            Person("Old", "Name", "dup@vrtx.com"),
            Person("New", "Name", "DUP@vrtx.com"));

        var result = CreateReader().Read(file);

        var row = Assert.Single(result.Rows);
        Assert.Equal("New", row.Values["FirstName"]);
        Assert.Single(result.Warnings);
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
