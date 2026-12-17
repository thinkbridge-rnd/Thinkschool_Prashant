# Day 10 Piece 1: EF Core change tracker + AsNoTracking

> EF Core's change tracker is invisible until it bites you. Demonstrate identity resolution, when entities are tracked vs not, and the read-path win of `AsNoTracking()`. Measure allocations/time on a 10k-row read with and without tracking.

**Exercise:** paste the two query variants, the timing/allocation difference, and one line on when you would NOT use `AsNoTracking`. The answer is in [The exercise answer](#the-exercise-answer).

Stack: .NET 10, **EF Core 10.0.16**, BenchmarkDotNet 0.15.8, xUnit. SQLite by default, so it runs with no setup. Set one environment variable to run it on SQL Server.

---

## The idea in 30 seconds

- A `DbContext` holds a **change tracker**. Each entity it returns from a normal query is registered there with a **state** (`Unchanged`, `Modified`, `Added`, `Deleted`, `Detached`) and a **snapshot of its original values**.
- `SaveChanges()` calls **DetectChanges**: it compares each tracked entity with its snapshot and writes `UPDATE`/`INSERT`/`DELETE` for the differences. That is why a "load, change a property, save" flow needs no extra code.
- The tracker also keeps an **identity map** (key → instance). Within one context, a given primary key is **always the same object**. This is **identity resolution**.
- All of that costs CPU and memory **per row**: an `InternalEntityEntry`, a snapshot, and an identity-map entry. On a read-only path (list screens, reports, GET endpoints) you pay it for nothing.
- `AsNoTracking()` turns it off for one query: rows go straight into objects, and nothing is recorded.

## The concept in more detail

### 1. What the change tracker is
`DbContext` is a **unit of work**. It remembers what you loaded so it can work out what you changed. For each tracked entity it stores:

| Stored | Why |
|---|---|
| Entity state | Tells `SaveChanges` whether to INSERT, UPDATE, DELETE, or do nothing |
| Original-value snapshot | `DetectChanges` compares current with original values, so only the changed columns go in the `UPDATE` |
| Identity-map entry (key → instance) | Identity resolution, `Find()`, and fixing up navigation properties |

### 2. Identity resolution
- In one context, **one key = one object**. Query `Customer 1` twice and you get the same reference (`ReferenceEquals == true`).
- The second query **still runs SQL**. EF then sees the key is already tracked and returns the existing instance.
- **Gotcha:** a tracked query does **not** overwrite the tracked instance with fresh database values. If you edited it in memory, or another process changed the row, you keep seeing the old object. Use `Entry(x).Reload()` or a fresh context.
- `Find(key)` checks the tracker **first**, so if the entity is already there it makes no round trip.
- On graphs it decides **how many objects** you get. 10,000 orders across 100 customers with `Include(o => o.Customer)`:
  - tracked → 100 `Customer` objects
  - `AsNoTracking` → **10,000** `Customer` objects (one per row)
  - `AsNoTrackingWithIdentityResolution` → 100 objects, nothing left tracked

### 3. When an entity is tracked and when it isn't
| Query | Tracked? |
|---|---|
| `db.Orders.ToList()` (returns entity types) | **Yes**, state `Unchanged` |
| `db.Orders.AsNoTracking()` | No |
| `.Select(o => new OrderRow(...))`: DTO or anonymous type of **scalars** | No (not entity types) |
| `.Select(o => new { Order = o, o.Customer.Name })`: entity **inside** a projection | **Yes**: projecting doesn't switch tracking off |
| `Add` / `Attach` / `Update` / `Remove` | Yes: `Added` / `Unchanged` / `Modified` (all columns) / `Deleted` |
| `new Order { ... }` the context has never seen | No: `Detached` |
| Context built with `UseQueryTrackingBehavior(NoTracking)` | No, unless the query says `.AsTracking()` |
| `ExecuteUpdate` / `ExecuteDelete` | Bypasses the tracker completely: tracked instances go stale |

### 4. How it bites
1. **Lost update:** you load with `AsNoTracking`, change a property, call `SaveChanges()`, and **0 rows** are written. There is no error.
2. **Duplicate key:** you load an entity (tracked), then `Update(new Customer { Id = 4, ... })` from a DTO. EF throws *"another instance with the same key value is already being tracked."*
3. **Stale data:** `ExecuteUpdate` changes the row, but the tracked object, and every tracked re-query, still shows the old values until `Reload()`.
4. **Hidden cost:** a 10k-row read builds 10k entries and snapshots that are never used. Every later `SaveChanges()` or `ChangeTracker.Entries()` then runs `DetectChanges` over all of them.

### 5. EF Core 10 (what this builds on)
EF Core 10 is the LTS release that ships with .NET 10. The features related to this piece:
- **`ExecuteUpdate` takes a regular (block) lambda.** Setters can now be conditional (`if (x) s.SetProperty(...)`). Before, you had to build expression trees by hand. This is **used in demo §8 and in a test**, and they also show that `ExecuteUpdate` bypasses the change tracker.
- **Named query filters:** several global filters per entity, which you can turn off one at a time (`IgnoreQueryFilters(["SoftDelete"])`).
- **`LeftJoin` / `RightJoin` LINQ operators**, instead of the `GroupJoin` + `SelectMany` + `DefaultIfEmpty` pattern.
- **Complex types:** JSON column mapping, optional complex types, and struct support.
- SQL Server: `vector` and `json` data types (vector search).

---

## Files

| File | What |
|---|---|
| [src/ChangeTracking.Demo/Model.cs](src/ChangeTracking.Demo/Model.cs) | `Customer` (1) → `Order` (many), the `OrderRow` DTO, and `ShopContext` |
| [src/ChangeTracking.Demo/Database.cs](src/ChangeTracking.Demo/Database.cs) | Provider choice (SQLite or SQL Server), a seed of **100 customers + 10,000 orders** (deterministic, `Random(42)`), and `CommandCounter`, an interceptor that proves when EF hits the DB |
| [src/ChangeTracking.Demo/ReadQueries.cs](src/ChangeTracking.Demo/ReadQueries.cs) | **The query variants.** Benchmarks, quick measure and tests all use these same methods |
| [src/ChangeTracking.Demo/ConceptDemos.cs](src/ChangeTracking.Demo/ConceptDemos.cs) | `demo` mode: 8 sections, each showing one behaviour |
| [src/ChangeTracking.Demo/QuickMeasure.cs](src/ChangeTracking.Demo/QuickMeasure.cs) | `measure` mode: Stopwatch + `GC.GetAllocatedBytesForCurrentThread()`, 15 iterations, about 10 s |
| [src/ChangeTracking.Demo/ReadBenchmarks.cs](src/ChangeTracking.Demo/ReadBenchmarks.cs) | `bench` mode: BenchmarkDotNet with `[MemoryDiagnoser]` (the numbers to paste) |
| [tests/ChangeTracking.Tests/](tests/ChangeTracking.Tests/ChangeTrackerBehaviourTests.cs) | 14 xUnit tests that pin each behaviour (in-memory SQLite) |
| [evidence/](evidence/) | My run: demo output, quick measure on SQLite and SQL Server, and the BenchmarkDotNet report |

Each benchmark operation is **a new `DbContext` + read all 10,000 orders**, the same as one web request.

---

## Steps to run

Prerequisites: the .NET 10 SDK or newer (`dotnet --list-sdks`). Nothing else is needed for SQLite; the database file goes in `%TEMP%\changetracker-day10.db` and is recreated on every run.

```powershell
cd day-10\piece-1

# 1. Build and run the tests (14 tests, about 15 s)
dotnet test

# 2. The concept walkthrough: identity resolution, what is tracked, the bites, EF 10 ExecuteUpdate
dotnet run -c Release --project src/ChangeTracking.Demo -- demo

# 3. Quick timing/allocation table (about 10 s, rough numbers)
dotnet run -c Release --project src/ChangeTracking.Demo -- measure

# 4. The real measurement: BenchmarkDotNet + MemoryDiagnoser (about 5 min; ALWAYS -c Release)
dotnet run -c Release --project src/ChangeTracking.Demo -- bench
#    report: BenchmarkDotNet.Artifacts\results\ChangeTracking.Demo.ReadBenchmarks-report-github.md
#    just the two exercise variants, faster:   -- bench --filter *ReadBenchmarks.Tracking *ReadBenchmarks.AsNoTracking --job short
```

**On SQL Server** (for example the local SQL Server Express from Day 9). The demo creates and drops its own database, `ChangeTrackerDay10`:
```powershell
$env:DAY10_PROVIDER = "sqlserver"
# optional; this is the default:
# $env:DAY10_SQLSERVER = "Server=localhost\SQLEXPRESS;Database=ChangeTrackerDay10;Trusted_Connection=True;TrustServerCertificate=True"
dotnet run -c Release --project src/ChangeTracking.Demo -- measure
Remove-Item Env:DAY10_PROVIDER     # back to SQLite
```
Environment variables are used rather than CLI arguments because BenchmarkDotNet runs each benchmark in a **child process**. The child inherits the environment, but not our arguments.

---

## The exercise answer

### The two query variants ([ReadQueries.cs](src/ChangeTracking.Demo/ReadQueries.cs))
```csharp
// Variant 1: tracking (the default). Each of the 10,000 Orders gets an entry, a snapshot and an identity-map slot.
public static List<Order> Tracking(ShopContext db) =>
    db.Orders.ToList();

// Variant 2: no tracking. Rows are materialised straight into objects; nothing is recorded.
public static List<Order> NoTracking(ShopContext db) =>
    db.Orders.AsNoTracking().ToList();
```

### Timing/allocation difference: 10,000 rows, BenchmarkDotNet + MemoryDiagnoser
My run: i5-12500H, Windows 11, .NET 10.0.15, EF Core 10.0.16, SQLite ([full report](evidence/benchmark-sqlite.md)):

| Method | Mean | Ratio | Gen0 | Gen1 | Gen2 | **Allocated** | Alloc Ratio |
|---|---:|---:|---:|---:|---:|---:|---:|
| **Tracking** | **49.75 ms** | 1.00 | 1500 | 1000 | 400 | **11.37 MB** | 1.00 |
| **AsNoTracking** | **23.81 ms** | **0.49** | 594 | 375 | 125 | **4.99 MB** | **0.44** |
| Projection to DTO | 20.62 ms | 0.42 | 563 | 344 | 94 | 4.54 MB | 0.40 |

**AsNoTracking: about 2× faster (−52% time) and 56% fewer allocations (11.37 → 4.99 MB per read), with 2.5–3× fewer GC collections in every generation (Gen2: 400 → 125 per 1,000 reads).** A DTO projection is cheaper still, because it is untracked *and* reads fewer columns.

The same read on **SQL Server 2022 Express** (quick measure, [evidence/measure-sqlserver.txt](evidence/measure-sqlserver.txt)): 10.77 MB → **4.10 MB** (−62%), median 75.6 ms → **11.6 ms**. Stopwatch numbers are noisier; use the BenchmarkDotNet table for the headline.

### The graph read: where identity resolution changes the trade-off
| Method (10k orders + `Include(Customer)`) | Mean | Allocated | Customer objects | Tracked entries |
|---|---:|---:|---:|---:|
| Include, tracking | 86.77 ms | 14.92 MB | 100 | 10,100 |
| Include, AsNoTracking | 56.28 ms | 11.86 MB | **10,000** | 0 |
| Include, AsNoTrackingWithIdentityResolution | 89.66 ms | **18.43 MB** | 100 | 0 |

Observations:
- With `Include`, `AsNoTracking` still wins on time and memory, but it creates **10,000 copies** of 100 customers. If the caller compares references or changes "the" customer, that's a bug.
- `AsNoTrackingWithIdentityResolution` fixes the duplicates, but in this run it was **not cheaper than tracking**: it builds a throw-away identity map for the query. Use it for correctness (shared instances), not for speed.

### One line: when would I NOT use AsNoTracking
**When I'm going to change those entities and call `SaveChanges` in the same context (load → modify → save). The tracker is what turns my edits into an `UPDATE`. Without it the change is silently dropped (0 rows; demo §5), or I have to `Update()` the whole row, writing every column and risking the "already tracked" exception.**

---

## What the demo prints (my run, SQLite)

Full output: [evidence/demo-output.txt](evidence/demo-output.txt). Highlights:
```
1. tracked:     ReferenceEquals(a, b) = True   SQL commands = 2   tracked entries = 1
   re-query after in-memory edit: Name = "Edited in memory (not saved)"
   Find(1):     same instance = True   SQL commands still = 3 (Find checks the tracker first, no round-trip)
   AsNoTracking: ReferenceEquals(x1, x2) = False   tracked entries = 0
2. Include, tracked                              orders = 10,000   Customer objects =    100   tracked entries = 10,100
   Include, AsNoTracking                         orders = 10,000   Customer objects = 10,000   tracked entries =      0
   Include, AsNoTrackingWithIdentityResolution   orders = 10,000   Customer objects =    100   tracked entries =      0
3. ...Select(o => new OrderRow(...))           (DTO)                       tracked entries = 0
   ...Select(o => new { Order = o, o.Customer.Name }) (entity INSIDE a projection)  tracked entries = 5
5. no tracking: SaveChanges() wrote 0 row(s)   <- silently lost
   tracked:     SaveChanges() wrote 1 row(s)   (UPDATE only sets Email)
6. InvalidOperationException: The instance of entity type 'Customer' cannot be tracked because another instance with the same key value for {'Id'} is already being tracked.
8. tracked instance still says:     Name = "Customer 005"   state = Unchanged
   after db.Entry(c).Reload():      Name = "Renamed by ExecuteUpdate"
```

## Rules of thumb I'm taking away
1. **Read-only path → `AsNoTracking()`**, or better, **project to a DTO** (untracked, and fewer columns).
2. **Read-mostly context or service →** `UseQueryTrackingBehavior(NoTracking)` as the default, with `.AsTracking()` where you write.
3. **Load → modify → save → keep tracking.** That is what the tracker is for.
4. **No-tracking graphs** repeat shared rows. If you need shared instances, use `AsNoTrackingWithIdentityResolution()` or a projection.
5. **After `ExecuteUpdate`/`ExecuteDelete`**, don't trust tracked instances: `Reload()` them or use a new context.
6. Keep contexts **short-lived** (one per request or unit of work). A long-lived context keeps growing its tracker, and every `SaveChanges` gets slower.
