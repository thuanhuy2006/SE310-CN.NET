-- sqlcmd variables: SourceDb, BackupPath (server-side, unique per backup)
USE master;
SET NOCOUNT ON;
IF DB_ID(N'$(SourceDb)') IS NULL OR DB_ID(N'$(SourceDb)') <= 4
    THROW 51000, 'Expected a user database.', 1;
IF EXISTS (SELECT 1 FROM sys.dm_os_file_exists(N'$(BackupPath)') WHERE file_exists = 1)
    THROW 51001, 'Backup file already exists.', 1;
-- EngineEdition 4 = Express (includes LocalDB): COMPRESSION is not supported, back up without it.
IF CAST(SERVERPROPERTY('EngineEdition') AS int) = 4
    BACKUP DATABASE [$(SourceDb)] TO DISK = N'$(BackupPath)'
        WITH COPY_ONLY, CHECKSUM, STATS = 25;
ELSE
    BACKUP DATABASE [$(SourceDb)] TO DISK = N'$(BackupPath)'
        WITH COPY_ONLY, CHECKSUM, COMPRESSION, STATS = 25;
RESTORE VERIFYONLY FROM DISK = N'$(BackupPath)' WITH CHECKSUM;
