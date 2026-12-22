namespace GpuGamesBench.Api.Common;

public enum ServiceErrorKind
{
    None,
    BadRequest,
    Validation,
    NotFound,
    Conflict
}

public sealed class ServiceResult<T>
{
    public bool IsSuccess => ErrorKind == ServiceErrorKind.None;
    public T? Value { get; }
    public ServiceErrorKind ErrorKind { get; }
    public string? ErrorMessage { get; }
    public IDictionary<string, string[]>? ValidationErrors { get; }

    private ServiceResult(
        T? value,
        ServiceErrorKind errorKind,
        string? errorMessage = null,
        IDictionary<string, string[]>? validationErrors = null)
    {
        Value = value;
        ErrorKind = errorKind;
        ErrorMessage = errorMessage;
        ValidationErrors = validationErrors;
    }

    public static ServiceResult<T> Ok(T value) => new(value, ServiceErrorKind.None);

    public static ServiceResult<T> BadRequest(string message) =>
        new(default, ServiceErrorKind.BadRequest, message);

    public static ServiceResult<T> Validation(IDictionary<string, string[]> errors) =>
        new(default, ServiceErrorKind.Validation, validationErrors: errors);

    public static ServiceResult<T> NotFound(string message) =>
        new(default, ServiceErrorKind.NotFound, message);

    public static ServiceResult<T> Conflict(string message) =>
        new(default, ServiceErrorKind.Conflict, message);

    public IResult ToHttpResult(Func<T, IResult>? onSuccess = null) => ErrorKind switch
    {
        ServiceErrorKind.None => onSuccess is not null ? onSuccess(Value!) : Results.Ok(Value),
        ServiceErrorKind.BadRequest => Results.BadRequest(new { error = ErrorMessage }),
        ServiceErrorKind.Validation => Results.ValidationProblem(ValidationErrors!),
        ServiceErrorKind.NotFound => Results.NotFound(new { error = ErrorMessage }),
        ServiceErrorKind.Conflict => Results.Conflict(new { error = ErrorMessage }),
        _ => Results.Problem("Unexpected error.")
    };
}
