-- Run against a quiescent source and a fresh restore on the same instance.
USE [$(SourceDb)];
SET NOCOUNT ON;
IF DB_ID(N'$(TargetDb)') IS NULL OR DB_ID(N'$(TargetDb)') = DB_ID()
    THROW 51004, 'Select a separate restored database.', 1;
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo')) <>
   (SELECT COUNT(*) FROM [$(TargetDb)].sys.tables WHERE schema_id = SCHEMA_ID('dbo'))
    THROW 51005, 'Different number of tables.', 1;

-- All BookHaven tables have primary keys. Compare complete rows in both directions.
DECLARE @sql nvarchar(max) = N'';
SELECT @sql += N'IF EXISTS (SELECT * FROM dbo.' + QUOTENAME(name) +
    N' EXCEPT SELECT * FROM [$(TargetDb)].dbo.' + QUOTENAME(name) +
    N') OR EXISTS (SELECT * FROM [$(TargetDb)].dbo.' + QUOTENAME(name) +
    N' EXCEPT SELECT * FROM dbo.' + QUOTENAME(name) +
    N') THROW 51006, ''Data differs in ' + REPLACE(name, '''', '''''') + N''', 1;'
FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo');
EXEC sys.sp_executesql @sql;
SELECT COUNT(*) AS MatchingTables FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo');
