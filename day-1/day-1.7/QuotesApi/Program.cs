// using QuotesApi.Extensions;
// using QuotesApi.Infrastructure;
// using QuotesApi.Middleware;
// using Microsoft.EntityFrameworkCore;

// var builder = WebApplication.CreateBuilder(args);
// builder.Services.AddInfrastructure(builder.Configuration);

// var app = builder.Build();

// app.UseMiddleware<ExceptionMiddleware>();
// app.MapQuoteEndpoints();

// // Apply all pending EF Core migrations before accepting requests.
// await using (var scope = app.Services.CreateAsyncScope())
// {
//     var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
//     await db.Database.MigrateAsync();
// }

// app.Run();


// New Update code....


using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using QuotesApi.Middleware;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

// Every error response is ProblemDetails (RFC 9457), including malformed request bodies.
builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseMiddleware<ExceptionMiddleware>();   // aggregate rule violation -> 400 ProblemDetails

app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
    await db.Database.MigrateAsync();
}

app.Run();
