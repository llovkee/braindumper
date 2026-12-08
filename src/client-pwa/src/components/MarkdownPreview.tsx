import { Fragment, type ReactNode } from 'react';

export interface MarkdownPreviewProps {
  content: string;
  onOpenWikiLink?: (targetTitle: string) => void;
}

function stripFrontmatter(markdown: string): string {
  if (!markdown.startsWith('---\n') && !markdown.startsWith('---\r\n')) {
    return markdown;
  }
  const endMarker = markdown.indexOf('\n---', 4);
  if (endMarker === -1) {
    return markdown;
  }
  return markdown.slice(endMarker + 4).trimStart();
}

function renderInline(text: string, onOpenWikiLink?: (target: string) => void): ReactNode[] {
  const pattern = /(\[\[[^\]]+\]\]|`[^`]+`|\*\*[^*]+\*\*)/g;
  const parts = text.split(pattern);

  return parts.map((part, idx) => {
    if (part.startsWith('[[') && part.endsWith(']]')) {
      const target = part.slice(2, -2).trim();
      if (onOpenWikiLink) {
        return (
          <button
            key={idx}
            type="button"
            className="wikilink-btn"
            onClick={() => onOpenWikiLink(target)}
          >
            {target}
          </button>
        );
      }
      return (
        <span key={idx} className="pill pill--violet">
          {target}
        </span>
      );
    }
    if (part.startsWith('`') && part.endsWith('`')) {
      return <code key={idx}>{part.slice(1, -1)}</code>;
    }
    if (part.startsWith('**') && part.endsWith('**')) {
      return <strong key={idx}>{part.slice(2, -2)}</strong>;
    }
    return <Fragment key={idx}>{part}</Fragment>;
  });
}

export function MarkdownPreview({ content, onOpenWikiLink }: MarkdownPreviewProps) {
  const body = stripFrontmatter(content).replace(/<!--[\s\S]*?-->/g, '').trim();
  const lines = body.split(/\r?\n/);
  const blocks: ReactNode[] = [];

  let i = 0;
  while (i < lines.length) {
    const line = lines[i] ?? '';

    if (line.trim().length === 0) {
      i += 1;
      continue;
    }

    if (line.startsWith('```')) {
      const codeLines: string[] = [];
      i += 1;
      while (i < lines.length && !(lines[i] ?? '').startsWith('```')) {
        codeLines.push(lines[i] ?? '');
        i += 1;
      }
      i += 1;
      blocks.push(
        <pre key={`code-${i}`}>
          <code>{codeLines.join('\n')}</code>
        </pre>,
      );
      continue;
    }

    if (line.startsWith('### ')) {
      blocks.push(<h3 key={`h3-${i}`}>{renderInline(line.slice(4), onOpenWikiLink)}</h3>);
      i += 1;
      continue;
    }
    if (line.startsWith('## ')) {
      blocks.push(<h2 key={`h2-${i}`}>{renderInline(line.slice(3), onOpenWikiLink)}</h2>);
      i += 1;
      continue;
    }
    if (line.startsWith('# ')) {
      blocks.push(<h1 key={`h1-${i}`}>{renderInline(line.slice(2), onOpenWikiLink)}</h1>);
      i += 1;
      continue;
    }

    if (line.startsWith('> ')) {
      blocks.push(
        <blockquote key={`bq-${i}`}>{renderInline(line.slice(2), onOpenWikiLink)}</blockquote>,
      );
      i += 1;
      continue;
    }

    if (line.startsWith('- ') || line.startsWith('* ')) {
      const listItems: string[] = [];
      while (
        i < lines.length &&
        ((lines[i] ?? '').startsWith('- ') || (lines[i] ?? '').startsWith('* '))
      ) {
        listItems.push((lines[i] ?? '').slice(2));
        i += 1;
      }
      blocks.push(
        <ul key={`ul-${i}`}>
          {listItems.map((item, itemIdx) => (
            <li key={itemIdx}>{renderInline(item, onOpenWikiLink)}</li>
          ))}
        </ul>,
      );
      continue;
    }

    blocks.push(<p key={`p-${i}`}>{renderInline(line, onOpenWikiLink)}</p>);
    i += 1;
  }

  return <div className="markdown-preview">{blocks}</div>;
}
