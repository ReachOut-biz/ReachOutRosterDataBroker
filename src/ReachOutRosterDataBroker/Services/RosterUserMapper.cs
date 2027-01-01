using ReachOutRosterDataBroker.Models;

namespace ReachOutRosterDataBroker.Services;

public static class RosterUserMapper
{
    public static IReadOnlyList<RosterUser> ToEntities(IEnumerable<RosterFileRow> rows) =>
        rows.Select(row => new RosterUser
        {
            FirstName = row.FirstName,
            LastName = row.LastName,
            RoleName = row.Role,
            Phone = row.Phone,
            AddressLine1 = row.AddressLine1,
            AddressLine2 = row.AddressLine2,
            City = row.City,
            StateProvince = row.StateProvince,
            PostalCode = row.PostalCode,
            Country = row.Country,
            Email = row.WorkEmail
        }).ToList();
}
