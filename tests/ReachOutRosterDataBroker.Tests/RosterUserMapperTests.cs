using ReachOutRosterDataBroker.Models;
using ReachOutRosterDataBroker.Services;

namespace ReachOutRosterDataBroker.Tests;

public class RosterUserMapperTests
{
    [Fact]
    public void ToEntities_MapsFileRowToRosterUser()
    {
        var row = new RosterFileRow("Laura", "Anderson", "PTAM", "+1 (828) 9894784", "12 E Owl Creek Lane", "Apt 4",
            "Fairview", "North Carolina", "28730", "United States of America", "laura_anderson@vrtx.com");

        var user = Assert.Single(RosterUserMapper.ToEntities(new[] { row }));

        Assert.Null(user.UserId);
        Assert.Equal("Laura", user.FirstName);
        Assert.Equal("Anderson", user.LastName);
        Assert.Equal("PTAM", user.RoleName);
        Assert.Equal("+1 (828) 9894784", user.Phone);
        Assert.Equal("12 E Owl Creek Lane", user.AddressLine1);
        Assert.Equal("Apt 4", user.AddressLine2);
        Assert.Equal("Fairview", user.City);
        Assert.Equal("North Carolina", user.StateProvince);
        Assert.Equal("28730", user.PostalCode);
        Assert.Equal("United States of America", user.Country);
        Assert.Equal("laura_anderson@vrtx.com", user.Email);
    }
}
