# Architecture

## Overview

`go-url-shortener` is a small Go service that exposes a JSON API for creating
and managing short URLs and a public redirect endpoint. It follows a layered
architecture:

```
cmd/server         -> process entrypoint, wiring, graceful shutdown
internal/api       -> HTTP handlers (Gin)
internal/middleware-> cross-cutting concerns (auth, rate limit)
internal/service   -> business logic, validation, code generation
internal/repository-> persistence (Postgres via database/sql)
internal/auth      -> JWT and bcrypt helpers
internal/config    -> environment loading
internal/database  -> sql.DB setup and migration runner
internal/models    -> shared structs
```

## Request flow

```
        +-----------+        +------------+        +-------------+
HTTP -> |  Gin      | -----> |  service   | -----> |  repository |
client  |  handler  |        |  (logic)   |        |  (Postgres) |
        +-----------+        +------------+        +-------------+
              |                     |                     |
              v                     v                     v
          Redis cache          domain errors         click_events
          + rate limit
```

- Authenticated routes (`/urls/*`) are guarded by a Bearer-JWT middleware that
  validates the HS256 token and stashes the user ID on the request context.
- The public redirect (`GET /:shortCode`) is rate-limited per IP using a
  Redis fixed-window counter (`INCR` + `EXPIRE`). On hit, the short->long
  mapping is cached in Redis for 10 minutes so repeated redirects skip
  Postgres. Click analytics are written asynchronously when serving from
  cache to keep the redirect path snappy.
- Expired URLs (`expires_at` in the past) return `410 Gone`.
- Click counts and a per-row `last_accessed_at` are updated on each
  successful redirect; individual hits are appended to `click_events` for
  future analytics work.

## Storage

PostgreSQL holds the source of truth (`users`, `urls`, `click_events`). Schema
lives in `migrations/001_init.sql`. A minimal migration runner in
`internal/database` applies all `*.sql` files in lexical order; a production
deployment would swap this for `golang-migrate` or similar.

## Configuration

Configuration is environment-driven (`internal/config`). See `.env.example`
for the full list of variables.

## Testing strategy

Unit tests cover the units that contain logic worth verifying without a live
database:

- `internal/auth` — JWT round-trip and password hashing.
- `internal/service` — short-code generation invariants and URL/alias
  validation.

Repository and handler integration tests would require a live Postgres /
Redis pair (e.g. via `testcontainers`) and are intentionally omitted from
the default unit suite so `go test ./...` stays self-contained.
