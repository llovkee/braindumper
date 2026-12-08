namespace Braindumper.Api.Configuration;

public sealed class ApiCorsOptions
{
    public const string SectionName = "Cors";
    public const string PolicyName = "BraindumperFrontend";

    public List<string> AllowedOrigins { get; } = [];

    public bool AllowCredentials { get; set; }
}
