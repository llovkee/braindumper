namespace Braindumper.Api.Configuration;

public sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    public bool Enabled { get; set; } = true;

    public int ForwardLimit { get; set; } = 2;

    public List<string> KnownProxies { get; } = [];

    public List<string> KnownNetworks { get; } = [];
}
