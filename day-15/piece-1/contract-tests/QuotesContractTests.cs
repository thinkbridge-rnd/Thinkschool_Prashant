using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace QuotesApi.ContractTests;

/// <summary>
/// Characterization tests: they pin what the Week-1 API really sends today, as raw JSON (never through the
/// API's own C# records, so renaming a record property fails here).
///
/// The bodies live in quotes-dashboard/src/testing/contract/*.json, and the Angular specs import those same
/// files. An API change therefore fails here first; re-recording then fails the Angular specs that relied on it.
/// Re-record on purpose with:  $env:RECORD_CONTRACT = '1'; dotnet test
/// </summary>
public sealed class QuotesContractTests(Week1Api api) : IClassFixture<Week1Api>
{
    private const string Json = "application/json";
    private const string ProblemJson = "application/problem+json";

    // ---------- GET /api/quotes?page=N&size=N ----------

    [Fact]
    public async Task List_is_a_paged_envelope_whose_items_are_id_author_text()
    {
        var response = await api.CreateClient().GetAsync("/api/quotes?page=1&size=2"); // no token: public to read
        await AssertBodyAsync(response, HttpStatusCode.OK, Json, "quotes-page.json");
    }

    [Fact]
    public async Task List_past_the_last_page_is_200_with_empty_items_not_404()
    {
        var response = await api.CreateClient().GetAsync("/api/quotes?page=99&size=2");
        await AssertBodyAsync(response, HttpStatusCode.OK, Json, "quotes-empty-page.json");
    }

    [Fact]
    public async Task List_with_bad_paging_is_400_ValidationProblemDetails()
    {
        var response = await api.CreateClient().GetAsync("/api/quotes?page=0&size=500");
        await AssertBodyAsync(response, HttpStatusCode.BadRequest, ProblemJson, "quotes-invalid-paging.400.json");
    }

    [Fact]
    public async Task A_500_is_a_ProblemDetails_body_labelled_application_json_not_problem_json()
    {
        // "abc" can't bind to int size. In Development that throws, and ExceptionMiddleware answers 500.
        var response = await api.CreateClient().GetAsync("/api/quotes?page=1&size=abc");
        await AssertBodyAsync(response, HttpStatusCode.InternalServerError, Json, "server-error.500.json");
    }

    // ---------- GET /api/quotes/{id} ----------

    [Fact]
    public async Task Detail_is_id_author_text()
    {
        var response = await api.CreateClient().GetAsync("/api/quotes/1");
        await AssertBodyAsync(response, HttpStatusCode.OK, Json, "quote.json");
    }

    [Fact]
    public async Task Missing_quote_is_404_with_an_EMPTY_body_not_ProblemDetails()
    {
        var response = await api.CreateClient().GetAsync("/api/quotes/999999");
        await AssertEmptyAsync(response, HttpStatusCode.NotFound);
    }

    // ---------- POST /api/quotes ----------

    [Fact]
    public async Task Create_is_201_with_the_quote_and_its_Location()
    {
        Assert.Equal("/api/quotes/1", api.CreatedResponse.Headers.Location?.ToString());
        await AssertBodyAsync(api.CreatedResponse, HttpStatusCode.Created, Json, "quote.json");
    }

    [Fact]
    public async Task Create_with_blank_fields_is_400_ValidationProblemDetails_keyed_by_field()
    {
        using var client = await api.SignedInClientAsync();
        var response = await client.PostAsJsonAsync("/api/quotes", new { author = "  ", text = "" });
        await AssertBodyAsync(response, HttpStatusCode.BadRequest, ProblemJson, "create-invalid.400.json");
    }

    [Fact]
    public async Task Create_without_a_token_is_401_with_an_EMPTY_body()
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/quotes", new { author = "A", text = "B" });
        await AssertEmptyAsync(response, HttpStatusCode.Unauthorized);
        Assert.Contains(response.Headers.WwwAuthenticate, challenge => challenge.Scheme == "Bearer");
    }

    // ---------- /api/auth ----------

    [Fact]
    public async Task Login_returns_snake_case_tokens()
    {
        var body = await api.LoginAsync();

        Assert.Equal(["access_token", "refresh_token", "expires_in"], body.EnumerateObject().Select(p => p.Name));
        Assert.Equal(JsonValueKind.String, body.GetProperty("access_token").ValueKind);
        Assert.Equal(JsonValueKind.String, body.GetProperty("refresh_token").ValueKind);
        Assert.Equal(900, body.GetProperty("expires_in").GetInt32()); // seconds; appsettings.json: 15 minutes
    }

    [Theory] // the same answer for both, so the page can't say which one was wrong
    [InlineData(Week1Api.Email, "wrong-password")]
    [InlineData("nobody@example.com", Week1Api.Password)]
    public async Task Login_with_bad_credentials_is_401_ProblemDetails(string email, string password)
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password });
        await AssertBodyAsync(response, HttpStatusCode.Unauthorized, ProblemJson, "login-rejected.401.json");
    }

    [Fact]
    public async Task Login_with_a_missing_password_is_400_ValidationProblemDetails()
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = Week1Api.Email, password = "" });
        await AssertBodyAsync(response, HttpStatusCode.BadRequest, ProblemJson, "login-invalid.400.json");
    }

    [Fact]
    public async Task Logout_is_204_and_the_old_access_token_stops_working()
    {
        var login = await api.LoginAsync();
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", login.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);

        var logout = await client.PostAsJsonAsync("/api/auth/logout",
            new { refresh_token = login.GetProperty("refresh_token").GetString() });

        await AssertEmptyAsync(logout, HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    // ---------- helpers ----------

    private static async Task AssertEmptyAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
    }

    private static async Task AssertBodyAsync(
        HttpResponseMessage response, HttpStatusCode status, string mediaType, string file)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);

        var actual = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        if (actual is JsonObject body && body.ContainsKey("traceId"))
            body["traceId"] = "(different on every request)";

        var path = Path.Combine(ContractFolder(), file);
        if (Environment.GetEnvironmentVariable("RECORD_CONTRACT") == "1")
            await File.WriteAllTextAsync(path, Pretty(actual) + "\n");

        var pinned = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        Assert.Equal(Pretty(pinned), Pretty(actual)); // names, values, types and order
    }

    private static string Pretty(JsonNode node) => node.ToJsonString(new JsonSerializerOptions
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    private static string ContractFolder([CallerFilePath] string thisFile = "") =>
        Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "quotes-dashboard", "src", "testing", "contract");
}
