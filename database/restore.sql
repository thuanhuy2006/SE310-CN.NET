-- SQL Server 2022, single data and log file as created by EF.
-- sqlcmd variables: SourceDb (logical file prefix), TargetDb, BackupPath
USE master;
SET NOCOUNT ON;
IF DB_ID(N'$(TargetDb)') IS NOT NULL
    THROW 51002, 'Target exists. Choose a different database name.', 1;
DECLARE @data nvarchar(4000) = CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultDataPath')) + N'$(TargetDb).mdf';
DECLARE @log nvarchar(4000) = CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultLogPath')) + N'$(TargetDb)_log.ldf';
RESTORE VERIFYONLY FROM DISK = N'$(BackupPath)' WITH CHECKSUM;
RESTORE DATABASE [$(TargetDb)] FROM DISK = N'$(BackupPath)'
    WITH CHECKSUM, RECOVERY,
    MOVE N'$(SourceDb)' TO @data,
    MOVE N'$(SourceDb)_log' TO @log;
DBCC CHECKDB (N'$(TargetDb)') WITH NO_INFOMSGS, ALL_ERRORMSGS;
