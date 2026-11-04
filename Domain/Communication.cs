namespace Domain;

public record BrainDumpRequest(string RawInput, DateTime Timestamp);

public record BrainDumpResponse(bool IsSuccess, string Message);