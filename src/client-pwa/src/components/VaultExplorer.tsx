import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { MarkdownPreview } from './MarkdownPreview';
import { NoticeBar } from './NoticeBar';
import type { ApiClient } from '../services/apiClient';
import type {
  VaultGraphNodeDto,
  VaultGraphResponse,
  VaultNoteResponse,
  VaultSearchHitDto,
} from '../types/api';
import { formatDateTime, LINK_TYPE_LABELS } from '../utils/labels';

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
        setErrorMessage(error instanceof Error ? error.message : 'Błąd otwierania');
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
      setHits([]);
      return;
    }
    setIsSearching(true);
    setErrorMessage(null);
    try {
      const response = await api.searchVault(trimmed);
      setHits(response.hits);
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd wyszukiwania');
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
          style={{ flex: '1 1 200px' }}
          aria-label="Szukaj"
          placeholder="Szukaj..."
          value={query}
          onChange={(event) => setQuery(event.target.value)}
        />
        <button type="submit" className="btn btn--primary btn--sm" disabled={isSearching}>
          {isSearching ? 'Szukam...' : 'Szukaj'}
        </button>
      </form>

      {errorMessage ? <NoticeBar tone="warn" message={errorMessage} /> : null}

      <div className="vault-layout">
        <div className="panel stack-sm">
          <h3 className="micro-text">{hits.length > 0 ? 'Wyniki' : 'Notatki'}</h3>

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
              <span>{hit.title}</span>
              <span className="micro-text">{hit.snippet}</span>
              {hit.vaultRelativePath ? (
                <span className="mono-text">{hit.vaultRelativePath}</span>
              ) : null}
            </button>
          ))}

          {hits.length === 0 && browseNodes.length === 0 ? (
            <p className="muted-text">Brak notatek</p>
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
              <span>{node.title}</span>
              <span className="mono-text">{node.vaultRelativePath}</span>
            </button>
          ))}
        </div>

        <div className="panel stack-md">
          {isLoadingNote ? <p className="muted-text">Ładowanie...</p> : null}

          {!isLoadingNote && !note ? <p className="muted-text">Wybierz notatkę</p> : null}

          {!isLoadingNote && note ? (
            <>
              <div className="row-between">
                <span className="mono-text">{note.relativePath}</span>
                <span className="mono-text">{formatDateTime(note.lastModifiedAt)}</span>
              </div>

              <MarkdownPreview content={note.content} onOpenWikiLink={handleOpenWikiLink} />

              <div className="stack-sm">
                <h4 className="micro-text">Powiązania ({relatedLinks.length})</h4>
                {relatedLinks.length === 0 ? (
                  <p className="micro-text">Brak powiązań</p>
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
