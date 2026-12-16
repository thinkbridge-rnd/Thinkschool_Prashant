/*
    Day 9 Piece 2 - step 0: database, 2 rows, and an Extended Events session that captures deadlocks.
    Re-run it any time to reset the rows (the XE session is kept if it already exists).
        sqlcmd -S "localhost\SQLEXPRESS" -E -i day-9\piece-2\sql\00-setup.sql
*/
USE master;
GO
IF DB_ID(N'DeadlockDay9') IS NULL
    CREATE DATABASE DeadlockDay9;
GO
ALTER DATABASE DeadlockDay9 SET AUTO_CLOSE OFF;   -- Express turns this on; it makes logins slow
GO

USE DeadlockDay9;
GO
DROP TABLE IF EXISTS dbo.Accounts;
CREATE TABLE dbo.Accounts
(
    Id      INT            NOT NULL PRIMARY KEY,
    Owner   NVARCHAR(50)   NOT NULL,
    Balance DECIMAL(10, 2) NOT NULL
);
INSERT INTO dbo.Accounts (Id, Owner, Balance) VALUES (1, N'Asha', 1000.00), (2, N'Ravi', 1000.00);
GO

-- Extended Events: record every deadlock graph (xml_deadlock_report) in memory.
IF NOT EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name = N'Day9Deadlocks')
    CREATE EVENT SESSION Day9Deadlocks ON SERVER
        ADD EVENT sqlserver.xml_deadlock_report
        ADD TARGET package0.ring_buffer
        WITH (STARTUP_STATE = OFF);
GO
IF NOT EXISTS (SELECT 1 FROM sys.dm_xe_sessions WHERE name = N'Day9Deadlocks')
    ALTER EVENT SESSION Day9Deadlocks ON SERVER STATE = START;
GO

SELECT Id, Owner, Balance FROM dbo.Accounts;
PRINT 'Setup done: 2 rows, XE session Day9Deadlocks is running.';
GO
