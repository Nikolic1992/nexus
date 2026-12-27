const examples: readonly (readonly [string, string])[] = [
  ['## Heading', 'A heading. ### makes a smaller one.'],
  ['**bold** and *italic*', 'Emphasis'],
  ['- item', 'A list. 1. makes a numbered one.'],
  ['[text](https://…)', 'A link to a website, a mailto: address or a page of NEXUS, such as /tickets/new'],
  ['`Ctrl + C`', 'Something to type or press. Three ` in a line before and after make a block.'],
  ['> text', 'A quote or a warning'],
];

/** The part of Markdown that articles use. It is documented in docs/adr/0012-knowledge-base.md as well. */
export function FormattingHelp() {
  return (
    <details className="text-sm">
      <summary className="w-fit cursor-pointer rounded-sm text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring">
        Formatting
      </summary>
      <dl className="mt-3 grid gap-x-4 gap-y-2 sm:grid-cols-[auto_minmax(0,1fr)]">
        {examples.map(([code, meaning]) => (
          <div key={code} className="contents">
            <dt>
              <code className="rounded-sm bg-muted px-1 py-0.5 font-mono text-xs">{code}</code>
            </dt>
            <dd className="text-muted-foreground">{meaning}</dd>
          </div>
        ))}
      </dl>
      <p className="mt-3 text-muted-foreground">
        An empty line starts a new paragraph. HTML and pictures do not work here.
      </p>
    </details>
  );
}
