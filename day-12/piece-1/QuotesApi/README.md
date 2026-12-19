# Day 12 — Read Models + CQRS-lite

## 1. Objective

The objective of this task is to implement **CQRS-lite (Command Query Responsibility Segregation)** in the Quotes API by separating read operations from write operations.

Reads and writes have different responsibilities:

- **Write operations:** Validate input, create domain objects, and save changes to the database.
- **Read operations:** Retrieve data and return it in a format suitable for the client or screen.

The implementation uses separate command and query paths with MediatR and Entity Framework Core.

This is a lightweight CQRS implementation. It does not use event sourcing, separate databases, microservices, or a message broker.

---

## 2. What Is CQRS?

CQRS stands for **Command Query Responsibility Segregation**.

It is an architectural pattern that separates operations that change application state from operations that retrieve information.

### Command

A command represents an action that changes application data.

Examples:
- Create a quote.
- Update a quote.
- Delete a quote.

In this project:

`CreateQuoteCommand`

It sends the quote creation request to its handler.

### Query

A query represents an operation that retrieves information without changing application state.

Examples:
- Get all quotes.
- Get a quote by ID.
- Get quotes with author information.

In this project:

`GetQuotesQuery`

It requests quote data from the database.

### Command vs Query

| Feature | Command | Query |
|---|---|---|
| Purpose | Change data | Retrieve data |
| Database operation | Insert, update, delete | Select |
| Changes application state | Yes | No |
| Example | CreateQuoteCommand | GetQuotesQuery |
| Handler | CreateQuoteCommandHandler | GetQuotesQueryHandler |
| Result | QuoteCreationResult | List of QuoteReadModel |

---

## 3. Architecture

The implementation follows two separate paths.

### Write Flow

```text
Client Request
     |
     v
CreateQuoteCommand
     |
     v
MediatR
     |
     v
CreateQuoteCommandHandler
     |
     v
IQuoteFactory
     |
     v
Validation and Quote Creation
     |
     v
IQuoteRepository
     |
     v
SQL Server Database
     |
     v
QuoteCreationResult
```

### Read Flow

```text
Client Request
     |
     v
GET /api/quotes/read-model
     |
     v
GetQuotesQuery
     |
     v
MediatR
     |
     v
GetQuotesQueryHandler
     |
     v
Entity Framework Core
     |
     v
LINQ Projection (Select)
     |
     v
QuoteReadModel
     |
     v
JSON Response
```

The write and read paths have different responsibilities, even though they use the same database.

---

## 4. Project Structure

The main files involved in this task are:

```text
QuotesApi/
|
|-- Commands/
|   |-- CreateQuoteCommand.cs
|   |-- CreateQuoteCommandHandler.cs
|
|-- Queries/
|   |-- GetQuotesQuery.cs
|   |-- GetQuotesQueryHandler.cs
|
|-- DTOs/
|   |-- QuoteReadModel.cs
|
|-- Models/
|   |-- Quote.cs
|
|-- Repositories/
|   |-- IQuoteRepository.cs
|   |-- QuoteRepository.cs
|
|-- Services/
|   |-- IQuoteFactory.cs
|   |-- QuoteFactory.cs
|   |-- QuoteCreationResult.cs
|
|-- Data/
|   |-- QuotesDbContext.cs
|
|-- Extensions/
|   |-- QuoteEndpointExtensions.cs
|
|-- Program.cs
|
|-- README.md
```

---

## 5. Write Side Implementation

### 5.1 CreateQuoteCommand.cs

The command represents a request to create a new quote.

```csharp
using MediatR;
using QuotesApi.Services;

namespace QuotesApi.Commands;

public record CreateQuoteCommand(
    string? Author,
    string? Text,
    string? OwnerId
) : IRequest<QuoteCreationResult>;
```

**Explanation:**

- `CreateQuoteCommand` contains the information required to create a quote.
- `IRequest<QuoteCreationResult>` tells MediatR the expected response type.
- The command itself does not perform database operations.

### 5.2 CreateQuoteCommandHandler.cs

The handler contains the write-side business flow.

```csharp
using MediatR;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Commands;

public class CreateQuoteCommandHandler
    : IRequestHandler<CreateQuoteCommand, QuoteCreationResult>
{
    private readonly IQuoteFactory _quoteFactory;
    private readonly IQuoteRepository _repository;
    private readonly ILogger<CreateQuoteCommandHandler> _logger;

    public CreateQuoteCommandHandler(
        IQuoteFactory quoteFactory,
        IQuoteRepository repository,
        ILogger<CreateQuoteCommandHandler> logger)
    {
        _quoteFactory = quoteFactory;
        _repository = repository;
        _logger = logger;
    }

    public async Task<QuoteCreationResult> Handle(
        CreateQuoteCommand request,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "CreateQuoteCommandHandler started for author {Author}",
            request.Author);

        // Validate input and create the Quote.
        var creation = _quoteFactory.Create(
            request.Author,
            request.Text,
            request.OwnerId);

        // Return validation errors without saving.
        if (!creation.IsSuccess)
        {
            _logger.LogWarning(
                "Quote creation failed validation.");

            return creation;
        }

        // Save the valid Quote.
        var createdQuote = await _repository.AddAsync(
            creation.Quote!,
            cancellationToken);

        _logger.LogInformation(
            "Quote created successfully with ID {QuoteId}",
            createdQuote.Id);

        return QuoteCreationResult.Success(createdQuote);
    }
}
```

**Responsibilities:**

1. Receive the command.
2. Use `IQuoteFactory` to validate the input.
3. Create a valid Quote object.
4. Return validation errors if the input is invalid.
5. Save the quote through the repository.
6. Return the creation result.

The handler does not directly manage database queries or duplicate the domain validation logic.

---

## 6. Read Side Implementation

### 6.1 GetQuotesQuery.cs

The query represents a request to retrieve quote information.

```csharp
using MediatR;
using QuotesApi.DTOs;

namespace QuotesApi.Queries;

public record GetQuotesQuery
    : IRequest<List<QuoteReadModel>>;
```

**Explanation:**

- It represents a read-only request.
- It does not modify database records.
- It specifies that the response will be a list of `QuoteReadModel` objects.

### 6.2 GetQuotesQueryHandler.cs

The query handler retrieves data and projects it into the read model.

```csharp
using MediatR;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.DTOs;

namespace QuotesApi.Queries;

public class GetQuotesQueryHandler
    : IRequestHandler<GetQuotesQuery, List<QuoteReadModel>>
{
    private readonly QuotesDbContext _context;

    public GetQuotesQueryHandler(QuotesDbContext context)
    {
        _context = context;
    }

    public async Task<List<QuoteReadModel>> Handle(
        GetQuotesQuery request,
        CancellationToken cancellationToken)
    {
        return await _context.Quotes
            .AsNoTracking()
            .OrderByDescending(q => q.CreatedAt)
            .Select(q => new QuoteReadModel(
                q.Id,
                q.Text,
                q.AuthorId,
                q.Author.Name,
                q.CreatedAt
            ))
            .ToListAsync(cancellationToken);
    }
}
```

**Responsibilities:**

1. Retrieve quotes from the database.
2. Avoid unnecessary change tracking.
3. Sort records by creation date.
4. Project the required information into `QuoteReadModel`.
5. Include the author's name using the relationship.
6. Return the results asynchronously.

---

## 7. Read Model — QuoteReadModel.cs

A read model represents the data shape required by the client.

```csharp
namespace QuotesApi.DTOs;

public record QuoteReadModel(
    int Id,
    string Text,
    int AuthorId,
    string AuthorName,
    DateTime CreatedAt
);
```

The read model includes `AuthorName` along with the quote information.

The database stores quotes and authors in related tables. The read model combines the required information into one response.

### Example response

```json
[
  {
    "id": 20001,
    "text": "Learning CQRS with MediatR",
    "authorId": 2,
    "authorName": "Sample Author",
    "createdAt": "2026-12-19T08:30:00"
  }
]
```

The values above are illustrative.

---

## 8. Endpoint Integration

The read endpoint is registered in `QuoteEndpointExtensions.cs`.

```csharp
group.MapGet("/read-model", async (
    ISender sender,
    CancellationToken cancellationToken) =>
{
    var quotes = await sender.Send(
        new GetQuotesQuery(),
        cancellationToken);

    return Results.Ok(quotes);
});
```

**Endpoint:**

`GET /api/quotes/read-model`

The endpoint sends the query through MediatR. MediatR dispatches it to `GetQuotesQueryHandler`, which retrieves and returns the projected data.

The write endpoint also uses MediatR to dispatch `CreateQuoteCommand` to `CreateQuoteCommandHandler`.

---

## 9. New Concepts Introduced

### 9.1 CQRS

CQRS separates commands that change data from queries that retrieve data.

**Why it is useful:**

- Separates read and write responsibilities.
- Makes code easier to understand.
- Allows read and write operations to evolve independently.
- Helps maintain a cleaner application architecture.

### 9.2 MediatR

MediatR is a .NET library that implements the mediator pattern.

It allows different parts of an application to communicate through requests and handlers.

Instead of directly calling a handler, the endpoint sends a request through MediatR.

Example:

```csharp
var quotes = await sender.Send(
    new GetQuotesQuery(),
    cancellationToken);
```

MediatR locates and executes the appropriate handler.

**Benefits:**

- Reduces direct dependencies between endpoints and handlers.
- Separates request handling from endpoint code.
- Provides a consistent request/response mechanism.

### 9.3 Projection

Projection means selecting only the required data and transforming it into another object or data structure.

In this project:

```csharp
.Select(q => new QuoteReadModel(
    q.Id,
    q.Text,
    q.AuthorId,
    q.Author.Name,
    q.CreatedAt
))
```

Instead of retrieving complete database entities, EF Core selects the fields required by the read model.

**Benefits:**

- Retrieves only required columns.
- Reduces unnecessary data transfer.
- Produces client-ready data.
- Avoids loading complete entity objects when they are not needed.

### 9.4 DTO — Data Transfer Object

A DTO is an object used to transfer data between different application layers or between an API and its client.

`QuoteReadModel` acts as the read-side DTO in this implementation.

It contains the required quote information and author name without exposing the entire database entity.

### 9.5 AsNoTracking()

Entity Framework Core normally tracks entities retrieved from the database so that it can detect changes and persist them later.

For read-only operations, change tracking is unnecessary.

```csharp
.AsNoTracking()
```

**Benefits:**

- Avoids unnecessary change-tracking overhead.
- Can reduce memory usage.
- Is suitable for read-only queries.

### 9.6 LINQ

LINQ stands for Language Integrated Query.

It allows developers to query collections and databases using C# syntax.

Example:

```csharp
_context.Quotes
    .OrderByDescending(q => q.CreatedAt)
    .Select(q => new QuoteReadModel(...))
```

EF Core translates the LINQ expression into SQL.

### 9.7 INNER JOIN

A JOIN combines related data from multiple database tables.

The read-model query accesses:

- `Quotes`
- `Authors`

The relationship is used to retrieve `AuthorName` together with each quote.

The generated SQL observed during testing was:

```sql
SELECT
    [q].[Id],
    [q].[Text],
    [q].[AuthorId],
    [a].[Name],
    [q].[CreatedAt]
FROM [Quotes] AS [q]
INNER JOIN [Authors] AS [a]
    ON [q].[AuthorId] = [a].[Id]
ORDER BY [q].[CreatedAt] DESC;
```

This confirms that EF Core translates the projection into SQL that joins the related tables.

### 9.8 CancellationToken

A CancellationToken allows an asynchronous operation to be cancelled when cancellation is requested.

In this implementation:

```csharp
.ToListAsync(cancellationToken);
```

The cancellation token is passed to EF Core so the database operation can respond to cancellation.

---

## 10. SQL Testing and Data Verification

The following SQL was used to inspect authors, insert a test quote, and retrieve quote information with author details.

```sql
USE QuotesDay11Task2;
GO

SELECT Id, Name
FROM Authors
ORDER BY Id;

INSERT INTO Quotes
(
    Text,
    AuthorId,
    CreatedAt
)
VALUES
(
    'Learning CQRS with MediatR using Claude and ChatGPT. Also using Gemini.',
    2,
    GETUTCDATE()
);
GO

SELECT
    q.Id,
    q.Text,
    a.Name AS AuthorName,
    q.CreatedAt
FROM Quotes q
INNER JOIN Authors a
    ON q.AuthorId = a.Id
ORDER BY q.Id DESC;
```

**Purpose:**

- Check existing authors.
- Insert a sample quote using an existing AuthorId.
- Verify that the quote is stored.
- Retrieve quote information together with its author's name.

**Important:** Direct SQL insertion is only supporting database verification. It bypasses the application's command handler, factory, and repository. It is not an end-to-end test of the CQRS write path.

---

## 11. Testing and Verification

### Read Endpoint

Endpoint:

`GET http://localhost:5159/api/quotes/read-model`

Observed result:

- HTTP status: `200 OK`
- Quote records returned successfully.
- Response contains `Id`, `Text`, `AuthorId`, `AuthorName`, and `CreatedAt`.
- EF Core generated SQL containing an `INNER JOIN` between `Quotes` and `Authors`.

### SQL Verification

The generated SQL was observed in the application logs:

```sql
SELECT [q].[Id], [q].[Text], [q].[AuthorId],
       [a].[Name], [q].[CreatedAt]
FROM [Quotes] AS [q]
INNER JOIN [Authors] AS [a]
    ON [q].[AuthorId] = [a].[Id]
ORDER BY [q].[CreatedAt] DESC;
```

This verifies the read-side projection and relationship query.

### Build

Run:

```powershell
dotnet build
```

### Run the API

```powershell
dotnet run
```

The API uses the existing project configuration and SQL Server database.

---

## 12. What Became Simpler After Separating Read and Write Operations?

Before separation, read and write responsibilities can become mixed in the same application logic.

After introducing CQRS-lite:

- The command handler focuses on validation and saving data.
- The query handler focuses on retrieving and projecting data.
- The read model contains only the information needed by the client.
- The two paths can be maintained and optimized independently.

**Main learning:**

By separating commands and queries, the write side became responsible for validation and saving normalized data, while the read side became responsible for retrieving screen-ready projected data. This made the code easier to understand, maintain, and optimize independently.

---

## 13. CQRS-lite vs Full CQRS

| CQRS-lite in this project | Full CQRS architecture |
|---|---|
| Separate command and query handlers | Separate command and query models |
| Same SQL Server database | May use separate read and write databases |
| Same application | May use separate services |
| MediatR dispatches requests | May use messaging infrastructure |
| No event sourcing | May be combined with event sourcing |

This implementation uses CQRS principles without introducing unnecessary architectural complexity.

---

## 14. Final Summary

In this task, CQRS-lite was implemented in the Quotes API using MediatR and Entity Framework Core.

The write side uses `CreateQuoteCommand` and `CreateQuoteCommandHandler` to validate and save quote information through the existing factory and repository.

The read side uses `GetQuotesQuery` and `GetQuotesQueryHandler` to retrieve quote data and project it into `QuoteReadModel`.

The read endpoint returns quote details together with author names using an EF Core projection and SQL JOIN.

The implementation demonstrates separation of concerns, request handling with MediatR, read-model projection, DTOs, asynchronous database operations, and read-only query optimization.

**Day 12 — Read Models + CQRS-lite: Implementation completed.**