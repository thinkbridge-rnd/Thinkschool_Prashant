/*
    Day 9 Piece 1 - step 1: put the 6 known rows back.
    Run before EVERY two-session demo (it also resets the start barrier):
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\01-reset.sql
*/
SET NOCOUNT ON;

DELETE FROM dbo.Ready;      -- start barrier: neither session is "here" yet
DELETE FROM dbo.Accounts;

INSERT INTO dbo.Accounts (Id, Owner, Branch, Balance) VALUES
    (1, N'Asha',  N'Pune',   1000.00),
    (2, N'Ravi',  N'Pune',   1500.00),
    (3, N'Meera', N'Mumbai', 2000.00),
    (4, N'John',  N'Mumbai',  800.00),
    (5, N'Sara',  N'Delhi',  1200.00),
    (6, N'Kiran', N'Pune',    700.00);

SELECT Id, Owner, Branch, Balance FROM dbo.Accounts ORDER BY Id;
