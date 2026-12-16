/*
    Day 9 Piece 1 - step 0: create the practice database, table and helper.
    Run once, against master:
        sqlcmd -S "localhost\SQLEXPRESS" -E -i sql\00-setup.sql

    Why READ_COMMITTED_SNAPSHOT OFF:
        With RCSI ON, READ COMMITTED reads the last committed row version instead of
        waiting on locks. That still prevents dirty reads, but you would not SEE the
        blocking. We want the classic, lock-based behaviour of every level, so RCSI is OFF.
*/
IF DB_ID(N'IsolationDay9') IS NULL
BEGIN
    CREATE DATABASE IsolationDay9;
    PRINT 'Created database IsolationDay9.';
END
ELSE
    PRINT 'Database IsolationDay9 already exists.';
GO

ALTER DATABASE IsolationDay9 SET READ_COMMITTED_SNAPSHOT OFF WITH ROLLBACK IMMEDIATE;
ALTER DATABASE IsolationDay9 SET ALLOW_SNAPSHOT_ISOLATION OFF;
-- SQL Server Express creates databases with AUTO_CLOSE ON: the database shuts down
-- when the last connection leaves and must start up again on the next login, which
-- makes logins slow (seconds) and can make them time out. We open many short sessions.
ALTER DATABASE IsolationDay9 SET AUTO_CLOSE OFF;
GO

USE IsolationDay9;
GO

DROP TABLE IF EXISTS dbo.Accounts;
CREATE TABLE dbo.Accounts
(
    Id      INT            NOT NULL CONSTRAINT PK_Accounts PRIMARY KEY CLUSTERED,
    Owner   NVARCHAR(50)   NOT NULL,
    Branch  NVARCHAR(20)   NOT NULL,
    Balance DECIMAL(10, 2) NOT NULL
);

-- The phantom-read query filters on Branch. With this index, SERIALIZABLE takes
-- key-range locks on just the 'Pune' range instead of locking the whole table.
CREATE NONCLUSTERED INDEX IX_Accounts_Branch ON dbo.Accounts (Branch);
GO

-- Prints one timestamped line immediately (WITH NOWAIT), so the two sessions'
-- output can be merged into one timeline. (Not "[time]": the ODBC sqlcmd strips a
-- leading [...] from messages because it looks like a driver prefix.)
CREATE OR ALTER PROCEDURE dbo.Say @msg NVARCHAR(400)
AS
BEGIN
    DECLARE @line NVARCHAR(500) = CONCAT(FORMAT(SYSDATETIME(), N'HH:mm:ss.ffffff'), N' | ', @msg);
    RAISERROR(N'%s', 0, 1, @line) WITH NOWAIT;
END
GO

-- Start barrier. Two sessions never connect at exactly the same moment (a cold
-- sqlcmd login can take seconds), so each script first says "I'm here" and waits
-- for its partner. After that, the WAITFOR delays line the two timelines up.
-- 01-reset.sql empties this table before each demo.
DROP TABLE IF EXISTS dbo.Ready;
CREATE TABLE dbo.Ready (Session NCHAR(1) NOT NULL PRIMARY KEY);
GO
CREATE OR ALTER PROCEDURE dbo.WaitForPartner @me NCHAR(1), @partner NCHAR(1)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @until DATETIME2 = DATEADD(SECOND, 60, SYSDATETIME());
    INSERT INTO dbo.Ready (Session) VALUES (@me);
    WHILE NOT EXISTS (SELECT 1 FROM dbo.Ready WHERE Session = @partner)
    BEGIN
        IF SYSDATETIME() > @until
        BEGIN
            DECLARE @err NVARCHAR(200) = CONCAT(N'Session ', @me, N' gave up: Session ', @partner,
                N' did not start within 60 s. Run 01-reset.sql and start both again.');
            THROW 50001, @err, 1;              -- THROW (unlike RAISERROR) stops the calling script
        END
        WAITFOR DELAY '00:00:00.050';
    END
END
GO

SELECT name, is_read_committed_snapshot_on, snapshot_isolation_state_desc
FROM sys.databases
WHERE name = N'IsolationDay9';
GO
