using Braindumper.Api.Infrastructure;
using Braindumper.Api.Mapping;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;

namespace Braindumper.Api.Endpoints;

internal static class ActionEndpoints
{
    private const int DefaultLimit = 100;
    private const int MaxLimit = 200;

    public static IEndpointRouteBuilder MapActionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/api/actions");

        group.MapGet(string.Empty, GetActionsAsync);
        group.MapPost("/{id:guid}/approve", ApproveActionAsync);
        group.MapPost("/{id:guid}/reject", RejectActionAsync);
        group.MapPut("/policies/{actionType}", UpdateAutonomyPolicyAsync);

        return endpoints;
    }

    private static async Task<IResult> GetActionsAsync(
        ActionProposalStatus? status,
        int? limit,
        IActionProposalRepository proposalRepository,
        CancellationToken cancellationToken)
    {
        int effectiveLimit = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        IReadOnlyList<ActionProposal> proposals = await proposalRepository.GetByStatusAsync(
            status,
            effectiveLimit,
            cancellationToken);

        return Results.Ok(proposals.Select(ApiContractMapper.ToActionProposalDto).ToList());
    }

    private static async Task<IResult> ApproveActionAsync(
        Guid id,
        ApproveActionRequest? request,
        IAutonomyPolicyEngine autonomyPolicyEngine,
        CancellationToken cancellationToken)
    {
        Result<ActionProposal> approved = await autonomyPolicyEngine.ApproveAndExecuteAsync(id, cancellationToken);
        if (approved.IsFailure)
        {
            return ApiResultMapper.ToProblem(approved.Error);
        }

        if (request?.UpdatePolicyTo is { } requestedLevel)
        {
            Result<AutonomyPolicy> policyUpdate = await autonomyPolicyEngine.UpdatePolicyLevelAsync(
                approved.Value.ActionType,
                requestedLevel,
                cancellationToken);
            if (policyUpdate.IsFailure)
            {
                return ApiResultMapper.ToProblem(policyUpdate.Error);
            }
        }

        return Results.Ok(ApiContractMapper.ToActionProposalDto(approved.Value));
    }

    private static async Task<IResult> RejectActionAsync(
        Guid id,
        RejectActionRequest? request,
        IAutonomyPolicyEngine autonomyPolicyEngine,
        CancellationToken cancellationToken)
    {
        Result<ActionProposal> rejected = await autonomyPolicyEngine.RejectAsync(id, request?.Reason, cancellationToken);
        return ApiResultMapper.ToResult(rejected, proposal => Results.Ok(ApiContractMapper.ToActionProposalDto(proposal)));
    }

    private static async Task<IResult> UpdateAutonomyPolicyAsync(
        ActionType actionType,
        UpdateAutonomyPolicyRequest request,
        IAutonomyPolicyEngine autonomyPolicyEngine,
        CancellationToken cancellationToken)
    {
        Result<AutonomyPolicy> updated = await autonomyPolicyEngine.UpdatePolicyLevelAsync(
            actionType,
            request.Level,
            cancellationToken);
        return ApiResultMapper.ToResult(updated, policy => Results.Ok(ApiContractMapper.ToAutonomyPolicyDto(policy)));
    }
}
