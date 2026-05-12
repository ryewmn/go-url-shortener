# go-url-shortener

## 1. Project Overview

`go-url-shortener` is a production-style URL shortener API written in Go. It
provides JWT-authenticated CRUD over short links and a high-throughput public
redirect endpoint backed by PostgreSQL for durable storage and Redis for
rate-limiting and short->long lookup caching.

It is intentionally a small, idiomatic codebase suitable as a portfolio
reference: clear layering (api / service / repository), small interfaces, no
ORM, and dependency-free unit tests.

## 2. Features

- User signup and login with bcrypt-hashed passwords and HS256 JWTs.
- Authenticated CRUD on short URLs (create, list, get, delete).
- Random short-code generation or custom alias on create.
- Optional `expires_at` per link; expired links return `410 Gone`.
- Public `GET /:shortCode` redirect with click tracking (IP, user-agent,
  timestamp) and Redis-cached lookups.
- Per-IP fixed-window rate limiting on the redirect endpoint.
- Health endpoint that includes a database ping.
- Graceful shutdown on `SIGINT` / `SIGTERM`.

## 3. Tech Stack

- Go 1.23
- [Gin](https://github.com/gin-gonic/gin) for HTTP routing
- PostgreSQL via `database/sql` and `github.com/lib/pq`
- Redis via `github.com/redis/go-redis/v9`
- `github.com/golang-jwt/jwt/v5` for JWT
- `golang.org/x/crypto/bcrypt` for password hashing
- Docker and Docker Compose for local orchestration

## 4. Architecture

See [`docs/architecture.md`](docs/architecture.md) for a layered overview.
Briefly: HTTP handlers in `internal/api` call into stateless services in
`internal/service`, which use small repository interfaces in
`internal/repository` for persistence. Cross-cutting concerns (JWT
authentication, Redis rate limiting) live in `internal/middleware`.

## 5. Setup Instructions

```sh
# 1. Clone
git clone https://github.com/ryewmn/go-url-shortener.git
cd go-url-shortener

# 2. Copy environment template and edit
cp .env.example .env

# 3. Bring up Postgres, Redis, and the API
docker compose up --build

# 4. The container applies migrations from /app/migrations on boot
#    (controlled by MIGRATIONS_DIR). To apply manually against a
#    standalone Postgres:
psql "$DATABASE_URL" -f migrations/001_init.sql
```

To run the API directly without Docker (assuming local Postgres and Redis):

```sh
export $(grep -v '^#' .env | xargs)
go run ./cmd/server
```

## 6. Environment Variables

| Variable           | Description                                           | Example                                                                |
| ------------------ | ----------------------------------------------------- | ---------------------------------------------------------------------- |
| `PORT`             | TCP port the HTTP server binds to.                    | `8080`                                                                 |
| `DATABASE_URL`     | PostgreSQL connection string.                         | `postgres://urlshort:urlshort@localhost:5432/urlshort?sslmode=disable` |
| `REDIS_URL`        | Redis connection string.                              | `redis://localhost:6379/0`                                             |
| `JWT_SECRET`       | HMAC secret used to sign and verify JWTs.             | `change-me-in-production`                                              |
| `JWT_EXPIRY_HOURS` | Token lifetime in hours.                              | `24`                                                                   |
| `BASE_URL`         | Public base URL used when returning `short_url`.      | `http://localhost:8080`                                                |
| `MIGRATIONS_DIR`   | Optional. If set, migrations under it run on startup. | `/app/migrations`                                                      |

## 7. API Endpoints

| Method | Path           | Auth | Description                                          |
| ------ | -------------- | ---- | ---------------------------------------------------- |
| GET    | `/health`      | No   | Liveness/readiness probe with DB ping.               |
| POST   | `/auth/signup` | No   | Create a user; returns a JWT.                        |
| POST   | `/auth/login`  | No   | Exchange credentials for a JWT.                      |
| POST   | `/urls`        | Yes  | Create a short URL (random code or custom `alias`).  |
| GET    | `/urls`        | Yes  | List the caller's short URLs.                        |
| GET    | `/urls/:id`    | Yes  | Fetch one short URL owned by the caller.             |
| DELETE | `/urls/:id`    | Yes  | Delete one short URL owned by the caller.            |
| GET    | `/:shortCode`  | No   | Public redirect; `410 Gone` if expired, `404` if not found. |

Authenticated endpoints expect `Authorization: Bearer <token>`.

## 8. Example Requests

Signup:

```sh
curl -sS -X POST http://localhost:8080/auth/signup \
  -H 'Content-Type: application/json' \
  -d '{"email":"ryan@example.com","password":"hunter2hunter2"}'
```

Login:

```sh
curl -sS -X POST http://localhost:8080/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"email":"ryan@example.com","password":"hunter2hunter2"}'
# => {"token":"eyJhbGciOi..."}
```

Create a short URL:

```sh
TOKEN=eyJhbGciOi...
curl -sS -X POST http://localhost:8080/urls \
  -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{"original_url":"https://example.com/some/long/path","alias":"my-link"}'
```

Follow the redirect:

```sh
curl -sS -I http://localhost:8080/my-link
# HTTP/1.1 302 Found
# Location: https://example.com/some/long/path
```

## 9. Testing Instructions

Unit tests run without a live database or Redis:

```sh
go test ./... -count=1
```

Optional checks:

```sh
gofmt -l .
go vet ./...
go build ./...
```

## 10. Future Improvements

- Analytics dashboard (per-link clicks over time, referrer breakdown).
- OAuth / OIDC login (Google, GitHub) alongside email + password.
- Custom domain support per user.
- Soft-delete for URLs (preserve history, allow restore).
- Prometheus metrics + Grafana dashboards.
- Background worker to expire and archive old links.
- `golang-migrate` integration with versioned up/down migrations.
- Integration test suite using `testcontainers-go`.
