using Braindumper.Application.Abstractions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Infrastructure.Persistence;

namespace Braindumper.Api.Infrastructure;

internal sealed class BraindumperStartupInitializer : IHostedService
{
    private static readonly IReadOnlyList<RuleUpsertRequest> DefaultStartupRules =
    [
        new(
            Name: "Mikrokroki przy wysokim tarciu",
            TriggerDescription: "Zadanie ma wysokie tarcie aktywacyjne (ActivationFriction=High) lub niejasny cel.",
            Instructions: "Generuj konkretny 2-minutowy krok startowy (MicroStep).",
            ChangeSummary: "Domyślna reguła startowa."),
        new(
            Name: "Ochrona przed przeciążeniem",
            TriggerDescription: "Energia to Overwhelmed lub OverloadScore >= 0.75.",
            Instructions: "Ogranicz listę do 1-2 najprostszych kroków i wstrzymaj powtórki SM-2.",
            ChangeSummary: "Domyślna reguła startowa."),
        new(
            Name: "Zachowanie sygnału emocjonalnego",
            TriggerDescription: "Zrzut zawiera sygnały emocjonalne lub napięcie.",
            Instructions: "Zachowaj metadane afektywne (valence, arousal) oraz rozdziel obserwacje i emocje w refleksjach.",
            ChangeSummary: "Domyślna reguła startowa.")
    ];

    private readonly SqliteSchemaInitializer _schemaInitializer;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BraindumperStartupInitializer> _logger;

    public BraindumperStartupInitializer(
        SqliteSchemaInitializer schemaInitializer,
        IServiceScopeFactory scopeFactory,
        ILogger<BraindumperStartupInitializer> logger)
    {
        ArgumentNullException.ThrowIfNull(schemaInitializer);
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(logger);

        _schemaInitializer = schemaInitializer;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken) =>
        InitializeAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _schemaInitializer.InitializeAsync(cancellationToken);
        await SeedDefaultRulesIdempotentlyAsync(cancellationToken);
    }

    private async Task SeedDefaultRulesIdempotentlyAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IUserProfileRepository profileRepository = scope.ServiceProvider.GetRequiredService<IUserProfileRepository>();
        IRuleManagementService ruleManagementService = scope.ServiceProvider.GetRequiredService<IRuleManagementService>();

        int seededCount = 0;
        foreach (RuleUpsertRequest ruleRequest in DefaultStartupRules)
        {
            AdaptationRule? existing = await profileRepository.GetRuleByNameAsync(ruleRequest.Name, cancellationToken);
            if (existing is not null)
            {
                continue;
            }

            Result<AdaptationRule> applied = await ruleManagementService.ApplyApprovedUpsertAsync(ruleRequest, cancellationToken);
            if (applied.IsSuccess)
            {
                seededCount++;
            }
            else
            {
                ApiLog.DefaultRuleSeedFailed(_logger, ruleRequest.Name, applied.Error.Code, applied.Error.Message);
            }
        }

        ApiLog.DefaultRulesSeeded(_logger, seededCount);
    }
}
