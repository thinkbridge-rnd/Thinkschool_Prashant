/*
    PHANTOM READ - Session B (writer). Run 01-reset.sql, then start A and B in two windows, any order.
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\04-phantom-read\session-B-writer.sql

    B INSERTs a brand-new row that matches A's WHERE Branch = 'Pune'.
    Row locks cannot stop this (the row did not exist when A read). Only a
    key-RANGE lock (SERIALIZABLE) on 'Pune' makes B wait.
*/

USE IsolationDay9;
GO

-- Wait for Session A to perform its first read
WAITFOR DELAY '00:00:03';

BEGIN TRANSACTION;

-- Insert a matching record
INSERT INTO dbo.Accounts
(Id, Name, Balance)
VALUES
(3, 'Account C', 1500);

COMMIT;
GO

SELECT *
FROM dbo.Accounts
ORDER BY Id;
GO
