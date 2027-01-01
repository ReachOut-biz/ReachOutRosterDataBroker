
-- One row per roster file processed by ReachOutRosterDataBroker.
-- Not dropped when it already exists, so the import history is kept when the script is re-run.
IF OBJECT_ID(N'dbo.bl_RosterFileImports', N'U') IS NULL
BEGIN
	CREATE TABLE dbo.bl_RosterFileImports
	(
		FileImportId     INT IDENTITY(1,1) NOT NULL,
		FileName         NVARCHAR(260)     NOT NULL,   -- File name on the FTP server
		FileSize         BIGINT            NOT NULL,   -- Size on the FTP server (bytes)
		FileModifiedDate DATETIME2         NULL,       -- Last modified time on the FTP server
		ProcessedDate    DATETIME          NOT NULL CONSTRAINT DF_bl_RosterFileImports_ProcessedDate DEFAULT (GETDATE()),
		Status           NVARCHAR(20)      NOT NULL,   -- Processed, ProcessedWithErrors, Failed, Skipped
		ErrorCount       INT               NOT NULL CONSTRAINT DF_bl_RosterFileImports_ErrorCount DEFAULT (0),
		ErrorDetails     NVARCHAR(MAX)     NULL,       -- One line per error
		CONSTRAINT PK_bl_RosterFileImports PRIMARY KEY CLUSTERED (FileImportId)
	);

	CREATE NONCLUSTERED INDEX IX_bl_RosterFileImports_FileName
		ON dbo.bl_RosterFileImports (FileName);
END
GO
