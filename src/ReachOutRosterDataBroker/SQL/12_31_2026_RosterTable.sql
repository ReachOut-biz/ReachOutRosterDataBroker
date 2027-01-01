IF OBJECT_ID(N'dbo.bl_RosterUsers', N'U') IS NOT NULL
    DROP TABLE dbo.bl_RosterUsers;
GO

CREATE TABLE dbo.bl_RosterUsers
(
    RosterId        INT IDENTITY(1,1) NOT NULL,
    UserId          INT               NULL,   -- FK to ac_Users
    FirstName       NVARCHAR(50)      NULL,   -- First Name
    LastName        NVARCHAR(50)      NULL,   -- Last Name
    RoleName        NVARCHAR(50)      NULL,   -- Role (PTAM, TBM, RFL, AFL, ...)
    Phone           NVARCHAR(30)      NULL,   -- Phone - Primary Home
    AddressLine1    NVARCHAR(150)     NULL,   -- Primary Home Address - Line 1
    AddressLine2    NVARCHAR(150)     NULL,   -- Primary Home Address - Line 2
    City            NVARCHAR(100)     NULL,   -- Primary Home Address - City
    StateProvince   NVARCHAR(100)     NULL,   -- Primary Home State/Province
    PostalCode      NVARCHAR(20)      NULL,   -- Primary Home Address - Postal Code
    Country         NVARCHAR(100)     NULL,   -- Primary Home Address - Country
    Email           NVARCHAR(255)     NULL,   -- Email
    CONSTRAINT PK_bl_RosterUsers PRIMARY KEY CLUSTERED (RosterId),
    CONSTRAINT FK_bl_RosterUsers_ac_Users FOREIGN KEY (UserId)
        REFERENCES dbo.ac_Users (UserId)
);
GO

CREATE NONCLUSTERED INDEX IX_bl_RosterUsers_UserId
    ON dbo.bl_RosterUsers (UserId);
GO
