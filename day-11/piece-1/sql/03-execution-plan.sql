/*
    Day 11: look at the execution plans of the SQL the API sends.

        In SSMS / VS Code (mssql): open this file, connect to QuotesDay11, turn on
        "Include Actual Execution Plan" (Ctrl+M in SSMS), run it, then open the Execution Plan tab.

        From the command line (the plan comes back as XML in the result):
        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -l 60 -y 0 -i sql\03-execution-plan.sql

    Run it twice: once after sql/02-drop-index.sql (no index) and once after sql/04-add-index.sql (index).
    The statements below are copied from the API log (EF Core's "Executed DbCommand" lines), so they are
    exactly what the endpoints send.

    What to look at:
        Messages tab  -> "logical reads" (pages read; less is better) and "CPU time / elapsed time"
        Plan          -> NO index: Clustered Index Scan (reads the whole table) + Sort,
                         and a green "Missing Index" hint at the top of the plan.
                         WITH index: Index Seek on IX_Quotes_AuthorId_CreatedAt + Top, no Sort.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

-- Plans are cached. Start each run cold for this database so the numbers are comparable.
DECLARE @db int = DB_ID();
DBCC FLUSHPROCINDB(@db) WITH NO_INFOMSGS;

SET STATISTICS IO ON;
SET STATISTICS TIME ON;
SET STATISTICS XML ON;   -- returns the ACTUAL plan of each statement as an XML result

/* 1. SLOW endpoint: this statement runs ONCE PER AUTHOR (100 times for one HTTP request).
      Author 1 shown here. */
EXEC sp_executesql
    N'SELECT TOP(@p) [q].[Text]
FROM [Quotes] AS [q]
WHERE [q].[IsDeleted] = CAST(0 AS bit) AND [q].[AuthorId] = @author_Id
ORDER BY [q].[CreatedAt] DESC',
    N'@p int, @author_Id int',
    @p = 3, @author_Id = 1;

/* 2. FAST endpoint: ONE statement for all authors. */
SELECT [a].[Id], [a].[Name], [q1].[Text], [q1].[Id]
FROM [Authors] AS [a]
LEFT JOIN (
    SELECT [q0].[Text], [q0].[Id], [q0].[AuthorId], [q0].[CreatedAt]
    FROM (
        SELECT [q].[Text], [q].[Id], [q].[AuthorId], ROW_NUMBER() OVER(PARTITION BY [q].[AuthorId] ORDER BY [q].[CreatedAt] DESC) AS [row], [q].[CreatedAt]
        FROM [Quotes] AS [q]
        WHERE [q].[IsDeleted] = CAST(0 AS bit)
    ) AS [q0]
    WHERE [q0].[row] <= 3
) AS [q1] ON [a].[Id] = [q1].[AuthorId]
ORDER BY [a].[Id], [q1].[AuthorId], [q1].[CreatedAt] DESC;

SET STATISTICS XML OFF;
SET STATISTICS TIME OFF;
SET STATISTICS IO OFF;

/* 3. SQL Server's own "missing index" suggestions for this database (filled while queries run).
      Empty after sql/04-add-index.sql, because nothing is missing any more. */
SELECT
    d.statement                AS TableName,
    d.equality_columns         AS EqualityColumns,
    d.inequality_columns       AS InequalityColumns,
    d.included_columns         AS IncludedColumns,
    s.user_seeks               AS TimesItWouldHaveBeenUsed,
    CAST(s.avg_user_impact AS decimal(5, 1)) AS EstimatedImprovementPercent
FROM sys.dm_db_missing_index_details AS d
JOIN sys.dm_db_missing_index_groups AS g       ON g.index_handle = d.index_handle
JOIN sys.dm_db_missing_index_group_stats AS s  ON s.group_handle = g.index_group_handle
WHERE d.database_id = DB_ID();
