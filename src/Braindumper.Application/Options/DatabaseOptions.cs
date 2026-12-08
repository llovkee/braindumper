namespace Braindumper.Application.Options;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public string ConnectionString { get; set; } = "Data Source=braindumper.db";

    public bool EnableWal { get; set; } = true;

    public int BusyTimeoutMs { get; set; } = 5000;
}
