# 0005. Sequence for ticket numbers, explicit version for concurrency

**Status:** accepted, December 2026. Implemented in Phase 3.

## Ticket numbers

`number` is a `bigint` filled by a PostgreSQL sequence and shown as `NEX-000001`. `MAX(number) + 1` gives two concurrent requests the same value.

Sequences do not roll back, so a failed insert leaves a gap. We accept gaps. Gapless numbering would make every create wait for the previous one to commit, and no requirement asks for it. The prefix is added when formatting, so numbers above 999,999 simply grow longer.

## Concurrency token

Each ticket has an integer `version`, configured as an EF Core concurrency token and incremented on every change. The client returns the version it loaded. If it no longer matches, the update affects no rows and the API returns 409.

PostgreSQL's hidden `xmin` column would work without a new column, and Npgsql supports it. We chose an explicit column for three reasons:

- `xmin` changes on any row write, including maintenance updates that no user would call a conflict.
- Its values do not survive a dump and restore, so clients holding one would see false conflicts.
- A small integer is easy to read in logs, tests and API responses.

**Consequence:** code that updates tickets with `ExecuteUpdate` bypasses the change tracker and must compare and increment `version` itself. Adding a comment does not change the version, so a reply never blocks a colleague's edit.
