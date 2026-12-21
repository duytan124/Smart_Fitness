namespace SmartFitness.Core.Common;

public sealed record ApiErrorResponse(string Code, string Message, string TraceId);

public class DomainException : Exception
{
    public int StatusCode { get; }
    public string Code { get; }

    public DomainException(string code, string message, int statusCode = 400)
        : base(message)
    {
        Code = code;
        StatusCode = statusCode;
    }

    public DomainException(string code, string message, int statusCode, Exception innerException)
        : base(message, innerException)
    {
        Code = code;
        StatusCode = statusCode;
    }
}
