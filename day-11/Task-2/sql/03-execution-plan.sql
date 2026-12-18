-- Day 11 Task 2: execution plans, before and after.
-- Part 1 = the BEFORE query: what the slow endpoint sends once PER AUTHOR (N+1).
-- Part 2 = the AFTER query: what the fast endpoint sends ONCE for all authors (count = 25 here).
-- Both statements are copied from EF Core's log.
--
-- SSMS / VS Code: turn on "Include Actual Execution Plan" (Ctrl+M in SSMS) and run.
-- sqlcmd (prints logical reads, times and the plan XML):
--   sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11Task2 -E -y 0 -i ..\sql\03-execution-plan.sql
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

SET STATISTICS IO ON;
SET STATISTICS TIME ON;
SET STATISTICS XML ON;

-- Part 1 (BEFORE): one author's quotes. Runs 1 + N times per request.
EXEC sp_executesql
    N'SELECT [q].[Id], [q].[AuthorId], [q].[CreatedAt], [q].[OwnerId], [q].[Text]
FROM [Quotes] AS [q]
WHERE [q].[AuthorId] = @author_Id',
    N'@author_Id int', @author_Id = 50;

-- Part 2 (AFTER): all quotes of the first 25 authors in ONE statement (exactly as EF Core logs it).
EXEC sp_executesql
    N'SELECT [a0].[Name], [a0].[Id], [q0].[Id], [q0].[Name], [q0].[Text], [q0].[CreatedAt], [q0].[OwnerId]
FROM (
    SELECT TOP(@p) [a].[Name], [a].[Id]
    FROM [Authors] AS [a]
    ORDER BY [a].[Name]
) AS [a0]
OUTER APPLY (
    SELECT [q].[Id], [a0].[Name], [q].[Text], [q].[CreatedAt], [q].[OwnerId]
    FROM [Quotes] AS [q]
    WHERE [a0].[Id] = [q].[AuthorId]
) AS [q0]
ORDER BY [a0].[Name], [a0].[Id]',
    N'@p int', @p = 25;

SET STATISTICS XML OFF;
SET STATISTICS TIME OFF;
SET STATISTICS IO OFF;

EXEC sp_helpindex 'dbo.Quotes';
