# API reference

Base URL: `http://localhost:5311`. All routes are versioned under `/api/v1`. Authenticated routes need
`Authorization: Bearer <accessToken>`. Errors come back as `application/problem+json` with `title`,
`detail`, `status` and `correlationId`; a stale board write also returns `currentVersion` and `itemId`.

Roles: **Viewer** reads, **Planner** pins/moves/votes/chats, **Leader** (the room's creator, or an Admin)
locks, moderates and resolves early, **Admin** manages venue datasets.

## Auth

| Method | Route | Role | Notes |
| --- | --- | --- | --- |
| POST | `/auth/register` | - | Body `{ email, displayName, password, role?, budgetCeiling?, dietaryTags? }`. Public sign-up can only create Viewer or Planner. |
| POST | `/auth/login` | - | `{ email, password }` → `{ accessToken, refreshToken, expiresInSeconds, user }` |
| POST | `/auth/refresh` | - | `{ refreshToken }`, rotates the token |
| GET | `/auth/me` | any | current profile |
| PATCH | `/auth/me` | any | `{ budgetCeiling?, dietaryTags? }` |
| PATCH | `/auth/users/{userId}/role` | Admin | `"Leader"` |

Access tokens last 60 minutes. Refresh tokens are stored as SHA-256 hashes and rotate on use.

## Trips

| Method | Route | Role | Notes |
| --- | --- | --- | --- |
| POST | `/trips` | Planner | `{ destination, startDate, endDate, totalBudget, maxParticipants }` → trip + `inviteCode`. The caller becomes Leader. Rejects a destination with no loaded dataset. |
| POST | `/trips/join` | any | `{ inviteCode, role? }` |
| GET | `/trips` | any | rooms you lead or joined |
| GET | `/trips/{tripId}` | participant | trip with participants and their constraints |
| PATCH | `/trips/{tripId}/participants/{userId}/role` | Leader | `{ role: "Viewer" \| "Planner" }` |
| DELETE | `/trips/{tripId}/participants/{userId}` | Leader | remove a traveller |
| POST | `/trips/{tripId}/leader` | Leader | `{ newLeaderUserId }` |

## Board

| Method | Route | Role | Notes |
| --- | --- | --- | --- |
| GET | `/trips/{tripId}/board` | participant | items, budget, conflicts, votes, connected participants, server time |
| POST | `/trips/{tripId}/items` | Planner | `{ venueId, dayIndex, startTime, endTime }` → 201 item |
| PATCH | `/trips/{tripId}/items/{itemId}` | Planner | `{ dayIndex, startTime, endTime, positionVersion }`; 409 with `currentVersion` when stale |
| POST | `/trips/{tripId}/items/{itemId}/lock` | Leader | Drafting or Voting → Locked |
| POST | `/trips/{tripId}/items/{itemId}/unlock` | Leader | Locked → Drafting, bumps version |
| DELETE | `/trips/{tripId}/items/{itemId}` | Planner | Leader-only for a locked item |
| GET | `/trips/{tripId}/budget?mode=even\|weighted` | participant | per-person split, ceilings, over-ceiling flags |
| GET | `/trips/{tripId}/chat?limit=100` | participant | chat, AI answers, system and conflict messages |
| POST | `/trips/{tripId}/chat` | participant | body is a JSON string |
| POST | `/trips/{tripId}/votes` | Planner | `{ dayIndex, slotStart, candidateItemIds, closesInSeconds }` |
| POST | `/trips/{tripId}/votes/{voteId}/ballot` | participant | `{ choiceItemId }`, one ballot per traveller |
| POST | `/trips/{tripId}/votes/{voteId}/resolve` | Leader, or anyone after closing time | locks the winner, removes the losers |
| GET | `/trips/{tripId}/analytics` | participant | planning duration, peak concurrency, concierge usage, conflicts, final split |

## Concierge

`POST /trips/{tripId}/ai/ask` with `{ question, anchorItemId? }` returns:

```json
{
  "answer": "O Velho Eurico is a dinner option at 18 per person ...",
  "suggestedVenueId": "…",
  "sourceEvents": ["venue_…"],
  "constraints": { "budgetCeiling": 25, "requiredDietaryTags": ["vegetarian"], "slotStart": "17:00:00", "slotEnd": "19:00:00" },
  "candidates": [ { "venueId": "…", "name": "…", "pricePerPerson": 18, "dietaryTags": ["vegetarian"], "distanceKm": 0.4, "score": 0.83 } ],
  "rejected": [ { "venueId": "…", "name": "Casa da India", "reasons": ["costs 34 per person, over the 25 ceiling"] } ],
  "generator": "deterministic-grounded-template",
  "generatedAt": "2026-12-30T05:36:00Z"
}
```

When nothing satisfies the constraints, `suggestedVenueId` is null, `candidates` is empty and the answer
says so instead of inventing a venue.

## Catalogue and admin

| Method | Route | Role | Notes |
| --- | --- | --- | --- |
| GET | `/destinations/{destination}/venues?nearLat&nearLng&radiusKm` | any | catalogue, optionally filtered by proximity |
| GET | `/destinations` | Admin | destinations with a loaded dataset |
| POST | `/admin/venues` | Admin | `{ destination, replaceExisting, venues: [...] }`; invalid rows are rejected individually with reasons |

## Dashboard

`GET /dashboard` returns the profile, active trips, past-session analytics and the recommendation rail.
`GET /dashboard/recommendations?destination=…&take=5` returns the ranked rail alone.

## WebSocket

`ws://host/ws/trips/{tripId}?access_token=<jwt>`. Every frame uses the PRD envelope:

```json
{ "event": "trip.board.pin", "tripId": "…", "payload": { }, "ts": 1798608871066 }
```

Client → server: `trip.board.pin`, `trip.board.move`, `trip.board.lock`, `trip.board.unlock`,
`trip.board.remove`, `trip.chat.send`, `trip.vote.open`, `trip.vote.cast`, `trip.vote.resolve`,
`trip.ai.ask`, `trip.sync.ping`.

Server → client: `trip.sync.snapshot` (on connect), `trip.board.update`, `trip.board.removed`,
`trip.board.rejected` (you lost a concurrent write), `trip.board.conflict`, `trip.budget.update`,
`trip.presence.update`, `trip.chat.message`, `trip.vote.open`, `trip.vote.cast`, `trip.vote.resolved`,
`trip.ai.suggestion`, `trip.sync.pong`, `trip.error`.

A rule violation on the socket comes back as `trip.error` with the same message the REST API would return;
it never disconnects the client.
