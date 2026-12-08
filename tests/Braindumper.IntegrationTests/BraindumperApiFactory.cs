using Braindumper.Application.Abstractions;
using Braindumper.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Braindumper.IntegrationTests;

public sealed class BraindumperApiFactory : WebApplicationFactory<Program>
{
    private readonly bool _ownsTempRoot;
    private readonly string? _webRootPath;

    public BraindumperApiFactory(string? existingRootDirectory = null, string? webRootPath = null)
    {
        _webRootPath = string.IsNullOrWhiteSpace(webRootPath) ? null : Path.GetFullPath(webRootPath);
        if (string.IsNullOrWhiteSpace(existingRootDirectory))
        {
            TempRootPath = Path.Combine(
                Path.GetTempPath(),
                "braindumper-it-" + Guid.NewGuid().ToString("N"));
            _ownsTempRoot = true;
        }
        else
        {
            TempRootPath = Path.GetFullPath(existingRootDirectory);
            _ownsTempRoot = false;
        }

        Directory.CreateDirectory(TempRootPath);
        DatabasePath = Path.Combine(TempRootPath, "braindumper.db");
        VaultRootPath = Path.Combine(TempRootPath, "vault");
        Directory.CreateDirectory(VaultRootPath);
    }

    public string TempRootPath { get; }

    public string DatabasePath { get; }

    public string VaultRootPath { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment("Development");
        if (_webRootPath is not null)
        {
            builder.UseWebRoot(_webRootPath);
        }
        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            Dictionary<string, string?> overrides = new()
            {
                ["Database:ConnectionString"] = $"Data Source={DatabasePath}",
                ["Database:EnableWal"] = "true",
                ["Database:BusyTimeoutMs"] = "5000",
                ["Vault:RootPath"] = VaultRootPath,
                ["Surfacing:SchedulerIntervalMinutes"] = "60",
                ["ActionPlugins:EnableOsNotifications"] = "false",
                ["ActionPlugins:WebPush:Enabled"] = "false"
            };
            configBuilder.AddInMemoryCollection(overrides);
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<ILlmGateway>();
            services.AddSingleton<ILlmGateway, DeterministicFakeLlmGateway>();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
        {
            return;
        }

        SqliteConnection.ClearAllPools();
        if (_ownsTempRoot && Directory.Exists(TempRootPath))
        {
            try
            {
                Directory.Delete(TempRootPath, recursive: true);
            }
            catch (IOException)
            {
                // Best-effort cleanup of temp directory on teardown.
            }
        }
    }
}
