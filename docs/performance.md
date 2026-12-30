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
| Board sync drift, pin broadcast to every other client (75 samples) | < 100 ms | 5.94 ms | 56.42 ms | 56.43 ms | within target |
| Board sync drift, move broadcast (50 samples) | < 100 ms | 10.01 ms | 15.95 ms | 15.95 ms | within target |
| Socket round trip, `trip.sync.ping` to `trip.sync.pong` (15 samples) | - | 0.27 ms | 2.78 ms | 2.78 ms | - |
| Board read, `GET /api/v1/trips/{id}/board` (20 samples) | < 200 ms | 5.26 ms | 5.70 ms | 6.16 ms | within target |
| AI concierge, `POST /ai/ask` (10 samples) | < 3 s | 7.06 ms | 69.87 ms | 69.87 ms | within target |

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
finalPerPerson         : 56.34, 56.34, 56.33, 56.33, 56.33, 56.33   (sums to 338.00 exactly)
```

Known rough edge: the conflict log records a row per distinct conflict signature per board mutation, so a
run that pins fifteen overlapping items inflates `conflictsFlagged`. The number is honest but the
granularity is per-mutation rather than per-conflict-lifetime, which is worth tightening before review.
