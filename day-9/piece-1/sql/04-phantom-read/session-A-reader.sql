/*
    PHANTOM READ - Session A (reader). Run 01-reset.sql, then start A and B in two windows, any order.
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\04-phantom-read\session-A-reader.sql
    Plain T-SQL: also runs in VS Code / SSMS (no SQLCMD mode needed).
    Change the level on the <<ISO>> line to SERIALIZABLE to see it prevented.

    Timeline
        t=0  A: BEGIN TRAN; "accounts in Pune"  -> 3 rows (1,2,6)
        t=2  B: INSERT a NEW Pune account Id=7 (autocommit)   <- succeeds, or waits for A
        t=5  A: same query, same transaction    -> 4 rows = phantom row 7 appeared
        t=5  A: COMMIT

    Note the difference from a non-repeatable read: no row A already read changed.
    A NEW row appeared that matches A's WHERE clause.
*/

USE IsolationDay9;
GO

SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
GO

BEGIN TRANSACTION;

-- First read
SELECT *
FROM dbo.Accounts
WHERE Balance >= 1000;

-- -- Wait for Session B to insert a record
WAITFOR DELAY '00:00:10';

-- -- Second read
SELECT *
FROM dbo.Accounts
WHERE Balance >= 1000;

COMMIT;
GO
