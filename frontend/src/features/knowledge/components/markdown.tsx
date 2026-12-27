import { ExternalLinkIcon } from 'lucide-react';
import { createContext, type ReactNode, use } from 'react';
import ReactMarkdown, { type Components, type Options } from 'react-markdown';
import { Link } from 'react-router';
import { safeAddress } from '../safe-address';

/** What an article can contain. Whatever else Markdown knows is left out, and its text stays. */
const allowed = [
  ...['h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'p', 'br', 'hr', 'strong', 'em'],
  ...['ul', 'ol', 'li', 'a', 'code', 'pre', 'blockquote', 'img'],
];

const components: Components = {
  // The title of the page is above all of them.
  h1: ({ children }) => <Heading>{children}</Heading>,
  h2: ({ children }) => <Heading>{children}</Heading>,
  h3: ({ children }) => <Subheading>{children}</Subheading>,
  h4: ({ children }) => <Subheading>{children}</Subheading>,
  h5: ({ children }) => <Subheading>{children}</Subheading>,
  h6: ({ children }) => <Subheading>{children}</Subheading>,
  ul: ({ children }) => <ul className="list-disc space-y-1.5 pl-6">{children}</ul>,
  ol: ({ children, start }) => (
    <ol start={start} className="list-decimal space-y-1.5 pl-6">
      {children}
    </ol>
  ),
  li: ({ children }) => <li className="pl-1 marker:text-muted-foreground [&>*+*]:mt-1.5">{children}</li>,
  hr: () => <hr />,
  blockquote: ({ children }) => (
    <blockquote className="space-y-3 border-l-2 pl-4 text-muted-foreground">{children}</blockquote>
  ),
  code: ({ children }) => (
    <code className="rounded-sm bg-muted px-1 py-0.5 font-mono text-[0.9em] [pre_&]:bg-transparent [pre_&]:p-0">
      {children}
    </code>
  ),
  pre: ({ children }) => (
    <pre className="rounded-md border bg-muted p-3 text-sm whitespace-pre-wrap">{children}</pre>
  ),
  a: ({ children, href = '' }) => <SafeLink address={href}>{children}</SafeLink>,
  // A picture from elsewhere would tell its server who reads this, and when.
  img: ({ alt }) => alt,
};

/** Nesting that no article needs. Thousands of levels would bring the browser down. */
const MAX_DEPTH = 50;

interface Node {
  type: string;
  value?: string;
  children?: Node[];
}

/** HTML between two paragraphs is text like any other, so it gets a paragraph of its own. */
function setHtmlApart() {
  return (tree: Node) => {
    tree.children = tree.children?.map((node) =>
      node.type === 'html' ? { type: 'paragraph', children: [{ type: 'text', value: node.value }] } : node,
    );
  };
}

function refuseDeepNesting() {
  return (tree: Node) => {
    const open: [Node, number][] = [[tree, 0]];
    for (let next = open.pop(); next; next = open.pop()) {
      const [node, depth] = next;
      if (depth > MAX_DEPTH) throw new Error('This text is nested too deeply.');
      for (const child of node.children ?? []) open.push([child, depth + 1]);
    }
  };
}

const options: Options = {
  allowedElements: allowed,
  unwrapDisallowed: true,
  components,
  remarkPlugins: [refuseDeepNesting, setHtmlApart],
  // Links are checked where they are made.
  urlTransform: (address) => address,
};

/**
 * Shows what somebody typed. The text is hostile until proven otherwise: it becomes React elements from a
 * fixed list and never HTML, so a tag in it is shown as the characters it is made of.
 */
export function Markdown({
  children,
  isPreview = false,
}: {
  children: string;
  /** Beside an editor, where following a link would lose what was written. */
  isPreview?: boolean;
}) {
  return (
    <PreviewContext value={isPreview}>
      <div className="space-y-4 leading-relaxed break-words">{render(children)}</div>
    </PreviewContext>
  );
}

const PreviewContext = createContext(false);

function render(text: string): ReactNode {
  try {
    return ReactMarkdown({ ...options, children: text });
  } catch {
    return <p className="whitespace-pre-wrap">{text}</p>;
  }
}

function Heading({ children }: { children: ReactNode }) {
  return <h2 className="pt-3 text-lg font-semibold first:pt-0">{children}</h2>;
}

function Subheading({ children }: { children: ReactNode }) {
  return <h3 className="pt-2 font-semibold first:pt-0">{children}</h3>;
}

const linkStyle =
  'rounded-sm text-primary underline underline-offset-4 outline-none focus-visible:ring-2 focus-visible:ring-ring';

function SafeLink({ address, children }: { address: string; children: ReactNode }) {
  const isPreview = use(PreviewContext);
  const target = safeAddress(address);
  if (!target) return children;

  return target.isInternal && !isPreview ? (
    <Link to={target.href} className={linkStyle}>
      {children}
    </Link>
  ) : (
    <a href={target.href} target="_blank" rel="noopener noreferrer nofollow" className={linkStyle}>
      {children}
      {!target.isInternal && (
        <ExternalLinkIcon aria-hidden className="ml-0.5 inline size-3.5 align-baseline" />
      )}
      <span className="sr-only"> (opens in a new tab)</span>
    </a>
  );
}
