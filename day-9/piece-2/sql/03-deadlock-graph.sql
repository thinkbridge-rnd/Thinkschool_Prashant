/*
    Read the deadlock graph that the Extended Events session Day9Deadlocks captured.
    Query 1: one readable row per session in the deadlock (who was the victim, what it ran).
    Query 2: the full deadlock graph XML (click it in SSMS / VS Code to open it).
*/
USE master;
GO
SET QUOTED_IDENTIFIER ON;   -- XML methods need it; sqlcmd starts with it OFF
GO

-- Load the ring buffer into a variable FIRST. Shredding the XE DMV directly makes SQL Server
-- ask for a huge memory grant, and on Express the query then waits forever (RESOURCE_SEMAPHORE).
DECLARE @rb XML =
(
    SELECT CAST(t.target_data AS XML)
    FROM sys.dm_xe_session_targets t
    JOIN sys.dm_xe_sessions s ON s.address = t.event_session_address
    WHERE s.name = N'Day9Deadlocks' AND t.target_name = N'ring_buffer'
);

-- Query 1: readable summary, newest deadlock first
SELECT e.x.value('@timestamp', 'datetime2(0)')                       AS utc_time,
       p.x.value('@spid', 'int')                                     AS spid,
       CASE WHEN p.x.value('@id', 'nvarchar(50)')
                 = e.x.value('(data/value/deadlock/victim-list/victimProcess/@id)[1]', 'nvarchar(50)')
            THEN 'VICTIM (rolled back, Msg 1205)' ELSE 'survivor (committed)' END AS outcome,
       p.x.value('@waitresource', 'nvarchar(100)')                   AS waiting_for,
       p.x.value('@lockMode', 'nvarchar(10)')                        AS lock_mode,
       LTRIM(p.x.value('(inputbuf)[1]', 'nvarchar(400)'))            AS what_it_ran
FROM @rb.nodes('RingBufferTarget/event[@name="xml_deadlock_report"]') AS e(x)
CROSS APPLY e.x.nodes('data/value/deadlock/process-list/process') AS p(x)
ORDER BY utc_time DESC, spid;

-- Query 2: the full deadlock graph XML
SELECT e.x.value('@timestamp', 'datetime2(0)') AS utc_time,
       e.x.query('data/value/deadlock')        AS deadlock_graph_xml
FROM @rb.nodes('RingBufferTarget/event[@name="xml_deadlock_report"]') AS e(x)
ORDER BY utc_time DESC;
GO

/*  Alternative: trace flag 1222 writes the same graph, as text, into the SQL Server error log.
        DBCC TRACEON (1222, -1);                     -- on, for the whole server
        -- ... reproduce the deadlock ...
        EXEC sp_readerrorlog 0, 1, N'deadlock';      -- read it
        DBCC TRACEOFF (1222, -1);
*/
