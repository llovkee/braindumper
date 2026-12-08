using Braindumper.Api.Infrastructure;
using Braindumper.Api.Mapping;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Api.Endpoints;

internal static class VaultEndpoints
{
    private const int DefaultSearchTopK = 10;
    private const int MaxSearchTopK = 50;
    private const int DefaultGraphNodeLimit = 200;
    private const int MaxGraphNodeLimit = 500;
    private const int MaxGraphEdgeLimit = 500;

    private static readonly AtomLifecycleState[] GraphNodeStates =
    [
        AtomLifecycleState.Active,
        AtomLifecycleState.Deferred,
        AtomLifecycleState.Completed
    ];

    public static IEndpointRouteBuilder MapVaultEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/api/vault");

        group.MapGet("/search", SearchVaultAsync);
        group.MapGet("/notes/{*path}", GetVaultNoteAsync);
        group.MapGet("/graph", GetVaultGraphAsync);

        return endpoints;
    }

    private static async Task<IResult> SearchVaultAsync(
        string? q,
        int? topK,
        ISemanticSearchService searchService,
        ILlmGateway llmGateway,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return Results.Ok(new VaultSearchResponse(string.Empty, []));
        }

        string trimmedQuery = q.Trim();
        int effectiveTopK = Math.Clamp(topK ?? DefaultSearchTopK, 1, MaxSearchTopK);

        Result<float[]> embeddingResult = await llmGateway.GenerateEmbeddingAsync(trimmedQuery, cancellationToken);
        float[]? queryEmbedding = embeddingResult.IsSuccess ? embeddingResult.Value : null;

        IReadOnlyList<SemanticSearchMatch> matches = await searchService.SearchHybridAsync(
            trimmedQuery,
            queryEmbedding,
            effectiveTopK,
            cancellationToken);

        return Results.Ok(ApiContractMapper.ToVaultSearchResponse(trimmedQuery, matches));
    }

    private static async Task<IResult> GetVaultNoteAsync(
        string path,
        IVaultFileSystem vaultFileSystem,
        CancellationToken cancellationToken)
    {
        string decodedPath = Uri.UnescapeDataString(path);
        Result<VaultNote> noteResult = await vaultFileSystem.ReadNoteAsync(decodedPath, cancellationToken);
        return ApiResultMapper.ToResult(noteResult, note => Results.Ok(ApiContractMapper.ToVaultNoteResponse(note)));
    }

    private static async Task<IResult> GetVaultGraphAsync(
        int? limit,
        IThoughtAtomRepository atomRepository,
        CancellationToken cancellationToken)
    {
        int effectiveLimit = Math.Clamp(limit ?? DefaultGraphNodeLimit, 1, MaxGraphNodeLimit);
        IReadOnlyList<ThoughtAtom> atoms = await atomRepository.GetByLifecycleStatesAsync(
            GraphNodeStates,
            effectiveLimit,
            cancellationToken);
        IReadOnlyList<AtomLink> links = await atomRepository.GetAllLinksAsync(MaxGraphEdgeLimit, cancellationToken);

        return Results.Ok(ApiContractMapper.ToVaultGraphResponse(atoms, links));
    }
}
