using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace QuotesApi.Infrastructure;

/// <summary>
/// Builds <typeparamref name="TOptions"/> like the default factory (bind, configure, validate), but a
/// configuration reload that fails validation does not take the app down with it.
/// <list type="bullet">
/// <item>At startup there is no previous value: invalid settings throw, and ValidateOnStart stops the app.</item>
/// <item>After a reload with an invalid value (a typo saved in appsettings.json while the app runs), the
/// default factory throws on every read: IOptionsSnapshot in each request, IOptionsMonitor.CurrentValue
/// in singletons, so for example every login fails with 500. This factory logs the problem once and
/// keeps serving the last valid settings until the file is fixed.</item>
/// </list>
/// IOptions, IOptionsSnapshot and IOptionsMonitor all create their values through IOptionsFactory, so
/// this covers all three. Registered as a singleton, so the last valid value outlives each request.
/// </summary>
public sealed class LastKnownGoodOptionsFactory<TOptions> : IOptionsFactory<TOptions>
    where TOptions : class
{
    private readonly OptionsFactory<TOptions> _inner;
    private readonly ILogger<LastKnownGoodOptionsFactory<TOptions>> _logger;
    private readonly ConcurrentDictionary<string, TOptions> _lastValid = new();
    private readonly ConcurrentDictionary<string, string> _lastReportedFailure = new();

    public LastKnownGoodOptionsFactory(
        IEnumerable<IConfigureOptions<TOptions>> setups,
        IEnumerable<IPostConfigureOptions<TOptions>> postConfigures,
        IEnumerable<IValidateOptions<TOptions>> validations,
        ILogger<LastKnownGoodOptionsFactory<TOptions>> logger)
    {
        _inner = new OptionsFactory<TOptions>(setups, postConfigures, validations);
        _logger = logger;
    }

    public TOptions Create(string name)
    {
        try
        {
            var options = _inner.Create(name);
            _lastValid[name] = options;
            if (_lastReportedFailure.TryRemove(name, out _))
                _logger.LogInformation("{Options} is valid again; the new settings are in use", typeof(TOptions).Name);
            return options;
        }
        catch (OptionsValidationException ex) when (_lastValid.TryGetValue(name, out var lastValid))
        {
            // IOptionsSnapshot rebuilds the options in every request: report each distinct problem once.
            var failure = string.Join("; ", ex.Failures);
            if (!string.Equals(_lastReportedFailure.GetValueOrDefault(name), failure, StringComparison.Ordinal))
            {
                _lastReportedFailure[name] = failure;
                _logger.LogError(
                    "Reloaded {Options} settings are invalid and were ignored; the last valid settings stay in use. {Failures}",
                    typeof(TOptions).Name, failure);
            }
            return lastValid;
        }
    }
}
