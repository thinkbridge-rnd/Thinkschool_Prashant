-- Day 11 Task 2: the AFTER state: the covering index, exactly as migration AddCoveringAuthorIdIndex
-- creates it. Normally the migration does this when the API starts; use this script only to go back
-- to "after" once 02-before-drop-index.sql has removed it.
-- Run:  sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11Task2 -E -i ..\sql\04-after-create-index.sql
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Quotes_AuthorId_Covering' AND object_id = OBJECT_ID('dbo.Quotes'))
    CREATE INDEX IX_Quotes_AuthorId_Covering
        ON dbo.Quotes (AuthorId)
        INCLUDE (CreatedAt, OwnerId, [Text]);

EXEC sp_helpindex 'dbo.Quotes';
