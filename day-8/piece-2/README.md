# Day 8 Piece 2: Covering indexes + included columns

> A covering index serves a query entirely from the index, avoiding the key lookup.
> Take a query doing a key lookup, add an index with INCLUDEd columns to eliminate it, and prove it from the plan.

**Exercise:** paste the before plan (showing the key lookup), the index with INCLUDE, the after plan (lookup gone), and the logical-reads delta.

## What we are doing, in plain words

In [Piece 1](../piece-1/README.md) the query *"show author 42's quotes with their date and like count"* used the non-clustered index `IX_Quotes_AuthorId` to **find** the 100 rows quickly. But that index only holds `AuthorId` (and `Id`), not `CreatedAt` or `Likes`. So for **every one of the 100 rows** SQL Server had to jump back into the clustered index (the table) to fetch the missing columns. That jump is a **Key Lookup**, and it was most of the query's cost.

In this piece we:

1. Run the query and **prove the Key Lookup** is in the actual plan (`Executes = 100`), and record the logical reads.
2. Change the index to **carry the missing columns** with `INCLUDE (CreatedAt, Likes)`.
3. Run the same query again and **prove the Key Lookup is gone** from the actual plan, and record the logical reads.
4. Show the **limit**: ask for one column the index does not carry and the Key Lookup comes back.

Nothing about the query changes. Only the index changes.

## Setup

This piece reuses the `IndexesDay8` database from Piece 1: `dbo.Quotes`, 100,000 rows, clustered `PK_Quotes (Id)`, non-clustered `IX_Quotes_AuthorId (AuthorId)` and `IX_Quotes_CreatedAt`. If it does not exist, run Piece 1's `sql\00` → `04` first.

| File | What it does |
|---|---|
| [sql/01-before-covering.sql](sql/01-before-covering.sql) | **BEFORE.** Sets `IX_Quotes_AuthorId` to key-only, then runs the query with `STATISTICS IO/TIME` + actual plan → Key Lookup, 317 reads |
| [sql/02-create-covering-index.sql](sql/02-create-covering-index.sql) | **CREATE.** Rebuilds `IX_Quotes_AuthorId` as `(AuthorId) INCLUDE (CreatedAt, Likes)` |
| [sql/03-after-covering.sql](sql/03-after-covering.sql) | **AFTER.** Same query → Index Seek only, 2 reads. Optional second query adds `IsDeleted` → the lookup comes back |
| [sql/04-index-size.sql](sql/04-index-size.sql) | **INDEX SIZE** (optional). Pages and MB per index: the storage price of covering |
| [sql/99-cleanup.sql](sql/99-cleanup.sql) | **CLEANUP.** Restores the original key-only `IX_Quotes_AuthorId` |
| [scripts/capture-plans.ps1](scripts/capture-plans.ps1) | Does the whole before → after run and saves the actual plans as `plans/before.sqlplan` and `plans/after.sqlplan` |
| [plans/](plans/) | `before.sqlplan` and `after.sqlplan`: the actual plans, ready to open in SSMS |
| [results/](results/) | Saved output of every script |

## The query under test

```sql
SELECT Id, CreatedAt, Likes
FROM dbo.Quotes
WHERE AuthorId = 42;          -- 100 of 100,000 rows
```

## The index change

```sql
-- BEFORE: key only
CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId ON dbo.Quotes (AuthorId);

-- AFTER: same key, plus the two columns the query was looking up
DROP INDEX IF EXISTS IX_Quotes_AuthorId ON dbo.Quotes;
CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId
    ON dbo.Quotes (AuthorId)
    INCLUDE (CreatedAt, Likes);
```

**Why these columns.** The query needs `AuthorId`, `Id`, `CreatedAt` and `Likes`:

| Column | Used in | Already in the index? |
|---|---|---|
| `AuthorId` | `WHERE` | Yes, it is the key |
| `Id` | `SELECT` | Yes: every non-clustered index carries the clustered key |
| `CreatedAt` | `SELECT` | **No** → this is what the Key Lookup fetched |
| `Likes` | `SELECT` | **No** → this is what the Key Lookup fetched |

**Why INCLUDE and not key columns.** We only *search* on `AuthorId`. `CreatedAt` and `Likes` only need to be *returned*. INCLUDE columns are stored only at the leaf level, so the upper levels of the B-tree stay small and the index is still sorted and sought by `AuthorId` alone.

**Why drop and re-create (not a new name).** We replace the key-only index with the covering one. `DROP INDEX IF EXISTS` works whether or not the index is there; `WITH (DROP_EXISTING = ON)` would fail with Msg 7999 if it was missing. Creating a *second* index on `AuthorId` would leave two overlapping indexes that both have to be maintained on every write.

## Results

Measured on local SQL Server 2022 Express. Full output in [results/](results/).

### Before plan: Key Lookup, executed 100 times

```
Rows  Executes  Operator
100   1         Nested Loops (Inner Join) WITH UNORDERED PREFETCH
100   1           |--Index Seek          (IX_Quotes_AuthorId, SEEK: AuthorId = 42)
100   100         |--Clustered Index Seek (PK_Quotes, SEEK: Id = Id) LOOKUP     <-- Key Lookup

Table 'Quotes'. Scan count 1, logical reads 317
```

In SSMS's graphical plan this is: **Index Seek** → **Nested Loops** ← **Key Lookup (Clustered)**. The lookup's *Number of Executions* is **100** (one per row), and its *Output List* is `CreatedAt, Likes`.

Cost: about 2 pages for the seek + 100 lookups × 3 pages (the clustered index is 3 levels deep) ≈ **317 logical reads**. The lookups are almost the whole cost.

### Index with INCLUDE

```sql
CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId
    ON dbo.Quotes (AuthorId)
    INCLUDE (CreatedAt, Likes);
```

| | Key columns | Included columns | Pages |
|---|---|---|---|
| Before | AuthorId | (none) | 176 |
| After | AuthorId | CreatedAt, Likes | 299 |

### After plan: Key Lookup gone

```
Rows  Executes  Operator
100   1         Index Seek (IX_Quotes_AuthorId, SEEK: AuthorId = 42)

Table 'Quotes'. Scan count 1, logical reads 2
```

One operator. No Nested Loops, no Key Lookup: the index returns `Id`, `CreatedAt` and `Likes` itself.

### Logical-reads delta

| | Plan | Logical reads |
|---|---|---|
| Before | Index Seek + Key Lookup (×100) | 317 |
| After | Index Seek (covering) | **2** |
| **Delta** | | **−315 (158.5× fewer, −99.4%)** |

### The limit of covering (second query in 03)

| Query (after the INCLUDE) | Plan | Logical reads |
|---|---|---|
| `SELECT Id, CreatedAt, Likes` | Index Seek | 2 |
| `SELECT Id, CreatedAt, Likes, IsDeleted` | Index Seek + Key Lookup (×100) | 317 |

`IsDeleted` is not in the index, so every row needs a lookup again. Covering depends on the exact column list of the query.

## Step-by-step check (do it yourself)

Run from `d:\thinkSchool\day-8\piece-2`.

### Option A: SSMS (graphical plans)

1. Connect to `localhost\SQLEXPRESS`.
2. *(Optional)* Run `sql\04-index-size.sql`. Note `IX_Quotes_AuthorId` ≈ **176 pages**.
3. **BEFORE.** Open `sql\01-before-covering.sql`, press **Ctrl+M** (Include Actual Execution Plan), then **F5** with nothing selected.
   - **Execution plan** tab: **Index Seek** (IX_Quotes_AuthorId) → **Nested Loops** ← **Key Lookup (Clustered)** (PK_Quotes).
   - Hover the **Key Lookup**: *Number of Executions* = **100**, *Output List* = `CreatedAt, Likes`.
   - **Messages** tab: `Table 'Quotes'. Scan count 1, logical reads 317`.
   - Right-click the plan → **Save Execution Plan As...** → `before.sqlplan` (or screenshot) for your submission.
4. **CREATE.** Run `sql\02-create-covering-index.sql`. Check the result: `IX_Quotes_AuthorId | AuthorId | CreatedAt, Likes`.
5. **AFTER.** Open `sql\03-after-covering.sql`, **Ctrl+M**, **F5**.
   - **First** plan (Query 1): only **Index Seek**. **No Key Lookup, no Nested Loops.** Hover it: *Output List* has `CreatedAt, Likes`.
   - **Messages**: first `logical reads 2`. Delta = 317 − 2 = **−315**.
   - **Second** plan (adds `IsDeleted`): the Key Lookup is back, `logical reads 317`.
6. *(Optional)* Run `sql\04-index-size.sql` again: `IX_Quotes_AuthorId` ≈ **299 pages**.
7. **CLEANUP.** Run `sql\99-cleanup.sql` to restore the key-only index.

### Option B: one command (PowerShell)

```powershell
cd d:\thinkSchool\day-8\piece-2
powershell -ExecutionPolicy Bypass -File scripts\capture-plans.ps1
```

It resets the index, captures the before plan, creates the covering index, captures the after plan, prints operators and logical reads, and saves `plans\before.sqlplan` and `plans\after.sqlplan`. Run `sql\99-cleanup.sql` afterwards.

### Option C: sqlcmd (text plans)

```powershell
sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\01-before-covering.sql
sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\02-create-covering-index.sql
sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\03-after-covering.sql
sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\04-index-size.sql
sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\99-cleanup.sql
```

In the text plan, the Key Lookup is the line `Clustered Index Seek(... [PK_Quotes] ... LOOKUP ...)` with **Executes = 100**.

## Things to know

- **Warm-up run.** `01` and `03` run the query once *before* measuring. The first run right after an index is rebuilt reads extra pages (prefetch into a cold cache), so its logical reads jump around (565–583 were seen here instead of 317). The second run is stable.
- **"Timeout expired" or Msg 701 "insufficient system memory"** on `01` / `02` / `99`: building an index needs a memory grant, and SQL Server could not get one because Windows was out of free RAM. Close some apps (browser tabs) and run the script again. The query scripts are not affected.
- **Covering is all or nothing.** One missing column brings back the lookup for every row (second query in `03`).
- **The write cost.** The index grew from 176 to 299 pages, and every `UPDATE` of `CreatedAt` or `Likes` now also has to update this index. INCLUDE only what the query really needs.
- **Not a replacement for a good key.** If the query also had `ORDER BY CreatedAt`, putting `CreatedAt` in the **key** — `(AuthorId, CreatedAt)` — would remove the sort too. INCLUDE columns are not sorted.
