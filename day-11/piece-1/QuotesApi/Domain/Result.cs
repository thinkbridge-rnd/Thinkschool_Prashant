namespace QuotesApi.Domain;

/// <summary>A broken business rule, keyed by the field it concerns.</summary>
public sealed record DomainError(string Field, string Message);

/// <summary>Either a value or the domain errors that prevented creating it.</summary>
public sealed class Result<T>
{
    private Result(T? value, IReadOnlyList<DomainError> errors)
    {
        Value = value;
        Errors = errors;
    }

    public T? Value { get; }
    public IReadOnlyList<DomainError> Errors { get; }
    public bool IsSuccess => Errors.Count == 0;

    public static Result<T> Success(T value) => new(value, []);
    public static Result<T> Failure(IReadOnlyList<DomainError> errors) => new(default, errors);
}
