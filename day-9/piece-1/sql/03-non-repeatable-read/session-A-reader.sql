/*
    NON-REPEATABLE READ - Session A (reader). Run 01-reset.sql, then start A and B in two windows, any order.
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\03-non-repeatable-read\session-A-reader.sql
    Plain T-SQL: also runs in VS Code / SSMS (no SQLCMD mode needed).
    Change the level on the <<ISO>> line to REPEATABLE READ / SERIALIZABLE to see it prevented.

    Timeline
        t=0  A: BEGIN TRAN; read #1 of Id=1          -> 1000
        t=2  B: UPDATE Id=1 SET Balance = 2000 (autocommit)   <- succeeds, or waits for A
        t=5  A: read #2 of Id=1, same transaction    -> 2000 = non-repeatable read
        t=5  A: COMMIT
*/

USE IsolationDay9;
GO

SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
GO

BEGIN TRANSACTION;

-- First read
SELECT Balance
FROM dbo.Accounts
WHERE Id = 1;

-- Wait for Session B to update the record
WAITFOR DELAY '00:00:10';

-- Second read
SELECT Balance
FROM dbo.Accounts
WHERE Id = 1;

COMMIT;
GO

