# 0012. Help articles

**Status:** accepted and implemented, December 2026.

## Context

The original specification lists a Knowledge Base in the sidebar and says nothing else about it. It was decided to build it as simple help articles: staff answer common questions once, and people find the answer before they open a ticket. An article is text that one person writes and everybody else opens, so it is also a way to attack everybody else.

## Decisions

### Who reads and writes

Everybody who is signed in reads every published article. Writing needs `knowledge.manage`, which Agents and above have at first, and follows the rule for tickets ([ADR 0007](0007-department-membership.md)): the permission says what somebody may do, and their teams say where.

| | Agent, Manager | Admin, SuperAdmin |
| --- | --- | --- |
| Articles of a department they work in | Write, change, publish, delete, see drafts | The same |
| Articles of other departments | Read what is published | The same as above |
| Articles of the whole organisation, without a department | Read what is published | The same as above |

- Moving an article to another department needs the right to write for both. Otherwise an agent could publish in the name of a department they have nothing to do with.
- The author has no special rights. Whoever leaves a department no longer changes its articles, not even their own.
- Requesters cannot be given the permission. In the database it would have no effect, because they work in no department.

### A draft does not exist for those who cannot change it

`ArticleAccess.VisibleTo` is the one filter that every query starts from. A draft that somebody else could change answers 404, exactly like an identifier that was never used, and is missing from lists, totals, searches and the numbers in warnings. Suggestions leave out drafts for their writers as well: whoever opens a ticket needs an answer, not unfinished work.

The audit log names the titles of drafts, to people with `audit.read`. It notes that a text was changed and never holds the text.

### Markdown, shown without HTML

Articles are stored as they were typed and shown with [`react-markdown`](https://github.com/remarkjs/react-markdown).

| Supported | Written as |
| --- | --- |
| Headings, two sizes | `## Heading`, `### Smaller` |
| Emphasis | `**bold**`, `*italic*` |
| Lists | `- item`, `1. item` |
| Links | `[text](https://…)`, `mailto:`, or a page of NEXUS such as `/tickets/new` |
| Code | `` `inline` ``, and blocks between lines of three backticks |
| Quotes and lines | `> text`, `---` |

Everything else stays visible as text: HTML, tables, and pictures, of which the description remains. A picture from another server would tell that server who reads an article.

- **No HTML is ever produced from the text.** The library turns it into React elements from a fixed list. There is no `dangerouslySetInnerHTML` and so nothing that has to be cleaned. `<script>` appears as those eight characters.
- **Links are allowed by what they are, not refused by what they look like.** `safeAddress` lets the browser read the address first, because it ignores a tab inside `java script:` and takes `/\` for `//`. Then only `http:`, `https:`, `mailto:` and paths of this site pass. Anything else is shown as plain text.
- **Text nested deeper than 50 levels is shown as it was typed.** 20,000 `>` in a row would otherwise build a page of 20,000 levels and exhaust the browser.

Making it harmless happens where it is displayed, not where it is saved. Any other client has to do the same, and the API says so.

### Suggestions stay out of the way

While somebody types the subject of a ticket, up to three articles appear whose titles share a word with it. The page asks once typing pauses, and never retries. The form does not wait for the answer and shows no error when there is none. The room is reserved, so nothing moves; the links come after the form for the keyboard; and they open in a new tab, so what was typed is still there.

A search needs every word, and a subject such as "My VPN isn't working at home" would then find nothing. Suggestions take any word, after removing those that say nothing (`SubjectWords`), and look at titles only. Common words in long texts would otherwise suggest everything.

### When a department or category is deactivated

Its articles stay published and keep it, as tickets keep a category. An answer does not become wrong because a department is reorganised. Nothing new can be filed there. People who are still in its teams, and administrators, can go on editing and move the articles elsewhere. The warning before a deactivation counts them, as far as the person who reads it may see them.

## Consequences

- Changes to a published article are public at once. There is no second draft beside it.
- Deleting is final. "Draft" takes an article offline and keeps it.
- Existing installations receive the permission through the migration `AddKnowledgeBase`, because `--seed` gives permissions only to roles that it creates. It adds one permission to the four roles and changes no other.
- With 5,000 articles, lists, searches and suggestions took 8 to 20 ms at the 95th percentile on a development machine.

## Alternatives

| Alternative | Why not |
| --- | --- |
| `marked` or `markdown-it` with DOMPurify | Both produce HTML. Safety then depends on a second library being called every time, and on its rules |
| Turning Markdown into HTML on the server | The same, and other clients would trust it |
| A parser of our own for the small subset | Fewer dependencies, but text that is written to break it is exactly what a widely used parser has already met |
| Every agent edits every article | Simpler, but then a department could not answer for what stands under its name |
| Making drafts of articles when their department is deactivated | Answers would disappear without anybody deciding it |
| Comments, ratings, attachments, version history, public access, nested categories | Left out on purpose |
