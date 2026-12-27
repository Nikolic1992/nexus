import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';
import { Markdown } from './markdown';

function show(text: string) {
  return render(
    <MemoryRouter>
      <Markdown>{text}</Markdown>
    </MemoryRouter>,
  ).container;
}

/** Everything that an article can become. */
const harmless = new Set(
  'DIV H2 H3 P BR HR STRONG EM UL OL LI A CODE PRE BLOCKQUOTE SPAN svg path'.split(' '),
);
const harmlessAttributes = new Set(
  'class href target rel start aria-hidden xmlns width height viewBox fill stroke stroke-width stroke-linecap stroke-linejoin d'.split(
    ' ',
  ),
);

function expectHarmless(container: HTMLElement) {
  for (const element of container.querySelectorAll('*')) {
    expect(harmless).toContain(element.tagName);
    for (const { name } of element.attributes) expect(harmlessAttributes).toContain(name);
    const href = element.getAttribute('href');
    if (href !== null) expect(href).toMatch(/^(https?:\/\/|mailto:|\/(?![/\\]))/);
  }
}

describe('An article', () => {
  it('shows the documented part of Markdown', () => {
    const container = show(
      '# One\n\n### Two\n\n**bold** *italic* `code`\n\n3. third\n\n- a\n- b\n\n> quote\n\n```js\nlet a\n```\n\n---',
    );

    expect(screen.getByRole('heading', { level: 2, name: 'One' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 3, name: 'Two' })).toBeInTheDocument();
    expect(container.querySelector('strong')).toHaveTextContent('bold');
    expect(container.querySelector('em')).toHaveTextContent('italic');
    expect(container.querySelector('ol')).toHaveAttribute('start', '3');
    expect(screen.getAllByRole('listitem')).toHaveLength(3);
    expect(container.querySelector('blockquote')).toHaveTextContent('quote');
    expect(container.querySelector('pre')).toHaveTextContent('let a');
    expect(container.querySelector('hr')).toBeInTheDocument();
    expectHarmless(container);
  });

  it('opens other websites in a new tab, and pages of NEXUS here', () => {
    show('[site](https://nexus.example) and [new](/tickets/new)');

    const site = screen.getByRole('link', { name: /^site ?\(opens in a new tab\)$/ });
    expect(site).toHaveAttribute('target', '_blank');
    expect(site).toHaveAttribute('rel', 'noopener noreferrer nofollow');
    expect(screen.getByRole('link', { name: 'new' })).not.toHaveAttribute('target');
  });

  it.each([
    '<script>alert(1)</script>',
    '<img src=x onerror=alert(1)>',
    'text <b onclick="alert(1)">inline</b> text',
    '<iframe src="https://evil.example"></iframe>',
    '<a href="javascript:alert(1)">click</a>',
    '<style>body{display:none}</style>',
    '<svg><script>alert(1)</script></svg>',
    '<!-- hidden --> <form action="https://evil.example"><input name=password></form>',
  ])('shows HTML as the characters it is made of: %s', (html) => {
    const container = show(html);

    expect(container).toHaveTextContent(html);
    expect(container.querySelector('script, img, b, iframe, style, svg, form, input, a')).toBeNull();
    expectHarmless(container);
  });

  it('gives HTML between two paragraphs a paragraph of its own', () => {
    const container = show('one\n\n<div>two</div>\n\nthree');
    expect([...container.querySelectorAll('p')].map((p) => p.textContent)).toEqual([
      'one',
      '<div>two</div>',
      'three',
    ]);
  });

  it.each([
    '[click](javascript:alert(1))',
    '[click](JAVASCRIPT:alert(1))',
    '[click](<java\tscript:alert(1)>)',
    '[click](&#106;avascript:alert(1))',
    '[click](javascript&colon;alert(1))',
    '[click][x]\n\n[x]: javascript:alert(1)',
    '[click](data:text/html;base64,PHNjcmlwdD4=)',
    '[click](//evil.example)',
    '[click](vbscript:x "title")',
  ])('makes no link of %j', (text) => {
    const container = show(text);

    expect(container).toHaveTextContent('click');
    expect(container.querySelector('a')).toBeNull();
    expectHarmless(container);
  });

  it.each(['<javascript:alert(1)>', '![x](javascript:alert(1))', '![x](https://evil.example/pixel.gif)'])(
    'loads and runs nothing for %s',
    (text) => {
      const container = show(text);
      expect(container.querySelector('a, img')).toBeNull();
      expectHarmless(container);
    },
  );

  it('keeps the text of what it does not support', () => {
    const container = show('| a | b |\n|---|---|\n| 1 | 2 |\n\n![a cat](x.png)');
    expect(container).toHaveTextContent('| 1 | 2 |');
    expect(container).toHaveTextContent('a cat');
  });

  it.each([
    ['quotes', '>'.repeat(20_000)],
    ['lists', '- '.repeat(60) + 'x'],
    ['emphasis', '*a '.repeat(200) + 'a* '.repeat(200)],
    ['brackets', '['.repeat(20_000)],
  ])('survives thousands of %s', (_, text) => {
    const container = show(text);
    expect(container.textContent.length).toBeGreaterThan(50);
    expect(container.querySelectorAll('*').length).toBeLessThan(20);
  });
});
