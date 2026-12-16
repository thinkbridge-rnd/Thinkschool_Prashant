/*
    DIRTY READ - Session A (reader).
    Run 01-reset.sql, then start A and B in two windows, in any order (they wait for each other).
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\02-dirty-read\session-A-reader.sql
    Plain T-SQL: also runs in VS Code / SSMS (no SQLCMD mode needed).
    Change the level on the <<ISO>> line to READ COMMITTED / REPEATABLE READ / SERIALIZABLE to see it prevented.

    Timeline
        t=0  B: BEGIN TRAN; UPDATE Id=1 1000 -> 500 (NOT committed, X lock held)
        t=2  A: SELECT Balance of Id=1      <- dirty read happens here, or A waits
        t=6  B: ROLLBACK (the 500 never existed)
*/


-- READ UNCOMMITTED

-- USE IsolationDay9;
-- GO

-- -- Change this level to test prevention
-- SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
-- GO

-- -- Read Account A
-- SELECT *
-- FROM dbo.Accounts
-- WHERE Id = 1;
-- GO


-- For Read Committed

USE IsolationDay9;
GO

SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
GO

SELECT *
FROM dbo.Accounts
WHERE Id = 1;
GO
