# Day 9 Piece 2: Reproduce and resolve a deadlock

> Force a classic two-resource deadlock across two sessions, capture the deadlock graph (Extended Events or trace flag 1222), then fix it by consistent lock ordering.

**Exercise:** paste the repro scripts, the deadlock graph (or victim message), and the fix with one line on why it works.

## The idea in 30 seconds

- A **deadlock** is two sessions waiting for each other in a circle: A holds row 1 and wants row 2, while B holds row 2 and wants row 1. Neither can ever continue.
- SQL Server's **deadlock monitor** finds the circle (it checks about every 5 s). It picks one session as the **victim**, rolls its transaction back with **Msg 1205**, and lets the other one finish.
- Every deadlock is written as an XML **deadlock graph**. It shows who was involved, which locks they held, which locks they wanted, and who was killed. We capture it with an **Extended Events** session; trace flag 1222 is the older alternative.
- **The fix: consistent lock ordering.** If every transaction locks rows in the same order (here, lowest `Id` first), the second session just *waits* behind the first. A circle can't form, so there's no deadlock.

## Files (all in [sql/](sql/))

| File | What | Why |
|---|---|---|
| [00-setup.sql](sql/00-setup.sql) | Creates `DeadlockDay9`, table `Accounts` with 2 rows (Id 1 and 2, 1000 each), and the XE session `Day9Deadlocks` (event `xml_deadlock_report`, target `ring_buffer`) | Two rows are the two resources. The XE session records every deadlock graph in memory. Re-run it to reset the rows. |
| [01-deadlock-session-A.sql](sql/01-deadlock-session-A.sql) | A: transfer 1 → 2. Locks **row 1, then row 2** | One half of the circle |
| [02-deadlock-session-B.sql](sql/02-deadlock-session-B.sql) | B: transfer 2 → 1. Locks **row 2, then row 1** | The **opposite order**: this is the bug |
| [03-deadlock-graph.sql](sql/03-deadlock-graph.sql) | Reads the graph from the XE ring buffer: a readable summary plus the full XML. The trace flag 1222 alternative is in a comment at the bottom. | The evidence |
| [04-fix-session-A.sql](sql/04-fix-session-A.sql) | A: same transfer, row 1 then row 2 (unchanged) | |
| [05-fix-session-B.sql](sql/05-fix-session-B.sql) | B: same transfer, but now **row 1 then row 2** | **The fix**: same order as A |

The `WAITFOR DELAY '00:00:05'` between the two UPDATEs makes sure both sessions take their first lock before either asks for the second. Without it, the timing would decide whether a deadlock happens.

## Steps to run

Use **two query tabs in VS Code (or SSMS)**, or two PowerShell windows with `sqlcmd`. No SQLCMD mode is needed.

1. **Setup** (once, and again before each try to reset the rows): run `sql/00-setup.sql`.
   ```powershell
   sqlcmd -S "localhost\SQLEXPRESS" -E -i day-9\piece-2\sql\00-setup.sql
   ```
2. **Deadlock:** run `01-deadlock-session-A.sql` in tab 1. **Within 5 seconds**, run `02-deadlock-session-B.sql` in tab 2.
   ```powershell
   sqlcmd -S "localhost\SQLEXPRESS" -E -i day-9\piece-2\sql\01-deadlock-session-A.sql   # window 1
   sqlcmd -S "localhost\SQLEXPRESS" -E -i day-9\piece-2\sql\02-deadlock-session-B.sql   # window 2
   ```
   After about 5–10 s, one tab says `Session ... committed` and the other gets **Msg 1205**.
3. **Graph:** run `03-deadlock-graph.sql`. Query 1 is the readable summary. Click the XML in query 2 to see the full graph.
4. **Fix:** run `00-setup.sql` again, then `04-fix-session-A.sql` in tab 1 and, within 5 s, `05-fix-session-B.sql` in tab 2. Both commit and there's no 1205. The second one just waits about 5 s for the first.
5. **Optional cleanup:**
   ```sql
   ALTER EVENT SESSION Day9Deadlocks ON SERVER STATE = STOP;
   DROP EVENT SESSION Day9Deadlocks ON SERVER;
   DROP DATABASE DeadlockDay9;
   ```

## What happened (my run, local SQL Server 2022 Express)

**Victim message** (Session B):
```
Msg 1205, Level 13, State 51, Line 4
Transaction (Process ID 61) was deadlocked on lock resources with another process
and has been chosen as the deadlock victim. Rerun the transaction.
```
Session A printed `Session A committed`.

**Deadlock graph** (from `03-deadlock-graph.sql`, query 1 summary):

| spid | outcome | waiting_for | lock_mode | what it ran |
|---|---|---|---|---|
| 61 (B) | **VICTIM** (rolled back, Msg 1205) | `KEY: 11:72057594045726720 (8194443284a0)` = row Id 1 | X | `UPDATE … WHERE Id = 2` … `UPDATE … WHERE Id = 1` |
| 62 (A) | survivor (committed) | `KEY: 11:72057594045726720 (61a06abd401c)` = row Id 2 | X | `UPDATE … WHERE Id = 1` … `UPDATE … WHERE Id = 2` |

The `resource-list` from the XML (trimmed) shows the circle: each key lock is **owned** by one process and **waited on** by the other.
```xml
<deadlock>
  <victim-list><victimProcess id="process174d5423c28"/></victim-list>        <!-- spid 61 = B -->
  <resource-list>
    <keylock objectname="DeadlockDay9.dbo.Accounts" indexname="PK__Accounts__..." mode="X">
      <owner-list><owner id="process174d57d7088" mode="X"/></owner-list>      <!-- A owns row 1 -->
      <waiter-list><waiter id="process174d5423c28" mode="X" requestType="wait"/></waiter-list>  <!-- B wants it -->
    </keylock>
    <keylock objectname="DeadlockDay9.dbo.Accounts" indexname="PK__Accounts__..." mode="X">
      <owner-list><owner id="process174d5423c28" mode="X"/></owner-list>      <!-- B owns row 2 -->
      <waiter-list><waiter id="process174d57d7088" mode="X" requestType="wait"/></waiter-list>  <!-- A wants it -->
    </keylock>
  </resource-list>
</deadlock>
```

## The fix

Only Session B changes. It does the same transfer, but takes its locks in the same order as A:

```sql
-- BEFORE (02-deadlock-session-B.sql): row 2 first, then row 1  -> opposite to A -> deadlock
UPDATE dbo.Accounts SET Balance = Balance - 100 WHERE Id = 2;
WAITFOR DELAY '00:00:05';
UPDATE dbo.Accounts SET Balance = Balance + 100 WHERE Id = 1;

-- AFTER (05-fix-session-B.sql): row 1 first, then row 2  -> same order as A -> no deadlock
UPDATE dbo.Accounts SET Balance = Balance + 100 WHERE Id = 1;
WAITFOR DELAY '00:00:05';
UPDATE dbo.Accounts SET Balance = Balance - 100 WHERE Id = 2;
```

**Why it works, in one line:** when both transactions lock rows in the same order (lowest `Id` first), whoever gets row 1 first also gets row 2, and the other session only waits in a line behind it, so a circle of waits can never form.

Result of the fix run: `Session A committed`, `Session B committed`, no Msg 1205, and the balances end at 1000 / 1000 (the two opposite transfers cancel out).

## Notes

- **Extended Events vs trace flag 1222.** Both capture the same graph. XE is the modern way: it's per-session, can be filtered, and returns XML you can query. TF 1222 writes text into the error log for the whole server. The built-in `system_health` XE session also records deadlocks by default.
- **The graph script loads the ring buffer into an `XML` variable first.** Querying the XE DMV and shredding it in one statement made SQL Server ask for a huge memory grant. On Express the query then waited forever on `RESOURCE_SEMAPHORE`.
- **In a real app** you'd also keep transactions short (no waits or API calls inside them) and retry on error 1205. But the fix this piece asks for is consistent ordering.
