using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;

namespace Braindumper.Application.Abstractions;

public sealed record ActionValidationResult(bool IsValid, string? ErrorMessage = null)
{
    public static ActionValidationResult Valid() => new(true, null);

    public static ActionValidationResult Invalid(string errorMessage) => new(false, errorMessage);
}

public sealed record ActionExecutionResult(bool Succeeded, string Summary, string? OutputJson = null);

public interface IActionPlugin
{
    ActionType ActionType { get; }

    AutonomyLevel DefaultAutonomy { get; }

    Task<ActionValidationResult> ValidateAsync(ActionProposal proposal, CancellationToken cancellationToken = default);

    Task<Result<ActionExecutionResult>> ExecuteAsync(ActionProposal proposal, CancellationToken cancellationToken = default);
}
