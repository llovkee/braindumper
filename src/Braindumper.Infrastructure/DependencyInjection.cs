using Braindumper.Application.Abstractions;
using Braindumper.Application.Actions;
using Braindumper.Application.Adaptation;
using Braindumper.Application.Options;
using Braindumper.Application.Pipeline;
using Braindumper.Application.Surfacing;
using Braindumper.Infrastructure.Actions;
using Braindumper.Infrastructure.AI;
using Braindumper.Infrastructure.Persistence;
using Braindumper.Infrastructure.Realtime;
using Braindumper.Infrastructure.Time;
using Braindumper.Infrastructure.Vault;
using Braindumper.Infrastructure.Workers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Braindumper.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBraindumperApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<ICognitiveStateEstimator, CognitiveStateEstimator>();

        services.AddScoped<IRuleManagementService, RuleManagementService>();
        services.AddScoped<IActionExecutionService, ActionExecutionService>();
        services.AddScoped<IAutonomyPolicyEngine, AutonomyPolicyEngine>();
        services.AddScoped<IProfileSynthesisService, ProfileSynthesisService>();
        services.AddScoped<ISurfacingEngine, SurfacingEngine>();

        services.AddScoped<AtomDecompositionStep>();
        services.AddScoped<AtomEnrichmentStep>();
        services.AddScoped<AtomPersistenceStep>();
        services.AddScoped<ActionPlanningStep>();
        services.AddScoped<ICognitivePipeline, CognitivePipeline>();

        return services;
    }

    public static IServiceCollection AddBraindumperInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        BindOptions(services, configuration);
        RegisterCoreInfrastructure(services);
        RegisterPersistence(services);
        RegisterAiAndActions(services);
        RegisterWorkers(services);

        return services;
    }

    private static void BindOptions(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AiOptions>().Bind(configuration.GetSection(AiOptions.SectionName));
        services.AddOptions<DatabaseOptions>().Bind(configuration.GetSection(DatabaseOptions.SectionName));
        services.AddOptions<VaultOptions>().Bind(configuration.GetSection(VaultOptions.SectionName));
        services.AddOptions<SurfacingOptions>().Bind(configuration.GetSection(SurfacingOptions.SectionName));
        services.AddOptions<ActionPluginsOptions>().Bind(configuration.GetSection(ActionPluginsOptions.SectionName));
    }

    private static void RegisterCoreInfrastructure(IServiceCollection services)
    {
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddSingleton<IDumpProcessingSignal, DumpProcessingSignal>();
        services.TryAddSingleton<IRealtimeEventPublisher, InMemoryRealtimeEventPublisher>();
        services.AddSingleton<IVaultFileSystem, SandboxVaultFileSystem>();
        services.AddSingleton<VaultMarkdownFormatter>();
    }

    private static void RegisterPersistence(IServiceCollection services)
    {
        services.AddSingleton<SqliteConnectionFactory>();
        services.AddSingleton<SqliteSchemaInitializer>();

        services.AddScoped<IThoughtDumpRepository, SqliteThoughtDumpRepository>();
        services.AddScoped<IThoughtAtomRepository, SqliteThoughtAtomRepository>();
        services.AddScoped<IActionProposalRepository, SqliteActionProposalRepository>();
        services.AddScoped<IUserProfileRepository, SqliteUserProfileRepository>();
        services.AddScoped<IPushSubscriptionRepository, SqlitePushSubscriptionRepository>();
        services.AddScoped<ISemanticSearchService, HybridSemanticSearchService>();
    }

    private static void RegisterAiAndActions(IServiceCollection services)
    {
        services.AddHttpClient(HybridLlmClientFactory.OllamaHttpClientName);
        services.AddHttpClient(CalendarActionPlugin.CalDavHttpClientName);
        services.AddHttpClient(WebhookActionPlugin.HttpClientName);
        services.AddHttpClient(WebPushDispatcher.HttpClientName);

        services.AddSingleton<ILlmClientFactory, HybridLlmClientFactory>();
        services.AddSingleton<ILlmGateway, HybridLlmGateway>();

        services.AddSingleton<IProcessRunner, SafeProcessRunner>();
        services.AddScoped<IWebPushDispatcher, WebPushDispatcher>();

        services.AddScoped<IActionPlugin, CalendarActionPlugin>();
        services.AddScoped<IActionPlugin, OsNotificationPlugin>();
        services.AddScoped<IActionPlugin, LocalScriptPlugin>();
        services.AddScoped<IActionPlugin, WebhookActionPlugin>();
        services.AddScoped<IActionPluginRegistry, ActionPluginRegistry>();
    }

    private static void RegisterWorkers(IServiceCollection services)
    {
        services.AddHostedService<DumpProcessingWorker>();
        services.AddHostedService<SurfacingSchedulerWorker>();
        services.AddHostedService<ProfileSynthesisWorker>();
    }
}
