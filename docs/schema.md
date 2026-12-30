# Database schema

Generated from the shipped EF Core model, so this matches the code rather than the reference design in
PRD 7.2. Provider: SQL Server in deployment, SQLite for the local run and the test suite.

```mermaid
erDiagram
    users ||--o{ trip_participants : joins
    trips ||--o{ trip_participants : has
    trips ||--o{ itinerary_items : contains
    trips ||--o{ votes : runs
    votes ||--o{ item_votes : collects
    trips ||--o{ chat_messages : logs
    trips ||--o{ room_presence_events : records
    venue_metadata ||--o{ itinerary_items : pinned_as
    users ||--o{ refresh_tokens : holds
    users ||--o{ interactions : generates
```

## Tables

| Table | Key | Notes |
| --- | --- | --- |
| `users` | `id` PK | `email` unique; `role` stored as text (`Viewer`/`Planner`/`Leader`/`Admin`); `budget_ceiling` decimal(10,2); `dietary_tags` JSON array validated against the vocabulary |
| `trips` | `id` PK | `invite_code` unique; `total_budget` decimal(12,2); `status` text; `start_date`/`end_date` |
| `trip_participants` | (`trip_id`,`user_id`) composite PK | `role` is the per-trip role; FK to `users` and `trips`, cascade delete |
| `venue_metadata` | `id` PK | indexes on (`destination`,`category`) and (`destination`,`lat`,`lng`) for proximity work; `dietary_tags` JSON array |
| `itinerary_items` | `id` PK | `position_version` is the optimistic-concurrency token; index on (`trip_id`,`day_index`); FK to `trips` cascade, to `venue_metadata` restrict |
| `votes` | `id` PK | `candidate_item_ids` JSON array; index on (`trip_id`,`status`) |
| `item_votes` | (`vote_id`,`user_id`) composite PK | one ballot per traveller per vote |
| `chat_messages` | `id` PK | `type` is `Chat`/`AiAnswer`/`System`/`Conflict`; index on (`trip_id`,`ts`) |
| `interactions` | `id` PK | recommendation training data; indexes on (`user_id`,`created_at`) and (`destination`,`category`) |
| `refresh_tokens` | `id` PK | `token_hash` unique; revoked by timestamp |
| `room_presence_events` | `id` PK | socket join/leave log; index on (`trip_id`,`ts`) |

## Decisions worth knowing

**Dietary tags are JSON columns, not a join table.** The PRD's relational sketch has `venue_dietary_tags`.
Keeping tags inside the row avoids an extra entity in the domain model, and the vocabulary is still closed:
`DietaryTagVocabulary` rejects anything unknown at write time, and the constraint matcher compares lowercased
strings from that same list.

**Timestamps are `DateTimeOffset` and ordered in memory.** SQLite cannot `ORDER BY` a `DateTimeOffset`
column, so the repositories materialise and then sort. Row counts are per room or per user, so the cost is
negligible, and the same code is then correct on both providers.

**Concurrency lives in the database, not in a lock.** `position_version` is configured with
`IsConcurrencyToken()`, so EF appends `WHERE position_version = @original` to every update. The loser of a
race is told the current version instead of overwriting the winner.

**Schema creation.** The API calls `EnsureCreated` on start for both providers. EF migrations for SQL Server
are the next step before this is deployed anywhere real; the model is already provider-neutral.
