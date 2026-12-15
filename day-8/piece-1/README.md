# Day 8 Piece 1: Clustered vs non-clustered indexes

> Indexes are the single biggest lever on read performance, and a tax on writes.

The task: generate a table of about 100,000 rows. Create one clustered index and two non-clustered indexes on it. Prove what each one does with `SET STATISTICS IO ON` and the actual execution plan.

This piece uses its own local database, `IndexesDay8`, so the earlier `QuotesDay7` data and its EF migrations are not touched. There is no API change; only SQL.

## Run it (PowerShell)

```powershell
cd d:\thinkSchool\day-8\piece-1
sqlcmd -S "localhost\SQLEXPRESS" -E -i sql\00-create-database.sql                         # create IndexesDay8
sqlcmd -S "localhost\SQLEXPRESS" -d IndexesDay8 -E -W -i sql\01-generate-data.sql          # 100k rows in a HEAP (resets everything)
sqlcmd -S "localhost\SQLEXPRESS" -d IndexesDay8 -E -W -i sql\02-heap-baseline.sql          # Q1-Q3 with no index
sqlcmd -S "localhost\SQLEXPRESS" -d IndexesDay8 -E -W -i sql\03-clustered-index.sql        # + clustered PK, Q1-Q3 again
sqlcmd -S "localhost\SQLEXPRESS" -d IndexesDay8 -E -W -i sql\04-nonclustered-indexes.sql   # + 2 non-clustered, Q1-Q3 again, tipping point
sqlcmd -S "localhost\SQLEXPRESS" -d IndexesDay8 -E -W -i sql\05-write-cost.sql            # what the indexes cost on INSERT/UPDATE
```

Run them in order. The scripts are a story: each step changes the table and re-runs the **same queries**, so the numbers can be compared. To start over, run `01` again: it drops the table.

The full output of each step, with the actual plans, is saved in [results/](results/).

| Script | What it does |
|---|---|
| [00-create-database.sql](sql/00-create-database.sql) | Creates `IndexesDay8` if it does not exist |
| [01-generate-data.sql](sql/01-generate-data.sql) | Creates `dbo.Quotes` as a **heap** and inserts 100,000 generated rows in one set-based `INSERT` |
| [02-heap-baseline.sql](sql/02-heap-baseline.sql) | Runs Q1, Q2 and Q3 with no index at all |
| [03-clustered-index.sql](sql/03-clustered-index.sql) | Adds `PK_Quotes` (clustered on `Id`), then runs the queries again |
| [04-nonclustered-indexes.sql](sql/04-nonclustered-indexes.sql) | Adds `IX_Quotes_AuthorId` and the covering `IX_Quotes_CreatedAt`, then runs the queries again, plus the tipping-point demo |
| [05-write-cost.sql](sql/05-write-cost.sql) | Inserts and updates inside a transaction to measure index maintenance and page splits, then rolls back and rebuilds |

## The table and the data

```sql
CREATE TABLE dbo.Quotes
(
    Id        INT           NOT NULL,   -- 1..100,000
    AuthorId  INT           NOT NULL,   -- 1..1000, ~100 quotes per author (selective)
    CreatedAt DATETIME2(0)  NOT NULL,   -- spread over the year before 2026-12-01 (range queries)
    Likes     INT           NOT NULL,
    IsDeleted BIT           NOT NULL,   -- every 20th row
    Text      NVARCHAR(400) NOT NULL    -- ~150 chars, so a row is ~300 bytes
);
```

- **No `PRIMARY KEY` at first.** In SQL Server a primary key creates a clustered index by default. Leaving it off means the table starts as a heap, which gives a true "no index" baseline.
- **The data is generated set-based.** A numbers CTE (`ROW_NUMBER()` over `sys.all_objects` cross joined with itself) yields 1..100,000. Every column is derived from `n` with modulo arithmetic, for example `AuthorId = (n * 7919) % 1000 + 1`. The data is therefore identical on every machine and every run, so the numbers below are reproducible. `NEWID()` or `RAND()` would change them each time.
- **The `Text` column makes rows wide.** About 26 rows fit on an 8 KB page, so the table spans about **3,850 pages**. A full scan is clearly expensive, and the difference from a seek is obvious.

## The three queries (run at every step)

| | Query | Shape | Rows |
|---|---|---|---|
| **Q1** | `SELECT Id, AuthorId, CreatedAt, Likes WHERE Id = 54321` | point lookup by key | 1 |
| **Q2** | `SELECT Id, CreatedAt, Likes WHERE AuthorId = 42` | equality on a selective column | 100 |
| **Q3** | `SELECT CreatedAt, AuthorId, Likes WHERE CreatedAt in the last week ORDER BY CreatedAt` | range + sort | 2,179 |

## Results: logical reads (`SET STATISTICS IO ON`)

These are the real numbers from the local SQL Server 2022 Express run. Each step's full output is in [results/](results/).

| Query | Heap (step 2) | + Clustered (step 3) | + Non-clustered (step 4) |
|---|---|---|---|
| Q1 `Id = 54321` | 3,847 · Table Scan | **3** · Clustered Index Seek | 3 · Clustered Index Seek |
| Q2 `AuthorId = 42` | 3,847 · Table Scan | 3,856 · Clustered Index Scan | **317** · Index Seek + Key Lookup ×100 |
| Q2b `AuthorId = 42`, only `Id, AuthorId` | | | **2** · Index Seek (covered) |
| Q3 one week, `ORDER BY CreatedAt` | 3,847 · Table Scan + **Sort** | 3,856 · Clustered Index Scan + **Sort** | **9** · Index Seek, **no Sort** |
| `Id BETWEEN 50001 AND 51000` | | **42** · Clustered Index Seek (range) | |

The tipping point (step 4), for `AuthorId BETWEEN 1 AND 200` (20,000 rows):

| Plan | Logical reads |
|---|---|
| Optimizer's choice: Clustered Index Scan | 3,856 |
| Forced `WITH (INDEX(IX_Quotes_AuthorId))`: Seek + 20,000 Key Lookups | **61,296** |
| Bonus: same query without `IsDeleted`, so the optimizer scans the narrow `IX_Quotes_CreatedAt` | 299 |

## What changed at each step, and why

### Step 2: heap, no index → every query reads every page

```
|--Table Scan(OBJECT:([Quotes]), WHERE:([Id]=[@1]))          logical reads 3847
```

A heap has no order, so SQL Server cannot know where `Id = 54321` is. It reads all 3,847 pages to return 1 row. Q2 and Q3 cost the same, because a scan costs the whole table whatever the filter. Q3 also needs a **Sort** operator, because a heap returns rows in no particular order.

### Step 3: clustered index on `Id` → Q1 goes from 3,847 reads to 3

```sql
ALTER TABLE dbo.Quotes ADD CONSTRAINT PK_Quotes PRIMARY KEY CLUSTERED (Id);
```

```
|--Clustered Index Seek(OBJECT:([PK_Quotes]), SEEK:([Id]=[@1]))   logical reads 3
```

- The table was **rewritten in `Id` order** as a B-tree, and the heap is gone. `index_depth` is **3**, so a seek reads root → intermediate → leaf: exactly **3 pages**.
- A **range on the key** is cheap too: `Id BETWEEN 50001 AND 51000` seeks to 50001, then reads the next pages in order. That is 42 reads for 1,000 rows.
- **Q2 and Q3 did not improve; they got slightly worse** (3,847 → 3,856). The data is sorted by `Id`, not by `AuthorId` or `CreatedAt`, so the only option is still to read everything. The extra 9 pages are the B-tree's non-leaf levels. **A clustered index helps only queries that filter or sort on its key.**

### Step 4: two non-clustered indexes → Q2 from 3,856 reads to 317, Q3 to 9

```sql
CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId  ON dbo.Quotes (AuthorId);
CREATE NONCLUSTERED INDEX IX_Quotes_CreatedAt ON dbo.Quotes (CreatedAt) INCLUDE (AuthorId, Likes);
```

**Q2: seek + key lookup (317 reads)**

```
100   |--Nested Loops(Inner Join)
100        |--Index Seek(OBJECT:([IX_Quotes_AuthorId]), SEEK:([AuthorId]=(42)))
100 x100   |--Clustered Index Seek(OBJECT:([PK_Quotes]), ... LOOKUP)        <- Key Lookup, executed 100 times
```

The seek finds the 100 rows for author 42 in about 2 pages. The index holds only `AuthorId` and `Id`, but the query also wants `CreatedAt` and `Likes`. So for **each** of the 100 rows, SQL Server performs a **Key Lookup**: a 3-page seek into the clustered index. The cost is about 2 + 100 × 3 ≈ 317 reads. That is 12× better than the scan, but most of the cost is lookups. In the `STATISTICS PROFILE` output, the `Executes` column shows **100** on the lookup line.

**Q2b: same filter, only indexed columns (2 reads).** `SELECT Id, AuthorId` needs nothing outside the index, so there is no lookup at all. This is why the columns you `SELECT` matter as much as your `WHERE`.

**Q3: covering index (9 reads, no Sort)**

```
2179  |--Index Seek(OBJECT:([IX_Quotes_CreatedAt]), SEEK:([CreatedAt] >= '2026-11-24' AND [CreatedAt] < '2026-12-01') ORDERED FORWARD)
```

`IX_Quotes_CreatedAt` is keyed on `CreatedAt` and **INCLUDEs** `AuthorId` and `Likes`. Every column Q3 needs is in the index, which makes it a **covering index**. The result is one seek, then a read along the leaf. There are **no key lookups**, and because the leaf is already in `CreatedAt` order, there is **no Sort** operator either. The cost went from 3,856 reads to 9.

**Q1 is unchanged.** It still uses the clustered seek, which is already the best possible plan.

**The tipping point.** For `AuthorId BETWEEN 1 AND 200` (20,000 rows, 20% of the table), the optimizer **ignores** `IX_Quotes_AuthorId` and scans the clustered index (3,856 reads). Forcing the index with a hint shows why: 20,000 key lookups cost **61,296 reads**, 16× worse. A non-covering index pays off only when it returns a small fraction of the table, typically well under 1%.

**Bonus: a narrow index as a smaller table.** Run the same 20% query without `IsDeleted` and the optimizer **scans `IX_Quotes_CreatedAt`** (299 reads). That index's key has nothing to do with `AuthorId`. But its leaf holds `AuthorId` and `Likes` (the INCLUDEs) plus `Id`, which every non-clustered index carries, and it is 13× smaller than the table.

### Step 5: the write tax

All writes run inside `BEGIN TRAN … ROLLBACK`. The numbers come from `sys.dm_db_index_operational_stats`:

| Index | Rows inserted | Rows updated | Leaf page splits | Pages before → after |
|---|---|---|---|---|
| PK_Quotes (clustered) | 10,000 | 110 | 0 | 3,856 → 3,932 |
| IX_Quotes_AuthorId | 10,000 | **0** | **173** | 176 → **349** |
| IX_Quotes_CreatedAt | 10,000 | 110 | 30 | 299 → 329 |

- **INSERT:** 10,000 new rows meant **30,000 index row writes**, one per index. The plan shows a `Clustered Index Insert` followed by an `Index Insert` for each non-clustered index. Each new index adds another write to every INSERT.
- **UPDATE `Likes`:** this touched `PK_Quotes` and `IX_Quotes_CreatedAt`, because that index INCLUDEs `Likes`. It did **not** touch `IX_Quotes_AuthorId`, because that index has no `Likes` column. The plan line `Clustered Index Update(OBJECT:([PK_Quotes]), OBJECT:([IX_Quotes_CreatedAt]))` lists exactly the indexes it had to maintain. INCLUDE columns make reads cheaper, but updates to those columns cost more.
- **Page splits:** new `Id`s and `CreatedAt`s are larger than every existing value, so those rows **append at the end** of their index. New `AuthorId`s fall **in the middle** of `IX_Quotes_AuthorId`, so full pages had to split in half: 173 splits, and the index **doubled in size**. After the `ROLLBACK`, the rows are gone but the split pages remain: that index is **99% fragmented, with pages 50% full**. That is the reason for the "ever-increasing clustered key" rule below. The script ends with `ALTER INDEX ALL … REBUILD`, which compacts the indexes so every script can be rerun with the same numbers.
- **Storage:** the two non-clustered indexes cost 1.4 MB + 2.3 MB on top of the 30 MB table. They are small here because they are narrow. A wide index with many INCLUDEs can approach the size of the table itself.

## The concepts

**Page and logical read.** SQL Server stores data in 8 KB **pages**, and every read is a whole page. A **logical read** is one page read from the buffer pool in memory. A **physical read** is one page fetched from disk. Compare queries on **logical reads**: they do not change whether the cache is warm or cold, so they measure how much work the query does. Elapsed time depends on everything else running on the server.

**Heap.** A table without a clustered index: rows are stored wherever there is room, in no order. Finding anything means a **Table Scan** of every page. Heaps are rarely what you want for an OLTP table.

**B-tree.** Every index (clustered and non-clustered) is a balanced tree: a **root** page, **intermediate** pages, and **leaf** pages, all sorted by the index key. A **seek** walks root → leaf, one page per level, so 100,000 rows take 3 reads and 100 million rows take about 4–5. A **scan** reads all the leaf pages.

**Clustered index.**
- Its leaf level **is the table**: the full rows, stored in key order.
- There is **only one per table**, because rows can be stored in only one order.
- In SQL Server, `PRIMARY KEY` is clustered by default, but it does not have to be. The PK and the clustered key are separate choices.
- Every non-clustered index stores the clustered key in its leaf as the pointer back to the row. A wide clustered key therefore makes **every** index wider.
- A good clustered key is **narrow, unique, static, ever-increasing**. Our `INT Id` meets all four. A random `GUID` breaks the last one, because inserts land in the middle and split pages, as step 5 showed for `AuthorId`.

**Non-clustered index.**
- It is a separate B-tree: **key columns + INCLUDE columns + the clustered key**.
- You can have many of them: up to 999.
- They are small and fast to seek. If the query needs a column the index lacks, every matching row costs a **Key Lookup** (an **RID Lookup** if the table is a heap).

**Key columns vs INCLUDE columns.** **Key** columns are sorted and searchable: you can seek on them, and they give `ORDER BY` for free. **INCLUDE** columns are only copied into the leaf so the index can *cover* a query. They cannot be sought, but they remove lookups. Rule of thumb: put the `WHERE` / `JOIN` / `ORDER BY` columns in the key, and the `SELECT`-only columns in INCLUDE.

**Covering index.** An index that holds every column a query references, so the clustered index is never visited. This is the best case: Q2b took 2 reads and Q3 took 9.

**Seek vs scan.** A **seek** uses the B-tree to jump to a starting key, then reads only the range it needs. A **scan** reads the whole index. A scan is not always bad: for 20% of the table, it is the cheapest plan.

**Selectivity and the tipping point.** Selectivity is the fraction of rows a predicate returns. Key lookups are random 3-page reads, one per row. Once the row count passes a small fraction of the table, a scan is cheaper, so the optimizer stops using a non-covering index. It decides this from **statistics**, histograms of the column's values. That is why the same index is used for `AuthorId = 42` but not for `AuthorId BETWEEN 1 AND 200`.

**The write tax.**
- Every `INSERT` and `DELETE` writes to **every** index.
- Every `UPDATE` writes to each index that contains a changed column.
- Indexes also cost disk and memory, cause page splits and fragmentation, and need maintenance (`REBUILD` / `REORGANIZE`).
- So index for the queries you actually run, prefer one well-designed covering index over several overlapping ones, and remove indexes that are never read (`sys.dm_db_index_usage_stats`).

## How to read the plans

**In `sqlcmd`.** The scripts use `SET STATISTICS PROFILE ON`, which returns the **actual** plan as rows after each query. Read three columns:
- `Rows`: the rows each operator really produced.
- `Executes`: how many times it ran. Look for **100** or **20000** on a key lookup line.
- `StmtText`: the operator tree.

**Graphical plan.**
1. Open a script in SSMS, or in VS Code with the mssql extension.
2. Turn on **Include Actual Execution Plan** (Ctrl+M in SSMS) and run.
3. Open the **Messages** tab to see the `STATISTICS IO` lines.
4. Hover an operator to see *Actual Number of Rows* and *Number of Executions*.

Large result sets are assigned to variables (`SELECT @x = col …`), so `sqlcmd` does not print thousands of rows. The plan and the reads are the same as for a plain `SELECT`.
