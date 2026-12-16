/*
    DEADLOCK - Session A. Transfer 100 from account 1 to account 2.
    Locks row 1 FIRST, then row 2.
    Start this, then start 02-deadlock-session-B.sql within 5 seconds in another tab/window.
*/
USE DeadlockDay9;
GO
BEGIN TRAN;
    UPDATE dbo.Accounts SET Balance = Balance - 100 WHERE Id = 1;   -- A holds X lock on row 1
    WAITFOR DELAY '00:00:05';                                       -- give B time to lock row 2
    UPDATE dbo.Accounts SET Balance = Balance + 100 WHERE Id = 2;   -- A waits for row 2 (B has it)
COMMIT;
PRINT 'Session A committed';
