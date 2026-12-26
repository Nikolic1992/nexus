# 0002. Supabase as managed PostgreSQL only, in a private schema

**Status:** accepted, December 2026

## Context

Supabase hosts the database. It also publishes the `public` schema through an auto-generated REST API, reachable with a key that is designed to be public. Tables created there without row-level security can be read by anyone who has that key.

## Decision

- Every table, including the migrations history, lives in the `nexus` schema, which is not exposed.
- ASP.NET Core Identity is the only authentication system.
- Connections use the session pooler on port 5432.

## Why

Authorization lives in the API. A second route to the data would bypass all of it. A private schema closes that route by default, instead of relying on someone remembering row-level security for each new table.

The transaction pooler gives each transaction a different server connection. That breaks prepared statements and session settings. The session pooler behaves like a direct connection and works over IPv4.

## Consequences

- An integration test fails if any table appears in `public`.
- Supabase's instant APIs and realtime features are not available to the frontend.
- The session pooler has a limited number of connections. Set `Maximum Pool Size` so that all API instances together stay below it.
- Nothing is specific to Supabase, so any PostgreSQL host works.
