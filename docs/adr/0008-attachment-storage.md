# 0008. Attachments in a folder, behind one interface

**Status:** accepted and implemented, December 2026.

## Context

Files need a home that works on a developer's machine without another service, and can be exchanged when NEXUS is hosted.

## Decision

`IFileStorage` has three operations: save, open and delete. `LocalFileStorage` implements it with a folder set by `FileStorage:RootPath`. The database holds the original name, the type, the size and a random storage key.

- **Allowed:** PNG, JPEG, GIF, WebP, PDF, plain text, log, CSV, DOCX, XLSX and PPTX. The extension must be on the list and the content must match it.
- **Limits:** 10 MB per file and 50 files per ticket.
- **Stored names** are random and contain nothing the user typed.
- **Downloads** are always sent as attachments with `nosniff`, so a browser never opens one inside the site.
- **Access** follows the message a file belongs to. A file on an internal note is as hidden as the note.
- **Anyone who may reply may attach.** The API contract first asked for `tickets.update`, which would have kept requesters from sending a screenshot.

In Development the folder defaults to `%LOCALAPPDATA%\nexus-dev\attachments`. Everywhere else the API refuses to start without an absolute path. A default there would lose files with the next container.

## Why not the database or Supabase Storage

Files in PostgreSQL make every backup and restore slower. Supabase Storage would add its own keys and access rules next to ours, for an application that otherwise needs only a connection string ([ADR 0002](0002-supabase-as-postgresql.md)).

## Consequences

- A hosted installation needs a persistent volume. Several API instances have to share it, or `IFileStorage` needs an implementation for an object store. Nothing else changes in that case.
- The folder needs its own backup.
- If the database write fails, the file is deleted again. A crash at that exact moment can leave a file that nothing refers to. It is unreachable and only takes up space.
- Files are not scanned for viruses.
- There is no way to remove one attachment yet.
