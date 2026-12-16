# Day 9 Piece 1: Isolation levels + the read anomalies

> Open two sessions and reproduce a dirty read, a non-repeatable read, and a phantom read, then show which isolation level prevents each (READ UNCOMMITTED → SERIALIZABLE).

**Exercise:** paste the two-session scripts for each anomaly and a short table: anomaly → lowest isolation level that prevents it.

## The answer

Measured on local SQL Server 2022 Express, with `READ_COMMITTED_SNAPSHOT OFF`. Every anomaly was run at every level ([results/summary.md](results/summary.md)):

| Anomaly | READ UNCOMMITTED | READ COMMITTED | REPEATABLE READ | SERIALIZABLE | **Lowest level that prevents it** |
|---|---|---|---|---|---|
| Dirty read | HAPPENED | prevented | prevented | prevented | **READ COMMITTED** |
| Non-repeatable read | HAPPENED | HAPPENED | prevented | prevented | **REPEATABLE READ** |
| Phantom read | HAPPENED | HAPPENED | HAPPENED | prevented | **SERIALIZABLE** |

Each level prevents one more anomaly than the level below it, and costs more blocking.

---

## 1. Theory

### 1.1 Transaction

A **transaction** is a group of statements that succeed or fail as one unit: `BEGIN TRAN … COMMIT` (keep everything) or `ROLLBACK` (undo everything). Transactions have the **ACID** properties:

| Letter | Meaning | In one line |
|---|---|---|
| **A**tomicity | All or nothing | A transfer debits *and* credits, or neither |
| **C**onsistency | Rules hold before and after | Constraints, FKs and checks are never left broken |
| **I**solation | Concurrent transactions don't see each other's half-done work | **This piece** |
| **D**urability | Once committed, it survives a crash | Written to the transaction log |

Perfect isolation means every transaction behaves as if it ran **alone, one after another** (serially). That is safe but slow, because everyone waits. So SQL lets you pick an **isolation level**: how much of other transactions' work you are allowed to see, in exchange for less waiting.

### 1.2 The three read anomalies

All three happen to **Session A, the reader**, because **Session B, the writer**, changes data while A is working.

| Anomaly | What A sees | Example in this piece |
|---|---|---|
| **Dirty read** | A reads a change B **has not committed**. B then rolls back, so A has used data that never existed. | B sets Asha's balance to 500 and rolls back. A has already read 500. |
| **Non-repeatable read** | A reads the **same row** twice in one transaction and gets **different values**, because B updated and committed in between. | A reads 1000, B commits 2000, A reads 2000. |
| **Phantom read** | A runs the **same query** twice in one transaction and gets **a different set of rows**, because B inserted (or deleted) a row that matches A's `WHERE`. | "Pune accounts" returns 3 rows, B inserts a Pune account, then it returns 4. |

**Non-repeatable vs phantom.** In a non-repeatable read, a row A *already read* **changed**. In a phantom read, **a new row appeared** that A never read, so A could not have locked it. That is why stopping phantoms needs a different lock (a *range* lock), not just a row lock.

### 1.3 The four ANSI isolation levels

| Level | Dirty read | Non-repeatable read | Phantom read |
|---|---|---|---|
| READ UNCOMMITTED | possible | possible | possible |
| READ COMMITTED (SQL Server default) | **prevented** | possible | possible |
| REPEATABLE READ | prevented | **prevented** | possible |
| SERIALIZABLE | prevented | prevented | **prevented** |

### 1.4 How SQL Server enforces each level with locks

With `READ_COMMITTED_SNAPSHOT OFF` (the classic, lock-based mode used here), a **writer** always takes an **exclusive (X) lock** on each row it changes and holds it **until COMMIT/ROLLBACK**. The levels differ only in the **shared (S) locks the reader** takes:

| Level | Reader's shared locks | Consequence |
|---|---|---|
| READ UNCOMMITTED | **None.** It does not even respect X locks (same as the `NOLOCK` hint). | Never waits, so it can read uncommitted data → **dirty read** |
| READ COMMITTED | S lock on each row **while reading it**, released immediately after | Must wait for B's X lock → no dirty read. But the lock is gone after the read, so B can change the row before A reads it again → **non-repeatable read** |
| REPEATABLE READ | S lock on every row read, **held until the end of the transaction** | B cannot update a row A has read until A commits → no non-repeatable read. But only *existing* rows are locked, so B can insert a new matching row → **phantom** |
| SERIALIZABLE | S locks held to the end **plus key-range locks** (`RangeS-S`) on the range the `WHERE` covered | B cannot insert into the range `Branch = 'Pune'` until A commits → no phantom |

**Lock compatibility** (requested lock vs lock already held by another session):

| | S held | X held |
|---|---|---|
| **S requested** | OK | **wait** |
| **X requested** | **wait** | **wait** |

The price of a higher level is this **wait**. You can see it in the results: the "waited ~4000 ms" and "waited ~3000 ms" lines are the cost of the protection. A higher level also means more locks held for longer, which brings more blocking and more deadlock risk.

### 1.5 Why `READ_COMMITTED_SNAPSHOT` is OFF here

SQL Server has a second way to implement READ COMMITTED: **RCSI** (Read Committed Snapshot Isolation). With RCSI ON, a reader does not wait on B's X lock. It reads the **last committed version** of the row from the version store in `tempdb`. That still prevents dirty reads, but without blocking, so you could not *see* the mechanism. Azure SQL Database has RCSI ON by default, and so did `QuotesApi` on Days 5/7 on this machine. [sql/00-setup.sql](sql/00-setup.sql) switches it **OFF** for `IsolationDay9` so that all four levels behave in the classic, lock-based way described above.

---

## 2. What was built and why

```
day-9/piece-1/
├── sql/
│   ├── 00-setup.sql                    create DB, table, index, 2 helper procs (run once)
│   ├── 01-reset.sql                    put the 6 known rows back (run before every demo)
│   ├── 02-dirty-read/                  session-A-reader.sql + session-B-writer.sql
│   ├── 03-non-repeatable-read/         session-A-reader.sql + session-B-writer.sql
│   ├── 04-phantom-read/                session-A-reader.sql + session-B-writer.sql
│   └── 99-cleanup.sql                  drop the database (optional)
├── scripts/run-all.ps1                 runs all 3 anomalies x 4 levels, saves timelines + summary
└── results/                            12 merged two-session timelines + summary.md
```

| Piece | What | Why |
|---|---|---|
| Database `IsolationDay9` | A separate practice database | The demos delete and insert rows. Other days' data is not touched. |
| `READ_COMMITTED_SNAPSHOT OFF` | Classic lock-based READ COMMITTED | So the blocking that prevents each anomaly is visible (see 1.5) |
| `AUTO_CLOSE OFF` | Keep the DB open between connections | SQL Express turns AUTO_CLOSE on by default. The DB then shuts down after every session and logins take seconds or time out. A run hung because of this. |
| `dbo.Accounts (Id PK, Owner, Branch, Balance)` + 6 rows | A tiny bank table: Pune has Ids 1, 2, 6 | Small enough to reason about every row |
| `IX_Accounts_Branch` | Non-clustered index on `Branch` | The phantom query is `WHERE Branch = 'Pune'`. With the index, SERIALIZABLE locks only the *Pune key range*, not the whole table, so the demo shows a real range lock. |
| **Session A = reader, Session B = writer** | Two scripts per anomaly, run as **two separate connections** (two different `spid`s in the output) | That is literally "two sessions". Only A's isolation level changes (the line marked `<<ISO>>`). B stays at the default, because the anomalies are about what the *reader* is allowed to see. |
| One `SET TRANSACTION ISOLATION LEVEL …;   -- <<ISO>>` line in each reader | Plain T-SQL: runs as-is in `sqlcmd`, VS Code (mssql) and SSMS, with **no SQLCMD mode**. You change the level by editing that one line. `run-all.ps1` writes a temp copy with that line set to each of the 4 levels. | The *same* script and the *same* timeline, with only the level changed, proves the level is what makes the difference. (A sqlcmd `$(ISO)` variable was tried first, but it fails with `Incorrect syntax near '$'` in VS Code/SSMS unless SQLCMD mode is on.) |
| `USE IsolationDay9; GO` at the top of each session script | Switches to the practice DB | VS Code/SSMS connections often open in `master` |
| Reader prints the level from `sys.dm_exec_sessions` | Shows the level actually **in effect**, not just requested | Evidence |
| `WAITFOR DELAY` steps | Fixed timeline: B acts at t=2 s, A re-reads at t=5 s, and so on | Makes the interleaving of the two sessions deterministic |
| `dbo.WaitForPartner` (start barrier) | Each session registers in `dbo.Ready` and waits for the other before the timeline starts (THROWs after 60 s) | Two sessions never connect at the same instant. One login took about 6 s, B rolled back before A even started, and the dirty read was missed. The barrier also lets you start the two windows by hand, in either order. |
| `dbo.Say` | Prints `HH:mm:ss.ffffff \| message` immediately (`RAISERROR … WITH NOWAIT`) | Live output in the window, and lets the runner merge A and B into one timeline. Not `[time]`: the ODBC `sqlcmd` strips a leading `[...]` from messages. |
| `RESULT:` line | The reader decides "HAPPENED" or "PREVENTED" from what it actually read | No interpretation needed: the evidence states its own verdict |
| [scripts/run-all.ps1](scripts/run-all.ps1) | For each anomaly × level: reset, start A and B as two `sqlcmd` processes, merge the outputs, then build the matrix | Proves the whole table, not just the lowest level, and can be re-run at any time |

---

## 3. How to run it

**Requirements:** SQL Server (Express is fine) at `localhost\SQLEXPRESS` with Windows auth, and `sqlcmd` on PATH (the same as Day 8). For another instance, change `-S`.

All commands are run from `day-9\piece-1` in PowerShell.

### Step 1: create the database (once)

```powershell
cd d:\thinkSchool\day-9\piece-1
sqlcmd -S "localhost\SQLEXPRESS" -E -i sql\00-setup.sql
```

Expected output: `IsolationDay9  0  OFF` (RCSI off, snapshot off).

### Step 2a: run everything automatically (recommended)

```powershell
powershell -ExecutionPolicy Bypass -File scripts\run-all.ps1
```

This takes about 2.5 minutes (12 demos of about 8–12 s each). It prints every timeline and the table, writes `results\<anomaly>\<level>.txt` for each run, and writes [results/summary.md](results/summary.md).

> Don't run the demos by hand in SSMS on `IsolationDay9` while the runner is going. Your open transactions can block its sessions, and its reset deletes the rows you are testing with.

### Step 2b: run one demo by hand in two windows (to watch it happen)

Open **two** PowerShell windows in `day-9\piece-1`, **or two query tabs in VS Code / SSMS**: open `session-A-reader.sql` in one tab and `session-B-writer.sql` in the other, and press Run in both (no SQLCMD mode needed).

```powershell
# any window, before EVERY demo:
sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\01-reset.sql

# Window 1 - Session A (reader). Its level is the line marked <<ISO>> in the file:
sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\02-dirty-read\session-A-reader.sql

# Window 2 - Session B (writer). Start within 60 s of window 1, in either order:
sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\02-dirty-read\session-B-writer.sql
```

Replace `02-dirty-read` with `03-non-repeatable-read` or `04-phantom-read`. To change the level, edit the reader's `<<ISO>>` line to `READ UNCOMMITTED`, `READ COMMITTED`, `REPEATABLE READ` or `SERIALIZABLE`, run `01-reset.sql`, and run both again. Each reader is saved at the level that **shows** its anomaly:

| Demo | Shows the anomaly | Shows it prevented |
|---|---|---|
| `02-dirty-read` | `READ UNCOMMITTED` (as saved) | `READ COMMITTED` |
| `03-non-repeatable-read` | `READ COMMITTED` (as saved) | `REPEATABLE READ` |
| `04-phantom-read` | `REPEATABLE READ` (as saved) | `SERIALIZABLE` |

In VS Code / SSMS, the output is in the **Messages** tab of each query tab. The reader's last line is the `RESULT: ... HAPPENED / PREVENTED` verdict.

### Step 3 (optional): clean up

```powershell
sqlcmd -S "localhost\SQLEXPRESS" -E -i sql\99-cleanup.sql
```

---

## 4. The two-session scripts and what happened

The scripts below are the core of each file. The full files add the start barrier, logging and the `RESULT` verdict. Each timeline is real output from [results/](results/), merged from both sessions by timestamp.

Start data ([sql/01-reset.sql](sql/01-reset.sql)):

| Id | Owner | Branch | Balance |
|---|---|---|---|
| 1 | Asha | Pune | 1000.00 |
| 2 | Ravi | Pune | 1500.00 |
| 3 | Meera | Mumbai | 2000.00 |
| 4 | John | Mumbai | 800.00 |
| 5 | Sara | Delhi | 1200.00 |
| 6 | Kiran | Pune | 700.00 |

### 4.1 Dirty read → prevented by READ COMMITTED

**Session B (writer)**: [sql/02-dirty-read/session-B-writer.sql](sql/02-dirty-read/session-B-writer.sql)
```sql
BEGIN TRAN;
    UPDATE dbo.Accounts SET Balance = Balance - 500 WHERE Id = 1;   -- 1000 -> 500, NOT committed
    WAITFOR DELAY '00:00:06';                                        -- hold the X lock
ROLLBACK;                                                            -- 500 never existed
```

**Session A (reader)**: [sql/02-dirty-read/session-A-reader.sql](sql/02-dirty-read/session-A-reader.sql)
```sql
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;   -- <<ISO>> then READ COMMITTED
WAITFOR DELAY '00:00:02';                        -- B's UPDATE is in place
SELECT @seen = Balance FROM dbo.Accounts WHERE Id = 1;
WAITFOR DELAY '00:00:06';                        -- B has rolled back
SELECT @final = Balance FROM dbo.Accounts WHERE Id = 1;   -- dirty read if @seen <> @final
```

**READ UNCOMMITTED: dirty read HAPPENED.** A read 500 at once, without waiting, then B rolled it back:
```
09:42:31.190708 | B (spid 67) BEGIN TRAN
09:42:31.196203 | B: UPDATE Id=1 Balance 1000 -> 500, NOT committed (X lock held for 6 s)
09:42:33.213609 | A: SELECT Balance FROM Accounts WHERE Id = 1 ...
09:42:33.215601 | A: read Balance = 500.00 (waited 1 ms)
09:42:37.200971 | B: ROLLBACK - Balance is 1000 again; 500 never existed
09:42:39.217970 | RESULT: dirty-read | READ UNCOMMITTED | HAPPENED - A read 500.00, a value that was rolled back
```

**READ COMMITTED: prevented.** A's S lock request waited on B's X lock for about 4 s, until the ROLLBACK, then read the committed 1000:
```
09:42:40.191676 | B: UPDATE Id=1 Balance 1000 -> 500, NOT committed (X lock held for 6 s)
09:42:42.199189 | A: SELECT Balance FROM Accounts WHERE Id = 1 ...
09:42:46.205059 | A: read Balance = 1000.00 (waited 4006 ms)
09:42:46.205059 | B: ROLLBACK - Balance is 1000 again; 500 never existed
09:42:52.218702 | RESULT: dirty-read | READ COMMITTED | PREVENTED - A waited 4006 ms for B, then read committed 1000.00
```
REPEATABLE READ and SERIALIZABLE behave the same way ([results/02-dirty-read/](results/02-dirty-read/)).

### 4.2 Non-repeatable read → prevented by REPEATABLE READ

**Session A (reader)**: [sql/03-non-repeatable-read/session-A-reader.sql](sql/03-non-repeatable-read/session-A-reader.sql)
```sql
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;     -- <<ISO>> then REPEATABLE READ
BEGIN TRAN;
    SELECT @r1 = Balance FROM dbo.Accounts WHERE Id = 1;   -- read #1
    WAITFOR DELAY '00:00:05';                              -- B updates at t=2
    SELECT @r2 = Balance FROM dbo.Accounts WHERE Id = 1;   -- read #2, same transaction
COMMIT;                                                    -- non-repeatable if @r1 <> @r2
```

**Session B (writer)**: [sql/03-non-repeatable-read/session-B-writer.sql](sql/03-non-repeatable-read/session-B-writer.sql)
```sql
WAITFOR DELAY '00:00:02';                        -- A has done read #1
UPDATE dbo.Accounts SET Balance = 2000 WHERE Id = 1;       -- autocommit
```

**READ COMMITTED: non-repeatable read HAPPENED.** A released its S lock right after read #1, so B updated with no wait:
```
09:43:23.056729 | A: read #1 Balance of Id=1 = 1000.00
09:43:25.089209 | B (spid 57) UPDATE Id=1 SET Balance = 2000 (autocommit) ...
09:43:25.089209 | B: UPDATE committed (waited 0 ms)
09:43:28.066332 | A: read #2 Balance of Id=1 = 2000.00 (same transaction)
09:43:28.066332 | RESULT: non-repeatable-read | READ COMMITTED | HAPPENED - same row read twice: 1000.00 then 2000.00
```

**REPEATABLE READ: prevented.** A held its S lock on row 1 until COMMIT, so B's UPDATE waited about 3 s:
```
09:43:28.417521 | A: read #1 Balance of Id=1 = 1000.00
09:43:30.466588 | B (spid 57) UPDATE Id=1 SET Balance = 2000 (autocommit) ...
09:43:33.427483 | A: read #2 Balance of Id=1 = 1000.00 (same transaction)
09:43:33.427483 | A: COMMIT
09:43:33.427483 | RESULT: non-repeatable-read | REPEATABLE READ | PREVENTED - same row read twice: 1000.00 and 1000.00; B had to wait
09:43:33.427483 | B: UPDATE committed (waited 2961 ms)
```
READ UNCOMMITTED: happened. SERIALIZABLE: prevented ([results/03-non-repeatable-read/](results/03-non-repeatable-read/)).

### 4.3 Phantom read → prevented by SERIALIZABLE

**Session A (reader)**: [sql/04-phantom-read/session-A-reader.sql](sql/04-phantom-read/session-A-reader.sql)
```sql
SET TRANSACTION ISOLATION LEVEL REPEATABLE READ;    -- <<ISO>> then SERIALIZABLE
BEGIN TRAN;
    SELECT @c1 = COUNT(*) FROM dbo.Accounts WHERE Branch = N'Pune';   -- read #1
    WAITFOR DELAY '00:00:05';                                         -- B inserts at t=2
    SELECT @c2 = COUNT(*) FROM dbo.Accounts WHERE Branch = N'Pune';   -- read #2, same transaction
COMMIT;                                                               -- phantom if @c1 <> @c2
```

**Session B (writer)**: [sql/04-phantom-read/session-B-writer.sql](sql/04-phantom-read/session-B-writer.sql)
```sql
WAITFOR DELAY '00:00:02';                        -- A has done read #1
INSERT INTO dbo.Accounts (Id, Owner, Branch, Balance)
VALUES (7, N'Neha', N'Pune', 3000.00);                    -- autocommit, a NEW Pune row
```

**REPEATABLE READ: phantom HAPPENED.** A held S locks on rows 1, 2 and 6, but row 7 did not exist yet, so nothing stopped the insert:
```
09:43:49.945445 | A: read #1 accounts WHERE Branch=Pune -> 3 rows (Ids 1,2,6)
09:43:51.975335 | B (spid 57) INSERT new Pune account Id=7 (autocommit) ...
09:43:51.978328 | B: INSERT committed (waited 3 ms)
09:43:54.951701 | A: read #2 accounts WHERE Branch=Pune -> 4 rows (Ids 1,2,6,7) (same transaction)
09:43:54.952862 | RESULT: phantom-read | REPEATABLE READ | HAPPENED - same query returned 3 rows then 4 rows
```

**SERIALIZABLE: prevented.** A held a key-range lock on `Branch = 'Pune'` in `IX_Accounts_Branch`, so B's INSERT into that range waited about 3 s:
```
09:43:55.327812 | A: read #1 accounts WHERE Branch=Pune -> 3 rows (Ids 1,2,6)
09:43:57.385745 | B (spid 57) INSERT new Pune account Id=7 (autocommit) ...
09:44:00.339737 | A: read #2 accounts WHERE Branch=Pune -> 3 rows (Ids 1,2,6) (same transaction)
09:44:00.339737 | A: COMMIT
09:44:00.341752 | RESULT: phantom-read | SERIALIZABLE | PREVENTED - same query returned 3 rows both times; B's INSERT had to wait
09:44:00.343267 | B: INSERT committed (waited 2958 ms)
```
READ UNCOMMITTED and READ COMMITTED: happened ([results/04-phantom-read/](results/04-phantom-read/)).

---

## 5. Takeaways

1. **Each level adds one guarantee**: READ COMMITTED stops dirty reads, REPEATABLE READ also stops non-repeatable reads, and SERIALIZABLE also stops phantoms.
2. **The guarantee is paid for in waiting.** Every "prevented" row above shows the other session blocked for 3–4 s. Under load that means more blocking and more deadlocks.
3. **Pick the lowest level that is correct for the job.** Use READ COMMITTED (the default) for most reads. Use REPEATABLE READ or SERIALIZABLE only for a read-then-decide-then-write transaction that must not change underneath you. Don't use READ UNCOMMITTED/`NOLOCK` for anything that matters.
4. **Keep transactions short.** Locks are held until COMMIT, so a `WAITFOR` (or a slow API call) inside a transaction is exactly what made B wait here.
