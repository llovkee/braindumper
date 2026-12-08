import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { MarkdownPreview } from './MarkdownPreview';
import { StatusBanner } from './StatusBanner';
import type { ApiClient } from '../services/apiClient';
import type {
  VaultGraphNodeDto,
  VaultGraphResponse,
  VaultNoteResponse,
  VaultSearchHitDto,
} from '../types/api';
import { formatCalmDateTime, LINK_TYPE_LABELS } from '../utils/labels';

export interface VaultExplorerProps {
  api: ApiClient;
}

interface RelatedNodeLink {
  node: VaultGraphNodeDto;
  relation: string;
}

export function VaultExplorer({ api }: VaultExplorerProps) {
  const [query, setQuery] = useState('');
  const [hits, setHits] = useState<VaultSearchHitDto[]>([]);
  const [graph, setGraph] = useState<VaultGraphResponse | null>(null);
  const [selectedPath, setSelectedPath] = useState<string | null>(null);
  const [selectedAtomId, setSelectedAtomId] = useState<string | null>(null);
  const [note, setNote] = useState<VaultNoteResponse | null>(null);
  const [isSearching, setIsSearching] = useState(false);
  const [isLoadingNote, setIsLoadingNote] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  useEffect(() => {
    void api
      .getVaultGraph()
      .then((data) => setGraph(data))
      .catch(() => {
        // Vault graph is optional context; search still works independently.
      });
  }, [api]);

  const openNote = useCallback(
    async (relativePath: string, atomId: string | null) => {
      setSelectedPath(relativePath);
      setSelectedAtomId(atomId);
      setIsLoadingNote(true);
      setErrorMessage(null);
      try {
        const loaded = await api.getVaultNote(relativePath);
        setNote(loaded);
      } catch (error) {
        setNote(null);
        setErrorMessage(
          error instanceof Error ? error.message : 'Nie udało się otworzyć notatki z Vault.',
        );
      } finally {
        setIsLoadingNote(false);
      }
    },
    [api],
  );

  async function handleSearch(event: FormEvent<HTMLFormElement>): Promise<void> {
    event.preventDefault();
    const trimmed = query.trim();
    if (!trimmed) {
      return;
    }
    setIsSearching(true);
    setErrorMessage(null);
    try {
      const response = await api.searchVault(trimmed);
      setHits(response.hits);
    } catch (error) {
      setErrorMessage(
        error instanceof Error ? error.message : 'Wyszukiwanie w Vault nie powiodło się.',
      );
    } finally {
      setIsSearching(false);
    }
  }

  function handleOpenWikiLink(targetTitle: string): void {
    const match = graph?.nodes.find(
      (node) => node.title.toLowerCase() === targetTitle.toLowerCase() && node.vaultRelativePath,
    );
    if (match?.vaultRelativePath) {
      void openNote(match.vaultRelativePath, match.atomId);
      return;
    }
    setQuery(targetTitle);
    void api
      .searchVault(targetTitle)
      .then((res) => setHits(res.hits))
      .catch(() => undefined);
  }

  const relatedLinks: RelatedNodeLink[] = (() => {
    if (!graph || !selectedAtomId) {
      return [];
    }
    const nodeById = new Map(graph.nodes.map((node) => [node.atomId, node]));
    const links: RelatedNodeLink[] = [];
    for (const edge of graph.edges) {
      if (edge.sourceAtomId === selectedAtomId) {
        const target = nodeById.get(edge.targetAtomId);
        if (target) {
          links.push({ node: target, relation: LINK_TYPE_LABELS[edge.linkType] });
        }
      } else if (edge.targetAtomId === selectedAtomId) {
        const source = nodeById.get(edge.sourceAtomId);
        if (source) {
          links.push({ node: source, relation: LINK_TYPE_LABELS[edge.linkType] });
        }
      }
    }
    return links;
  })();

  const browseNodes = hits.length > 0 ? [] : (graph?.nodes ?? []).filter((n) => n.vaultRelativePath);

  return (
    <div className="stack-md">
      <form className="row-wrap" onSubmit={(event) => void handleSearch(event)}>
        <input
          type="search"
          className="text-input"
          style={{ flex: '1 1 220px' }}
          aria-label="Szukaj w notatkach Vault"
          placeholder="Szukaj w notatkach Markdown (FTS5 + semantyka)…"
          value={query}
          onChange={(event) => setQuery(event.target.value)}
        />
        <button type="submit" className="btn btn--primary" disabled={isSearching}>
          {isSearching ? 'Szukanie…' : 'Szukaj'}
        </button>
      </form>

      {errorMessage ? <StatusBanner tone="warm" message={errorMessage} /> : null}

      <div className="vault-layout">
        <div className="card stack-sm">
          <h3 className="sub-heading">{hits.length > 0 ? 'Wyniki wyszukiwania' : 'Notatki w Vault'}</h3>

          {hits.map((hit) => (
            <button
              key={hit.atomId}
              type="button"
              className={`list-btn${
                selectedPath && hit.vaultRelativePath === selectedPath ? ' list-btn--active' : ''
              }`}
              disabled={!hit.vaultRelativePath}
              onClick={() =>
                hit.vaultRelativePath && void openNote(hit.vaultRelativePath, hit.atomId)
              }
            >
              <strong>{hit.title}</strong>
              <span className="micro-text">{hit.snippet}</span>
              {hit.vaultRelativePath ? (
                <span className="micro-text">{hit.vaultRelativePath}</span>
              ) : null}
            </button>
          ))}

          {hits.length === 0 && browseNodes.length === 0 ? (
            <p className="muted-text">Wpisz frazę, aby przeszukać notatki w Vault.</p>
          ) : null}

          {browseNodes.slice(0, 15).map((node) => (
            <button
              key={node.atomId}
              type="button"
              className={`list-btn${
                selectedPath && node.vaultRelativePath === selectedPath ? ' list-btn--active' : ''
              }`}
              onClick={() =>
                node.vaultRelativePath && void openNote(node.vaultRelativePath, node.atomId)
              }
            >
              <strong>{node.title}</strong>
              <span className="micro-text">{node.vaultRelativePath}</span>
            </button>
          ))}
        </div>

        <div className="card stack-md">
          {isLoadingNote ? <p className="muted-text">Otwieranie notatki…</p> : null}

          {!isLoadingNote && !note ? (
            <p className="muted-text">Wybierz notatkę z listy, aby zobaczyć podgląd Markdown i powiązania.</p>
          ) : null}

          {!isLoadingNote && note ? (
            <>
              <div className="row-between">
                <strong>{note.relativePath}</strong>
                <span className="micro-text">
                  Zmieniono: {formatCalmDateTime(note.lastModifiedAt)}
                </span>
              </div>

              <MarkdownPreview content={note.content} onOpenWikiLink={handleOpenWikiLink} />

              <div className="stack-sm">
                <h4 className="sub-heading">Powiązania ({relatedLinks.length})</h4>
                {relatedLinks.length === 0 ? (
                  <p className="micro-text">Brak zarejestrowanych powiązań dla tej notatki.</p>
                ) : (
                  <div className="row-wrap">
                    {relatedLinks.map((link) => (
                      <button
                        key={`${link.node.atomId}-${link.relation}`}
                        type="button"
                        className="btn btn--sm btn--soft"
                        disabled={!link.node.vaultRelativePath}
                        onClick={() =>
                          link.node.vaultRelativePath &&
                          void openNote(link.node.vaultRelativePath, link.node.atomId)
                        }
                      >
                        {link.relation}: {link.node.title}
                      </button>
                    ))}
                  </div>
                )}
              </div>
            </>
          ) : null}
        </div>
      </div>
    </div>
  );
}
