# Architecture

This document extends PRD Section 7 and describes what was actually built, including where the
implementation departs from the reference design.

## Layers

```
TripWarRoom.Api            controllers, JWT + RBAC policies, WebSocket gateway, middleware
      |  calls application services only
TripWarRoom.Application    contracts, repository interfaces, services, question parser, answer templates
      |  calls domain rules only
TripWarRoom.Domain         entities, budget maths, board state machine, constraint matcher, conflict detector
      ^  no framework references at all
TripWarRoom.Infrastructure EF Core context and repositories, password hashing, JWT issuing, dataset seed
```

The dependency arrow never points back up: the domain has no idea that a database or a socket exists, and
the API never touches a `DbContext`. That is what makes the domain rules testable in isolation - the whole
unit suite runs in about 100 ms.

## Repository pattern

Every persistence operation goes through an interface declared in `Application/Abstractions`:

| Interface | Responsibility |
| --- | --- |
| `IUserRepository` | accounts, lookup by email |
| `ITripRepository` | rooms and their participants |
| `IItineraryItemRepository` | board cards |
| `IVenueRepository` | the authored venue catalogue |
| `IChatMessageRepository` | room chat, AI answers, conflict log |
| `IVoteRepository` | contested-slot votes and their ballots |
| `IInteractionRepository` | the recommendation engine's training data |
| `IPresenceRepository` | socket connect/disconnect log for analytics |
| `IRefreshTokenRepository` | hashed refresh tokens |
| `IUnitOfWork` | one save point, translating concurrency failures into domain exceptions |

Services depend on the interfaces; `Infrastructure/DependencyInjection` binds them to the EF Core
implementations. Swapping SQL Server for SQLite is one configuration key, and the test suite uses that
same seam.

## The live board

One socket per traveller per room, at `/ws/trips/{tripId}?access_token=...`. The handshake is authenticated
with the same JWT as the REST API, then membership is checked before the socket is accepted.

Sequence for a pin:

1. Client sends `trip.board.pin`.
2. `TripSocketHandler` resolves the caller's `BoardActor` from trip membership and dispatches to
   `IBoardService.PinAsync` - the same method the REST controller calls, so a socket cannot bypass a rule.
3. The service validates the venue belongs to the trip's destination and the day is inside the trip, then
   persists the item with `positionVersion = 1`.
4. `RoomRegistry` fans `trip.board.update` out to every open socket in the room, then the conflict detector
   re-evaluates the board and publishes `trip.board.conflict` for anything new, plus `trip.budget.update`.
5. A joining client receives `trip.sync.snapshot` (items, budget, conflicts, votes, who is connected)
   before any live event, so it never renders a partial room.

## Concurrency

`itinerary_items.position_version` is an EF Core concurrency token, so the UPDATE carries
`WHERE position_version = @original`. Two planners moving the same card therefore cannot both win at the
database: the loser gets a `ConcurrentUpdateException`, which the service turns into
`PositionVersionConflictException` and a `trip.board.rejected` event carrying the current version. The
measured proof is in `docs/performance.md`.

No row locks are taken, per PRD 9.4.

## AI concierge

The pipeline is deliberately ordered so generation cannot invent anything:

1. `ConciergeQuestionParser` turns the sentence into constraints (budget, dietary tags, category, time slot,
   radius), falling back to the traveller's saved profile rather than guessing.
2. `ConstraintMatcher` filters the authored dataset through the hard rules and ranks survivors 40/30/30.
3. `IConciergeAnswerGenerator` composes the answer from the surviving records only.
4. The service validates the generator's citations: a cited venue must exist and must be one of the valid
   candidates, otherwise the answer is regenerated from the deterministic template.
5. The answer is persisted as an `ai_answer` message and broadcast as `trip.ai.suggestion`, with
   `sourceEvents` naming the venue rows it used.

## Deliberate deviations

| PRD | Built | Why |
| --- | --- | --- |
| Spring Boot / MERN / Python only | .NET 10, SQL Server, Angular 21 | Dipesh's direct instruction; recorded here per PRD 13.2 |
| Spring WebFlux reactive sockets | raw ASP.NET Core WebSockets | reproduces the PRD's event envelope exactly, so plain scripted clients work |
| PostgreSQL | SQL Server (SQLite for local run and tests) | his instruction; provider chosen by `Database:Provider` |
| venue_dietary_tags join table | JSON column validated in the domain | keeps the domain model free of join entities; the vocabulary is still closed |
| LLM-hosted concierge | deterministic grounded generator behind the same port | zero fabrication risk and testable offline; the port is where a model plugs in |

## What is not here

No frontend yet (Angular 21 is next), no migrations (schema is created from the model; a SQL Server
migration will be added with the deployment notes), and no rate limiting.
