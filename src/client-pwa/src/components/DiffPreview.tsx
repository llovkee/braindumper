export interface DiffPreviewProps {
  diff: string;
}

function resolveLineClass(line: string): string {
  if (line.startsWith('+++') || line.startsWith('---') || line.startsWith('@@')) {
    return 'diff-line diff-line--meta';
  }
  if (line.startsWith('+')) {
    return 'diff-line diff-line--add';
  }
  if (line.startsWith('-')) {
    return 'diff-line diff-line--del';
  }
  return 'diff-line';
}

export function DiffPreview({ diff }: DiffPreviewProps) {
  const lines = diff.split('\n');

  return (
    <pre className="diff-block" aria-label="Podgląd zmian reguły">
      {lines.map((line, index) => (
        <span key={`${index}-${line.slice(0, 12)}`} className={resolveLineClass(line)}>
          {line || ' '}
        </span>
      ))}
    </pre>
  );
}
