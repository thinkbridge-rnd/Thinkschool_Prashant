/*
    FIX - Session A. Same transfer as before: 100 from account 1 to account 2.
    Rule: always lock accounts in Id order (lowest Id first).
    Start this, then 05-fix-session-B.sql within 5 seconds in another tab/window.
*/
USE DeadlockDay9;
GO
BEGIN TRAN;
    UPDATE dbo.Accounts SET Balance = Balance - 100 WHERE Id = 1;   -- lower Id first
    WAITFOR DELAY '00:00:05';
    UPDATE dbo.Accounts SET Balance = Balance + 100 WHERE Id = 2;   -- then higher Id
COMMIT;
PRINT 'Session A committed';
