# Day 1.7: A second aggregate, `Collection`

A curated, named set of quotes a user owns. Added to the Quotes API next to the `Quote` aggregate.

## What is where

| Part | File |
|---|---|
| Aggregate root `Collection` (Id, Name, OwnerId, Items): private item list, exposed read-only; every change goes through `AddItem` / `RemoveItem` / `Rename` | [QuotesApi/Domain/Collection.cs](QuotesApi/Domain/Collection.cs) |
| Value object `CollectionItem` (QuoteId, AddedAt): immutable `record` | [QuotesApi/Domain/ValueObjects/CollectionItem.cs](QuotesApi/Domain/ValueObjects/CollectionItem.cs) |
| Domain exceptions: `CollectionRuleViolationException` (a broken invariant) and `CollectionItemNotFoundException` | [QuotesApi/Domain/CollectionExceptions.cs](QuotesApi/Domain/CollectionExceptions.cs) |
| `ICollectionRepository` (GetById, Add, Update, Delete) + EF Core implementation | [QuotesApi/Infrastructure/ICollectionRepository.cs](QuotesApi/Infrastructure/ICollectionRepository.cs), [CollectionRepository.cs](QuotesApi/Infrastructure/CollectionRepository.cs) |
| EF mapping: `OwnsMany` → `CollectionItems` table, key (CollectionId, QuoteId), field access to `_items` | [QuotesApi/Infrastructure/QuotesDbContext.cs](QuotesApi/Infrastructure/QuotesDbContext.cs) |
| Endpoints: create, read, add quote, remove quote | [QuotesApi/Extensions/CollectionEndpointExtensions.cs](QuotesApi/Extensions/CollectionEndpointExtensions.cs) |
| Exception → ProblemDetails mapping (rule violated → **400**, item not in collection → **404**) | [QuotesApi/Middleware/ExceptionMiddleware.cs](QuotesApi/Middleware/ExceptionMiddleware.cs) |
| Recorded curl output | [evidence/curl-output.txt](evidence/curl-output.txt) |

## Invariants (enforced only by the aggregate)

| Rule | Broken by | Response |
|---|---|---|
| Name is required, 3–80 characters after trimming | `new Collection(...)`, `Rename(...)` | **400** ProblemDetails, `errors.name` |
| No duplicate QuoteIds | `AddItem(quoteId)` with a quote already in the collection | **400** ProblemDetails, `errors.quoteId` |
| At most 50 items | `AddItem` on a full collection | **400** ProblemDetails, `errors.items` |
| OwnerId and QuoteId > 0 | constructor / `AddItem` | **400** ProblemDetails |

The endpoints do **not** check these rules and do **not** catch exceptions. They call `collection.AddItem(request.QuoteId)`; if a rule breaks, the aggregate throws `CollectionRuleViolationException` and `ExceptionMiddleware` turns it into a 400 ProblemDetails in one place. "Not found" cases (collection, quote, or quote not in the collection) return **404 ProblemDetails**. No endpoint returns an anonymous `{ error }` object any more.

## Endpoints

| Method | Route | Success | Errors |
|---|---|---|---|
| `POST` | `/api/collections` | 201 + collection | 400 ProblemDetails |
| `GET` | `/api/collections/{id}` | 200 + collection | 404 ProblemDetails |
| `POST` | `/api/collections/{id}/items` | 200 + collection | 400 ProblemDetails (duplicate / full), 404 ProblemDetails (collection or quote not found) |
| `DELETE` | `/api/collections/{id}/items/{quoteId}` | 204 | 404 ProblemDetails |

## The exercise: add the same quote twice → 400 ProblemDetails

```
> '{"quoteId":1}' | curl.exe -s -i -X POST http://localhost:5235/api/collections/1/items -H "Content-Type: application/json" --data-binary '@-'
HTTP/1.1 400 Bad Request
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Collection rule violated","status":400,"detail":"Quote 1 is already in this collection.","instance":"/api/collections/1/items","errors":{"quoteId":["Quote 1 is already in this collection."]},"traceId":"00-712f0f5cec75020b0c1218434d71f773-6caa9a9599bba0ef-02"}
```

All 11 requests (create, add, duplicate, bad name, unknown quote, unknown collection, remove, read) are in [evidence/curl-output.txt](evidence/curl-output.txt).

## Steps to run

Needs the .NET SDK that the project targets (`net11.0`, see `QuotesApi.csproj`). Use two terminals.

**Terminal 1**: start the API (it applies the EF migrations on startup):

```powershell
cd D:\thinkSchool\day-1\day-1.7
dotnet run --project QuotesApi --urls http://localhost:5235
```

The database is `QuotesApi\quotes.db`. To start from an empty database (quote and collection ids start at 1), stop the API and run `Remove-Item QuotesApi\quotes.db*` first. This deletes your local test data.

**Terminal 2**: send the requests. The JSON is piped into `curl.exe` (`--data-binary '@-'`), so it needs no escaping and works in Windows PowerShell 5.1 and PowerShell 7.

```powershell
# 1. a quote to put in the collection -> 201
'{"author":"Marcus Aurelius","text":"The impediment to action advances action."}' | curl.exe -s -w "  [HTTP %{http_code}]`n" -X POST http://localhost:5235/api/quotes -H "Content-Type: application/json" --data-binary '@-'

# 2. create a collection -> 201
'{"name":"Stoic favourites","ownerId":7}' | curl.exe -s -w "  [HTTP %{http_code}]`n" -X POST http://localhost:5235/api/collections -H "Content-Type: application/json" --data-binary '@-'

# 3. add quote 1 -> 200
'{"quoteId":1}' | curl.exe -s -w "  [HTTP %{http_code}]`n" -X POST http://localhost:5235/api/collections/1/items -H "Content-Type: application/json" --data-binary '@-'

# 4. add quote 1 AGAIN -> 400 ProblemDetails (shows the headers too)
'{"quoteId":1}' | curl.exe -s -i -X POST http://localhost:5235/api/collections/1/items -H "Content-Type: application/json" --data-binary '@-'

# 5. name too short -> 400 ProblemDetails
'{"name":"ab","ownerId":7}' | curl.exe -s -w "  [HTTP %{http_code}]`n" -X POST http://localhost:5235/api/collections -H "Content-Type: application/json" --data-binary '@-'

# 6. remove quote 1 -> 204, then read the collection -> 200
curl.exe -s -w "  [HTTP %{http_code}]`n" -X DELETE http://localhost:5235/api/collections/1/items/1
curl.exe -s -w "  [HTTP %{http_code}]`n" http://localhost:5235/api/collections/1
```

If your database already had data, use the ids the responses give you instead of `1`. A malformed JSON body returns **400 ProblemDetails** too (not 500).
