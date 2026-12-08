namespace Braindumper.Application.Options;

public sealed class ActionPluginsOptions
{
    public const string SectionName = "ActionPlugins";

    public bool EnableOsNotifications { get; set; } = true;

    public CalendarPluginOptions Calendar { get; } = new();

    public Dictionary<string, WebhookEndpointOptions> AllowedWebhooks { get; } = new(StringComparer.OrdinalIgnoreCase);

    public LocalScriptPluginOptions LocalScripts { get; } = new();

    public WebPushOptions WebPush { get; } = new();
}

public sealed class CalendarPluginOptions
{
    public string IcsOutputSubdirectory { get; set; } = ".system/calendar";

    public string? CalDavEndpoint { get; set; }

    public string? CalDavUsername { get; set; }

    public string CalDavPasswordEnv { get; set; } = "BRAINDUMPER_CALDAV_PASSWORD";
}

public sealed class WebhookEndpointOptions
{
    public string Endpoint { get; set; } = string.Empty;

    public string Method { get; set; } = "POST";

    public string? AuthHeaderName { get; set; }

    public string? AuthHeaderValueEnv { get; set; }

    public int TimeoutSeconds { get; set; } = 10;
}

public sealed class LocalScriptPluginOptions
{
    public bool Enabled { get; set; } = true;

    public string ManifestRelativePath { get; set; } = ".system/scripts/manifest.json";

    public int TimeoutSeconds { get; set; } = 15;
}

public sealed class WebPushOptions
{
    public bool Enabled { get; set; }

    public string Subject { get; set; } = "mailto:local@braindumper.invalid";

    public string? VapidPublicKey { get; set; }

    public string VapidPrivateKeyEnv { get; set; } = "BRAINDUMPER_VAPID_PRIVATE_KEY";
}
