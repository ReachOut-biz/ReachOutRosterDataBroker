# ReachOutRosterDataBroker

.NET 8 Windows service that imports the Vertex roster spreadsheet (SU-2542) into the `bl_RosterUsers` table, linking each row to an `ac_Users` user.

Every `Broker:JobIntervalMinutes` minutes (and once at startup when `Broker:RunOnStartup` is true) it:

1. Connects to the FTP server and lists files in `Ftp:RemoteFolder` matching `Ftp:FilePattern` (oldest first). Each file is checked against `bl_RosterFileImports`:
   - Already recorded as processed (same name, size and FTP modified time): not imported again, only moved to the processed folder.
   - Modified before the newest file already imported (highest `FileModifiedDate` with status `Processed` or `ProcessedWithErrors`): not imported, because it would overwrite newer roster data. It is recorded as `Skipped` and moved to the processed folder. This covers a file that was left for retry while a newer file was imported.
2. Downloads each file and reads the `Master Roster` sheet with [ExcelDataReader](https://github.com/ExcelDataReader/ExcelDataReader) into `RosterFileRow` objects, which are mapped to `RosterUser` entities (`bl_RosterUsers`).
3. Upserts the users into `dbo.bl_RosterUsers` matching on `Email`: existing rows are updated, new ones inserted. Rows are never deleted. Each row is saved in its own transaction, so a row that fails is rolled back and logged while the other rows are still saved.
   For every row the email is looked up in `ac_Users` (`LoweredEmail`, falling back to `LoweredUserName`) and its `UserId` is stored. Existing users are never modified. When no user exists one is created (UserName = Email, StoreId 1, approved, no password); it is rolled back with its roster row if that row fails. When several users share an email, a user whose `Email` matches wins over one that only matches on `UserName`; after that a non-anonymous account whose UserName is also that email wins, then an approved one, then the lowest `UserId`.
4. Adds a row to `dbo.bl_RosterFileImports` (file name, processed date, status, error count and error details) and moves the file to `<RemoteFolder>/processed` (timestamp prefixed). If that row cannot be saved, the file is left in place and imported again on the next cycle (the upsert is idempotent), so it is never moved without a history record.

## File tracking (`bl_RosterFileImports`)

Create the tables once with [`SQL\12_31_2026_RosterTable.sql`](src/ReachOutRosterDataBroker/SQL/12_31_2026_RosterTable.sql) (`bl_RosterUsers`) and [`SQL\12_31_2026_RosterImports.sql`](src/ReachOutRosterDataBroker/SQL/12_31_2026_RosterImports.sql) (`bl_RosterFileImports`). One row is written per file:

| Status | Meaning | ErrorCount / ErrorDetails |
|---|---|---|
| `Processed` | Every row was added | 0 / NULL |
| `ProcessedWithErrors` | Imported, but some rows were not added | Number of rows not added / one line per row with the reason |
| `Failed` | File rejected and moved to `failed` | Reason the file was rejected, plus any rows without an email |
| `Skipped` | Older than the last imported file, not imported, moved to `processed` | 1 / the file's date and the last imported date |

FTP or database outages are not recorded there (the file is retried on the next cycle); they are only written to the log file.

Failure handling:

- Unusable file (sheet or expected column missing, no valid rows): logged as an error and moved to `<RemoteFolder>/failed`.
- FTP or database problems: logged and the file stays in place, so the next cycle retries it (the upsert is idempotent). If a newer file is imported in the meantime, the retried file is skipped (see `Skipped` above) so it never overwrites newer values.
- Every row that is not added is logged as an error with the reason and saved in `bl_RosterFileImports.ErrorDetails`: rows without an email (row number and name), and rows the database rejects (email, name and SQL error), including values longer than their `bl_RosterUsers` column, which are rejected rather than saved shortened. If an email appears twice in a file, the later row updates the earlier one.

## Column mapping (Excel header -> `bl_RosterUsers` column)

The mapping is defined in code: the headers in `RosterExcelReader.Headers`, the table in `Models\RosterUser.cs`, and the conversion in `RosterUserMapper`.

| Excel | bl_RosterUsers |
|---|---|
| First Name | FirstName |
| Last Name | LastName |
| Role | RoleName |
| Phone - Primary Home | Phone |
| Primary Home Address - Line 1 / Line 2 | AddressLine1 / AddressLine2 |
| Primary Home Address - City | City |
| Primary Home State/Province | StateProvince |
| Primary Home Address - Postal Code | PostalCode |
| Primary Home Address - Country | Country |
| Work Email | Email |
| (looked up / created in `ac_Users` by email) | UserId |

Values are stored as provided in the file: text is trimmed and empty cells become NULL, nothing else is changed. A layout change (renamed column, new table column) needs a code change and redeploy.

## Configuration

`appsettings.json` connects to the local `vertex_prod` database with Windows authentication (`Server=.`). When installed as a service, the service account must have a SQL login with read/write access to `ac_Users`, `bl_RosterUsers` and `bl_RosterFileImports`.

Keep credentials out of `appsettings.json`. Put them in `appsettings.Production.json` (git-ignored) next to the executable, user secrets, or environment variables (`Ftp__Password`, `ConnectionStrings__RosterDb`):

```json
{
  "ConnectionStrings": { "RosterDb": "Server=...;Database=...;User Id=...;Password=...;Encrypt=True;" },
  "Ftp": { "Host": "ftp.example.com", "Username": "...", "Password": "...", "RemoteFolder": "/roster" }
}
```

## Build, test, install

```powershell
dotnet test
dotnet publish src\ReachOutRosterDataBroker -c Release -r win-x64 --self-contained false -o C:\Services\ReachOutRosterDataBroker
sc.exe create ReachOutRosterDataBroker binPath= "C:\Services\ReachOutRosterDataBroker\ReachOutRosterDataBroker.exe" start= auto
sc.exe start ReachOutRosterDataBroker
```

Logging uses NLog the same way as ReachOut.WMSMasterDataBroker: every class logs through the `standardlogger` NLog logger, which `nlog.config` writes to `logs\<date>.log` beside the executable (Debug and above, 30 days kept). When run from the console (`dotnet run`) it behaves the same way and stops with Ctrl+C.
