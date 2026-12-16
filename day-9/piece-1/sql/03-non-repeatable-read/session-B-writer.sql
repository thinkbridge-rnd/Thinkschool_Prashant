/*
    NON-REPEATABLE READ - Session B (writer). Run 01-reset.sql, then start A and B in two windows, any order.
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\03-non-repeatable-read\session-B-writer.sql

    B changes a row that A has already read, and COMMITS. If A's level holds
    its shared lock until the end of the transaction, B has to wait.
*/

USE IsolationDay9;
GO

-- Give Session A time to perform its first read
WAITFOR DELAY '00:00:03';

BEGIN TRANSACTION;

UPDATE dbo.Accounts
SET Balance = 1500
WHERE Id = 1;

COMMIT;
GO

SELECT *
FROM dbo.Accounts
WHERE Id = 1;
GO
