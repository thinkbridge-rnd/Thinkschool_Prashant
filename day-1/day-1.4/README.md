# Day 1.4: Refactor a god-method controller

An AI-generated legacy `OrderController` (one ~260-line `POST /api/orders` action) refactored into Controller / Service / Repository, **with the business logic kept and the two bugs fixed**. Tests run against the original first and fail there.

| Path | What it is |
|---|---|
| [PROMPT.md](PROMPT.md) | The exact prompt used to generate the original |
| [original/](original/) | The legacy app, **compiles and runs**. [original/OrderController.cs](original/OrderController.cs) is the generated controller, saved unchanged (310 lines) |
| [REFACTOR_NOTES.md](REFACTOR_NOTES.md) | 16 distinct smells with line numbers, consequence and fix, written before the refactor |
| [refactored/OrderManagement/](refactored/OrderManagement/) | The refactored API |
| [tests/LegacyOrders.CharacterizationTests/](tests/LegacyOrders.CharacterizationTests/) | 3 unit + 1 integration scenario run against the **original**. Expected to **fail** |
| [tests/OrderManagement.UnitTests/](tests/OrderManagement.UnitTests/) | The same 3 unit scenarios against the refactored `OrderService`. **Pass** |
| [tests/OrderManagement.IntegrationTests/](tests/OrderManagement.IntegrationTests/) | The same integration scenario through `WebApplicationFactory`. **Passes** |
| [evidence/](evidence/) | Saved output: tests red on the original, green on the refactor, and the same HTTP requests sent to both apps |

## The two bugs, before and after

| Bug | Original | Refactored |
|---|---|---|
| Off-by-one in the stock check (`>=` at L98) | Ordering all 4 keyboards in stock → **409 "Insufficient stock. Available: 4"** | **201**, stock goes to 0 |
| Null dereference on an unknown coupon (L147–148) | `"couponCode": "NOPE"` → **500** `NullReferenceException` | **400** "Coupon NOPE was not found." |
| Swallowed save (empty catch at L236–240) | Save fails → **200 "Order placed successfully", `orderId: 0`** | Exception is logged and the request fails (500); nothing half-saved |

The same normal order gets the **same price from both apps** (87.75), which shows the business rules were kept. See [evidence/03-same-requests-original-vs-refactored.txt](evidence/03-same-requests-original-vs-refactored.txt).

## Steps to run

Prerequisite: the **.NET 10 SDK** (`dotnet --list-sdks` shows a `10.0.x`). Run everything from `day-1\day-1.4`.

```powershell
cd day-1\day-1.4
```

### 1. Run the tests on the ORIGINAL (they should FAIL)

```powershell
dotnet test tests\LegacyOrders.CharacterizationTests
```

Expected: `Failed: 4, Passed: 0`. The messages show each bug:

- `Expected success, got HTTP 409 ... Available: 4` (off-by-one)
- `System.NullReferenceException ... OrderController.cs:line 148` (null dereference)
- `The database save failed but the API reported success (HTTP 200) ... "orderId":0` (swallowed save)
- `Expected 201, got 409` (integration)

### 2. Run the tests on the REFACTORED code (they should PASS)

```powershell
dotnet test tests\OrderManagement.UnitTests
dotnet test tests\OrderManagement.IntegrationTests
```

Expected: `Passed: 3` and `Passed: 1`.

### 3. Run the original app and try it

```powershell
dotnet run --project original --urls http://localhost:5199
```

In a second terminal:

```powershell
# off-by-one: all 4 keyboards in stock -> 409
curl.exe -s -w "  [HTTP %{http_code}]`n" -H "Content-Type: application/json" -d '{\"customerId\":1,\"items\":[{\"productId\":1,\"quantity\":4}],\"couponCode\":\"SAVE10\"}' http://localhost:5199/api/orders

# null dereference: unknown coupon -> 500
curl.exe -s -o NUL -w "[HTTP %{http_code}]`n" -H "Content-Type: application/json" -d '{\"customerId\":2,\"items\":[{\"productId\":2,\"quantity\":1}],\"couponCode\":\"NOPE\"}' http://localhost:5199/api/orders
```

Stop it with `Ctrl+C`. It creates `original\legacy-orders.db` (git-ignored). To reset the stock, stop the app and run `Remove-Item original\legacy-orders.db*`.

### 4. Run the refactored app and try the same requests

```powershell
dotnet run --project refactored\OrderManagement --urls http://localhost:5107
```

Send the same two `curl.exe` commands with port `5107`: you get **201** (total 86.40) and **400** (`Coupon NOPE was not found.`). Or open [refactored/OrderManagement/OrderManagement.http](refactored/OrderManagement/OrderManagement.http) in VS Code / Visual Studio and click **Send Request** on each case (normal order, exact stock, unknown coupon, unknown customer → 404, inactive customer → 403, invalid quantity → 400, GET by id).

It creates `refactored\OrderManagement\orders.db` (git-ignored). Once the 4 keyboards are sold, the same order gets 409 `Available: 0` (correct). To reset the stock, stop the app (Ctrl+C) and run `Remove-Item refactored\OrderManagement\orders.db*`.

### Seed data (both apps)

| Customers | Products | Coupons |
|---|---|---|
| 1 Asha Rao, **Gold**, active | 1 Mechanical Keyboard, 25.00, **stock 4** | `SAVE10` 10% off, min order 50 |
| 2 Ben Carter, Standard, active | 2 USB-C Hub, 40.00, stock 50 | `EXPIRED5` expired |
| 3 Chen Li, Silver, **inactive** | 3 Monitor Arm, 120.00, stock 10 | `BIG20` 20% off, min order 500, max 100 uses |
| | 4 Old Mouse, 15.00, **inactive** | |

## CI

[.github/workflows/day-1-4.yml](../../.github/workflows/day-1-4.yml) builds both apps, runs the refactored tests (must pass), and runs the tests on the original (**must fail**: the job breaks if they ever pass).

## Commit history

Each step is its own commit, so the order is visible in `git log -- day-1/day-1.4`:

1. Regenerate a compiling original from `PROMPT.md`
2. `REFACTOR_NOTES.md` (before touching the code)
3. Tests that **fail** on the original
4. The refactor; the same tests **pass**
5. CI and this README
