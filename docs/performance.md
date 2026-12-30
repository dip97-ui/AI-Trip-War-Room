# Measured performance

All numbers below come from one run of the scripted harness in `tools/ws-harness` against the real API
on this machine, not from estimates. Reproduce with:

```bash
dotnet src/TripWarRoom.Api/bin/Debug/net10.0/TripWarRoom.Api.dll --urls http://127.0.0.1:5312 &
cd tools/ws-harness && API_BASE=http://127.0.0.1:5312 CLIENTS=6 ROUNDS=15 node simulate.mjs
```

Run of 30 December 2026, 6 concurrent travellers, 15 pin rounds, SQLite provider, single process,
localhost. Raw output: `tools/ws-harness/last-run.json`.

| Dimension | Target (PRD 10.2) | Measured p50 | Measured p95 | Max | Verdict |
| --- | --- | --- | --- | --- | --- |
| Board sync drift, pin broadcast to every other client (75 samples) | < 100 ms | 5.96 ms | 58.16 ms | 58.16 ms | within target |
| Board sync drift, move broadcast (50 samples) | < 100 ms | 5.11 ms | 15.02 ms | 15.02 ms | within target |
| Socket round trip, `trip.sync.ping` to `trip.sync.pong` (15 samples) | - | 0.45 ms | 2.39 ms | 2.39 ms | - |
| Board read, `GET /api/v1/trips/{id}/board` (20 samples) | < 200 ms | 4.80 ms | 5.93 ms | 5.98 ms | within target |
| AI concierge, `POST /ai/ask` (10 samples) | < 3 s | 6.32 ms | 64.40 ms | 64.40 ms | within target |

The concierge figure is low because the shipped answer generator is deterministic and runs in-process;
it is retrieval plus template composition, not a network call to a hosted model. An LLM-backed
`IConciergeAnswerGenerator` would add the model's own latency on top and should be re-measured if it is
swapped in.

## Concurrent move on the same item

Two clients sent `trip.board.move` for the same item with the same `positionVersion` at the same time.

```
leader      -> accepted
traveller-1 -> rejected: "Itinerary item 7b7a5bb1... is at position version 3, but the request expected 2."
final state -> startTime 16:00:00, positionVersion 3 (the winner's write)
```

Exactly one writer won, the loser was told the current version instead of silently losing the change, and
the persisted state matches the winner.

## Session analytics from the same run

```
peakConcurrentPlanners : 6      (measured from the persisted socket connect/disconnect log)
conciergeQuestions     : 10
itemsPinned            : 15
conflictsFlagged       : 117    (each distinct conflict, logged once when it first appears)
conflictsResolved      : 75     (flagged minus the conflicts still open on the board)
finalPerPerson         : 56.34, 56.34, 56.33, 56.33, 56.33, 56.33   (sums to 338.00 exactly)
```

A conflict is written to the room log once, when it first appears, and drops out of the open set when it
clears. Fifteen pins placed into overlapping slots legitimately create a lot of distinct overlaps, so 117 is
the real count of conflict events in this run, not a duplicate-counting artefact.
