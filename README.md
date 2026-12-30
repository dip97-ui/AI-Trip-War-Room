# AI Trip War Room — backend

Real-time collaborative trip planning backend: a live itinerary canvas, group budget engine, contested-slot
voting, a grounded AI concierge, recommendations and session analytics.

Built for the InternMo project **PROJ-REAL-261003** (*Airbnb Real-Time AI Trip Planning & Collaboration
Platform – Backend*), due 15 March 2027.

## Stack

| Layer | Choice |
| --- | --- |
| Runtime | .NET 10 / C# 13, ASP.NET Core Web API |
| Data | SQL Server via EF Core 10 (`Database:Provider=SqlServer`); SQLite for the zero-dependency local run and the test suite |
| Real time | Native WebSockets (`/ws/trips/{tripId}`), the PRD 7.3.4 event envelope in both directions |
| Auth | JWT access tokens (60 min) + hashed refresh tokens, PBKDF2-SHA256 passwords |
| Business logic | Repository pattern: interfaces in `TripWarRoom.Application/Abstractions`, EF Core implementations in `TripWarRoom.Infrastructure/Persistence` |
| Frontend | Angular 21 (in `frontend/`, work in progress) |

### Deliberate deviations from the PRD, and why

The PRD's Section 8 lists Java (Spring Boot), MERN and Python only. Dipesh directed .NET 10, SQL Server and
Angular 21 for this build, so the system is .NET on the backend with the same contracts. PRD 13.2 requires
deviations to be documented rather than hidden, so:

* **Stack** — .NET 10 instead of the three listed options; SQL Server instead of PostgreSQL; Angular instead of React.
* **Real-time layer** — raw WebSockets instead of Spring WebFlux, chosen because it reproduces the PRD's wire
  contract exactly, so a plain scripted client can join a room without a vendor protocol.
* **AI concierge** — the shipped answer generator is deterministic and extractive: it composes the reply only
  from the venue records that survived constraint filtering. `IConciergeAnswerGenerator` is the seam an
  LLM-backed generator plugs into, and the concierge validates every citation before returning an answer.
* **Dietary tags and vote candidates** — stored as JSON columns rather than join tables; both are validated
  against a closed vocabulary in the domain layer.

## Layout

```
src/TripWarRoom.Domain          entities, enums, budget maths, board state machine, constraint matcher, conflict detector
src/TripWarRoom.Application     contracts, repository interfaces, services (auth, trips, board, votes, chat, concierge, recommendations, analytics, venue admin)
src/TripWarRoom.Infrastructure  EF Core context, configurations, repositories, password hashing, JWT issuing, dataset seed
src/TripWarRoom.Api             controllers, JWT/RBAC, WebSocket gateway, middleware, Swagger
tests/                          unit and integration tests (in progress)
tools/ws-harness                scripted multi-client simulation (in progress)
```

## Run it (one process, one URL)

```bash
bash scripts/publish-client.sh      # builds the Angular client into the API's wwwroot
export Jwt__SigningKey="$(openssl rand -base64 48)"
dotnet run --project src/TripWarRoom.Api --urls http://localhost:5311
```

Open `http://localhost:5311` - the API serves the client, so there is no CORS setup and no second server.
Sign in, open a room for `Lisbon, Portugal`, and the board is live.

## Run the API alone

```bash
export DOTNET_ROOT=/path/to/dotnet            # .NET 10 SDK
export Jwt__SigningKey="$(openssl rand -base64 48)"   # never committed; see PRD 14.2

# local, zero-dependency (SQLite, seeded with the Lisbon dataset on first start)
dotnet run --project src/TripWarRoom.Api
```

SQL Server instead of SQLite:

```bash
export Database__Provider=SqlServer
export ConnectionStrings__SqlServer="Server=localhost,1433;Database=TripWarRoom;User Id=sa;Password=...;TrustServerCertificate=True"
dotnet run --project src/TripWarRoom.Api
```

Swagger UI: `/swagger`. Health: `/health`.

## Client

The Angular 21 client is served by the API, so a single process is the whole app. Verified in headless Chrome
against the running API: `/sign-in` renders, and `/trips` redirects a signed-out visitor back to the sign-in
screen. ![sign-in](docs/screenshots/sign-in.png)

## Documentation

- `docs/architecture.md` - layers, the repository seam, the live-board sequence, concurrency, the concierge pipeline, deviations
- `docs/api-reference.md` - every REST route and WebSocket event with payloads
- `docs/schema.md` - tables, keys, indexes, the concurrency token
- `docs/performance.md` - measured drift, latency and concurrency numbers from the harness
- `docs/retrospective.md` - what was built, what was descoped, what comes next
- `postman/TripWarRoom.postman_collection.json` - run the folders top to bottom

## Tests

```bash
dotnet test            # 42 tests: 33 unit + 9 integration (real pipeline, real sockets)
```

## Multi-client harness

```bash
dotnet src/TripWarRoom.Api/bin/Debug/net10.0/TripWarRoom.Api.dll --urls http://127.0.0.1:5312 &
cd tools/ws-harness && npm install && API_BASE=http://127.0.0.1:5312 CLIENTS=6 ROUNDS=15 node simulate.mjs
```

It registers travellers, opens one socket each, pins and moves items, measures broadcast drift, socket
round-trip, REST and concierge latency, and races two clients into the same item to prove the
position-version rule. Results land in `tools/ws-harness/last-run.json`.

## Status

Implemented: domain rules (budget splits, lifecycle, optimistic position versions, constraint matching,
conflict detection), auth and RBAC, trips and invite flow, board REST surface, WebSocket gateway
(pin/move/lock/vote/chat/presence/reconnect/snapshot), concierge, recommendations, dashboard and analytics,
venue upload with per-row validation, dataset seed (20 authored Lisbon venues covering every dietary tag,
budget breaches and restrictive hours).

Done: the automated suite, the scripted harness with measured numbers, and the documentation set.

Still to come: the Angular 21 client, a recorded walkthrough, and SQL Server migrations before any hosted
deployment.
