-- Dedicated login for the local application. Migrations run separately.
USE master;
IF SUSER_ID(N'BookHavenApp') IS NULL
    CREATE LOGIN BookHavenApp WITH PASSWORD = '$(AppPassword)';
GO
USE [$(SourceDb)];
IF USER_ID(N'BookHavenApp') IS NULL
    CREATE USER BookHavenApp FOR LOGIN BookHavenApp;
ALTER ROLE db_datareader ADD MEMBER BookHavenApp;
ALTER ROLE db_datawriter ADD MEMBER BookHavenApp;
