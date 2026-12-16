/*
    DIRTY READ - Session B (writer). Run 01-reset.sql, then start A and B in two windows, any order.
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\02-dirty-read\session-B-writer.sql

    B changes a row, holds the change for 6 s without committing, then ROLLS BACK.
    Anyone who read 500 read data that never officially existed.
*/

--Read UnCommitted
-- USE IsolationDay9;
-- GO

-- BEGIN TRANSACTION;

-- -- Change Balance from 1000 to 500
-- UPDATE dbo.Accounts
-- SET Balance = 500
-- WHERE Id = 1;

-- -- Hold the uncommitted change for 10 seconds
-- WAITFOR DELAY '00:00:10';

-- -- Cancel the update
-- ROLLBACK;
-- GO

-- -- Verify the original balance
-- SELECT *
-- FROM dbo.Accounts
-- WHERE Id = 1;
-- GO


-- For Read Committed
USE IsolationDay9;
GO

BEGIN TRANSACTION;

UPDATE dbo.Accounts
SET Balance = 500
WHERE Id = 1;

WAITFOR DELAY '00:00:10';

ROLLBACK;
GO