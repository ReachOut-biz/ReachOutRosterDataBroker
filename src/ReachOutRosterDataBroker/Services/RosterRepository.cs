using System.Data;
using Microsoft.Data.SqlClient;
using ReachOutRosterDataBroker.Models;

namespace ReachOutRosterDataBroker.Services;

public interface IRosterRepository
{
    Task<RosterImportSummary> UpsertAsync(IReadOnlyList<RosterUser> users, CancellationToken cancellationToken);
}

public sealed class RosterRepository : IRosterRepository
{
    // ac_Users.StoreId given to users created for roster emails
    private const int StoreId = 1;

    // Per roster user:
    // 1. Find the ac_Users user by email. Existing users are never modified. When an email belongs to several
    //    users (aliases, test accounts) prefer a real account whose UserName is that email, then an approved
    //    one, then the oldest. When none exists, create one.
    // 2. Update the bl_RosterUsers row with the same Email, or insert it.
    private const string UpsertSql = @"
        SET NOCOUNT ON;
        DECLARE @UserId INT, @UserCreated BIT = 0, @RosterInserted BIT = 0;

        SELECT TOP (1) @UserId = UserId
        FROM dbo.ac_Users
        WHERE LoweredEmail = @LoweredEmail OR LoweredUserName = @LoweredEmail
        ORDER BY
            IsAnonymous,
            CASE WHEN LoweredEmail = @LoweredEmail AND LoweredUserName = @LoweredEmail THEN 0
                 WHEN LoweredEmail = @LoweredEmail THEN 1
                 ELSE 2 END,
            IsApproved DESC,
            UserId;

        IF @UserId IS NULL
        BEGIN
            INSERT INTO dbo.ac_Users
                (StoreId, UserName, LoweredUserName, Email, LoweredEmail, IsApproved, IsAnonymous, IsLockedOut,
                 CreateDate, FailedPasswordAttemptCount, FailedPasswordAnswerAttemptCount, TaxExemptionType, PrimaryWishlistId)
            VALUES
                (@StoreId, @Email, @LoweredEmail, @Email, @LoweredEmail, 1, 0, 0,
                 GETDATE(), 0, 0, 0, 0);

            SET @UserId = CAST(SCOPE_IDENTITY() AS INT);
            SET @UserCreated = 1;
        END

        UPDATE dbo.bl_RosterUsers
        SET UserId = @UserId,
            FirstName = @FirstName,
            LastName = @LastName,
            RoleName = @RoleName,
            Phone = @Phone,
            AddressLine1 = @AddressLine1,
            AddressLine2 = @AddressLine2,
            City = @City,
            StateProvince = @StateProvince,
            PostalCode = @PostalCode,
            Country = @Country
        WHERE Email = @Email;

        IF @@ROWCOUNT = 0
        BEGIN
            INSERT INTO dbo.bl_RosterUsers
                (UserId, FirstName, LastName, RoleName, Phone, AddressLine1, AddressLine2, City, StateProvince, PostalCode, Country, Email)
            VALUES
                (@UserId, @FirstName, @LastName, @RoleName, @Phone, @AddressLine1, @AddressLine2, @City, @StateProvince, @PostalCode, @Country, @Email);

            SET @RosterInserted = 1;
        END

        SELECT @UserId, @UserCreated, @RosterInserted;";

    private readonly string _connectionString;

    public RosterRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("RosterDb") ?? string.Empty;
    }

    // Each row is saved in its own transaction (user created + roster row), so a row that fails is rolled back
    // and reported in the summary's Errors while the other rows are still saved
    public async Task<RosterImportSummary> UpsertAsync(IReadOnlyList<RosterUser> users, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(UpsertSql, connection) { CommandTimeout = 120 };

        command.Parameters.Add("@StoreId", SqlDbType.Int).Value = StoreId;
        // Sizes match the bl_RosterUsers columns
        var email = AddText(command, "@Email", 255);
        var loweredEmail = AddText(command, "@LoweredEmail", 255);
        var firstName = AddText(command, "@FirstName", 50);
        var lastName = AddText(command, "@LastName", 50);
        var roleName = AddText(command, "@RoleName", 50);
        var phone = AddText(command, "@Phone", 30);
        var addressLine1 = AddText(command, "@AddressLine1", 150);
        var addressLine2 = AddText(command, "@AddressLine2", 150);
        var city = AddText(command, "@City", 100);
        var stateProvince = AddText(command, "@StateProvince", 100);
        var postalCode = AddText(command, "@PostalCode", 20);
        var country = AddText(command, "@Country", 100);

        int inserted = 0, updated = 0, usersCreated = 0;
        var errors = new List<string>();
        foreach (var user in users)
        {
            email.Value = user.Email;
            loweredEmail.Value = user.Email.ToLowerInvariant();
            firstName.Value = DbValue(user.FirstName);
            lastName.Value = DbValue(user.LastName);
            roleName.Value = DbValue(user.RoleName);
            phone.Value = DbValue(user.Phone);
            addressLine1.Value = DbValue(user.AddressLine1);
            addressLine2.Value = DbValue(user.AddressLine2);
            city.Value = DbValue(user.City);
            stateProvince.Value = DbValue(user.StateProvince);
            postalCode.Value = DbValue(user.PostalCode);
            country.Value = DbValue(user.Country);

            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
            command.Transaction = transaction;
            try
            {
                int userId;
                bool userCreated, rosterInserted;
                await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                {
                    await reader.ReadAsync(cancellationToken);
                    userId = reader.GetInt32(0);
                    userCreated = reader.GetBoolean(1);
                    rosterInserted = reader.GetBoolean(2);
                }

                await transaction.CommitAsync(cancellationToken);

                user.UserId = userId;
                usersCreated += userCreated ? 1 : 0;
                if (rosterInserted)
                {
                    inserted++;
                }
                else
                {
                    updated++;
                }
            }
            catch (SqlException ex) when (connection.State == ConnectionState.Open)
            {
                // A lost connection is not caught: it fails the file, which stays on the FTP server and is retried
                if (transaction.Connection is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }

                errors.Add($"Row not added to bl_RosterUsers for '{user.Email}' ({user.FirstName} {user.LastName}). {ex.Message}");
            }
        }

        return new RosterImportSummary(inserted, updated, usersCreated, errors);
    }

    private static SqlParameter AddText(SqlCommand command, string name, int size) =>
        command.Parameters.Add(name, SqlDbType.NVarChar, size);

    private static object DbValue(string? value) => (object?)value ?? DBNull.Value;
}
