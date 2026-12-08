using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Braindumper.Application.Pipeline;

public sealed class AtomPersistenceStep
{
    private readonly IVaultFileSystem _vaultFileSystem;
    private readonly IThoughtAtomRepository _atomRepository;
    private readonly ILlmGateway _llmGateway;
    private readonly IClock _clock;
    private readonly AiOptions _aiOptions;
    private readonly ILogger<AtomPersistenceStep> _logger;

    public AtomPersistenceStep(
        IVaultFileSystem vaultFileSystem,
        IThoughtAtomRepository atomRepository,
        ILlmGateway llmGateway,
        IClock clock,
        IOptions<AiOptions>? aiOptions = null,
        ILogger<AtomPersistenceStep>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(vaultFileSystem);
        ArgumentNullException.ThrowIfNull(atomRepository);
        ArgumentNullException.ThrowIfNull(llmGateway);
        ArgumentNullException.ThrowIfNull(clock);

        _vaultFileSystem = vaultFileSystem;
        _atomRepository = atomRepository;
        _llmGateway = llmGateway;
        _clock = clock;
        _aiOptions = aiOptions?.Value ?? new AiOptions();
        _logger = logger ?? NullLogger<AtomPersistenceStep>.Instance;
    }

    public async Task<Result<IReadOnlyList<ThoughtAtom>>> ExecuteAsync(
        IReadOnlyList<ThoughtAtom> atoms,
        PipelineContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(atoms);
        ArgumentNullException.ThrowIfNull(context);

        List<ThoughtAtom> persisted = new(atoms.Count);

        foreach (ThoughtAtom atom in atoms)
        {
            Result persistSingle = await PersistSingleAtomAsync(atom, context.RelatedNotes, cancellationToken);
            if (persistSingle.IsFailure)
            {
                return Result<IReadOnlyList<ThoughtAtom>>.Failure(persistSingle.Error);
            }

            persisted.Add(atom);
        }

        return Result<IReadOnlyList<ThoughtAtom>>.Success(persisted);
    }

    private async Task<Result> PersistSingleAtomAsync(
        ThoughtAtom atom,
        IReadOnlyList<SemanticSearchMatch> relatedNotes,
        CancellationToken cancellationToken)
    {
        List<SemanticSearchMatch> validMatches = relatedNotes
            .Where(match => match.AtomId != Guid.Empty && match.AtomId != atom.Id)
            .ToList();
        List<string> linkedTitles = validMatches.Select(m => m.Title).ToList();

        Result<VaultNote> vaultResult = await WriteToVaultAsync(atom, linkedTitles, cancellationToken);
        if (vaultResult.IsFailure)
        {
            return Result.Failure(vaultResult.Error);
        }

        Result<VaultLocation> locationResult = VaultLocation.Create(
            vaultResult.Value.RelativePath,
            VaultAtomFormatter.BuildAnchorId(atom.Id),
            vaultResult.Value.ContentHash);

        if (locationResult.IsFailure)
        {
            return Result.Failure(locationResult.Error);
        }

        DateTimeOffset now = _clock.UtcNow;
        atom.UpdateVaultLocation(locationResult.Value, now);

        Result atomSave = await _atomRepository.UpsertAsync(atom, cancellationToken);
        if (atomSave.IsFailure)
        {
            return atomSave;
        }

        await PersistLinksAsync(atom, validMatches, now, cancellationToken);
        await TryPersistEmbeddingAsync(atom, cancellationToken);
        return Result.Success();
    }

    private Task<Result<VaultNote>> WriteToVaultAsync(
        ThoughtAtom atom,
        List<string> linkedTitles,
        CancellationToken cancellationToken)
    {
        string relativePath = VaultAtomFormatter.ResolveRelativePath(atom);

        if (atom.Kind == AtomKind.Reflection)
        {
            string section = VaultAtomFormatter.FormatJournalSection(atom, linkedTitles);
            return _vaultFileSystem.AppendToNoteAtomicAsync(relativePath, section, cancellationToken);
        }

        string noteContent = VaultAtomFormatter.FormatStandaloneNote(atom, linkedTitles);
        return _vaultFileSystem.WriteNoteAtomicAsync(relativePath, noteContent, cancellationToken: cancellationToken);
    }

    private async Task PersistLinksAsync(
        ThoughtAtom atom,
        List<SemanticSearchMatch> relatedNotes,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (relatedNotes.Count == 0)
        {
            return;
        }

        List<AtomLink> links = [];
        foreach (SemanticSearchMatch match in relatedNotes)
        {
            double confidence = Math.Clamp(match.CombinedScore, 0.1, 1.0);
            Result<AtomLink> created = AtomLink.Create(
                atom.Id,
                match.AtomId,
                AtomLinkType.RelatesTo,
                confidence,
                now);

            if (created.IsSuccess)
            {
                links.Add(created.Value);
            }
        }

        if (links.Count > 0)
        {
            await _atomRepository.AddLinksAsync(links, cancellationToken);
        }
    }

    private async Task TryPersistEmbeddingAsync(ThoughtAtom atom, CancellationToken cancellationToken)
    {
        string embeddingText = $"{atom.Title}\n{atom.NormalizedContent}";
        Result<float[]> embeddingResult = await _llmGateway.GenerateEmbeddingAsync(embeddingText, cancellationToken);

        if (embeddingResult.IsFailure)
        {
            PipelineLog.EmbeddingGenerationSkipped(_logger, atom.Id, embeddingResult.Error.Code);
            return;
        }

        string modelName = ResolveEmbeddingModelName();
        await _atomRepository.UpsertEmbeddingAsync(atom.Id, embeddingResult.Value, modelName, cancellationToken);
    }

    private string ResolveEmbeddingModelName()
    {
        if (string.Equals(_aiOptions.DefaultProvider, "OpenAI", StringComparison.OrdinalIgnoreCase)
            && _aiOptions.Providers.OpenAI.Enabled)
        {
            return _aiOptions.Providers.OpenAI.EmbeddingModel;
        }

        return _aiOptions.Providers.Ollama.EmbeddingModel;
    }
}
