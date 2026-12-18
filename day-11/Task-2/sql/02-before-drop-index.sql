-- Day 11 Task 2: the BEFORE state, as in Task 1: no index on Quotes.AuthorId, only PK_Quotes.
-- Drops both the old FK index and the new covering one, so it works before and after the migration.
-- Run:  sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11Task2 -E -i ..\sql\02-before-drop-index.sql
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

DROP INDEX IF EXISTS IX_Quotes_AuthorId ON dbo.Quotes;
DROP INDEX IF EXISTS IX_Quotes_AuthorId_Covering ON dbo.Quotes;

EXEC sp_helpindex 'dbo.Quotes';
