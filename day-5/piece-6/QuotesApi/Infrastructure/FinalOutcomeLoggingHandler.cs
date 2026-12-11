namespace QuotesApi.Infrastructure;

/// <summary>
/// Day 5 Piece 6, "never silently swallow failures". Sits OUTSIDE the resilience pipeline, so it sees
/// only the final result, after every retry: an exception (all attempts failed, total timeout, circuit
/// open) or a non-success status (e.g. a 400 that is not worth retrying) is logged as an Error.
/// It never handles anything: the exception is rethrown and the response returned unchanged.
/// <para>
/// Why it is needed: a caller may hide the failure. The JWT bearer handler, for one, turns "signing keys
/// could not be downloaded" into a plain 401 with an IDX10500 message logged at Information level only.
/// </para>
/// </summary>
public sealed class FinalOutcomeLoggingHandler(string clientName, ILogger logger) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError(
                    "HTTP {Client}: {Method} {Url} failed with {StatusCode} after {ElapsedMs} ms (retries included)",
                    clientName, request.Method, Redact(request.RequestUri), (int)response.StatusCode,
                    (int)TimeProvider.System.GetElapsedTime(started).TotalMilliseconds);
            }
            return response;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // the CALLER cancelled (e.g. the client disconnected): not a dependency failure
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "HTTP {Client}: {Method} {Url} failed after {ElapsedMs} ms (retries included): {Error}",
                clientName, request.Method, Redact(request.RequestUri),
                (int)TimeProvider.System.GetElapsedTime(started).TotalMilliseconds, ex.Message);
            throw;
        }
    }

    /// <summary>Scheme, host and path only: a query string could carry a key or token.</summary>
    private static string? Redact(Uri? uri) => uri?.GetLeftPart(UriPartial.Path);
}
