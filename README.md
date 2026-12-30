# ReachOutRosterDataBroker

.NET 8 Windows service that imports the Vertex roster spreadsheet (SU-2542) into the `bl_Roster` table.

Every `Broker:PollFrequencyMinutes` minutes (and once at startup when `Broker:RunOnStartup` is true) it:

1. Connects to the FTP server and lists files in `Ftp:RemoteFolder` matching `Ftp:FilePattern` (oldest first).
2. Downloads each file and reads the `Roster:SheetName` sheet with [ExcelDataReader](https://github.com/ExcelDataReader/ExcelDataReader).
3. Upserts the rows into `Roster:TableName` in a single transaction, matching on `Roster:KeyColumn` (`Email`): existing rows are updated, new ones inserted. Rows are never deleted.
4. Moves the file to `<RemoteFolder>/processed` (timestamp prefixed).

Failure handling:

- Unusable file (sheet or mapped column missing, no valid rows): logged as an error and moved to `<RemoteFolder>/failed`.
- FTP or database problems: logged and the file stays in place, so the next cycle retries it (the upsert is idempotent).
- Rows with an empty/invalid email are skipped with a warning; duplicate emails in one file keep the last row; values longer than the column are truncated with a warning.

## Column mapping (`Roster:ColumnMappings`, Excel header -> `bl_Roster` column)

| Excel | bl_Roster |
|---|---|
| First Name | FirstName |
| Last Name | LastName |
| (derived) | FullName = First + Last |
| Role | JobTitle |
| Phone - Primary Home | PhoneNumber |
| Primary Home Address - Line 1 / Line 2 | AssayShippingStreetAddress1 / 2 |
| Primary Home Address - City | AssayShippingCity |
| Primary Home State/Province | AssayShippingState |
| Primary Home Address - Postal Code | AssayShippingPostalCode |
| Work Email | Email |
| (constant, `Roster:StaticValues`) | Status = `Active` |

The mapping is configuration only. On every run the target table is inspected; a mapped column that does not exist (or is computed/identity) stops the import with a clear error. `Country` has no column and is not imported. `ZeroAsEmptyColumns` turns the `0` the sheet holds for blank address line 2 into NULL; `ZeroPadColumns` restores leading zeros on ZIP codes.

## Configuration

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

Logs are written to `logs\<date>.log` beside the executable (NLog, `nlog.config`). When run from the console (`dotnet run`) it behaves the same way and stops with Ctrl+C.
