namespace ExamPlannerServer.Contracts;

// Thrown by services when a request breaks a rule; controllers turn it into an ApiError response.
public class ApiException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;

    public ApiError ToError() => new(Code, Message);
}
