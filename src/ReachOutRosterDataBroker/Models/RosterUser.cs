namespace ReachOutRosterDataBroker.Models;

// dbo.bl_RosterUsers
public sealed class RosterUser
{
    public int RosterId { get; set; }

    // ac_Users.UserId; resolved (or created) from Email during the import
    public int? UserId { get; set; }

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public string? RoleName { get; set; }

    public string? Phone { get; set; }

    public string? AddressLine1 { get; set; }

    public string? AddressLine2 { get; set; }

    public string? City { get; set; }

    public string? StateProvince { get; set; }

    public string? PostalCode { get; set; }

    public string? Country { get; set; }

    public string Email { get; set; } = string.Empty;
}
