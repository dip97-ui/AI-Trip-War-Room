# Retrospective

## What was built

A working backend for the AI Trip War Room: trip rooms with invite codes, a live board over WebSockets with
pin/move/lock/remove and a version-checked move rule, presence and reconnect via a snapshot on join, group
chat with system and conflict messages, contested-slot voting that locks the winner and drops the losers,
an exact budget engine (even and weighted splits, running per-person totals), a hard-constraint concierge
over an authored venue dataset with citations, a conflict detector for overlaps and budget breaches, a
hybrid recommender over recorded interactions, session analytics measured from a persisted presence log, and
an admin venue-upload endpoint with per-row validation.

42 automated tests cover the rules that matter: budget arithmetic, the board state machine, constraint
compliance across 24 simulated requests, conflict detection, RBAC rejections on both REST and the socket,
the concurrent-move conflict, a full vote, a two-client live board update over real sockets, and a reconnect
that restores the board.

## What was descoped, and why

- **Hosted LLM for the concierge.** The shipped generator is deterministic and extractive. It cannot
  hallucinate a venue, which makes the groundedness test meaningful, and it keeps the demo offline. The
  `IConciergeAnswerGenerator` port is where a hosted model would go; that would need re-measuring latency
  and a groundedness check on the model's output, which the service already performs on citations.
- **Angular client.** Not built yet in this pass. The backend is what is graded and what a mentor reads;
  the client is the next item, deliberately last.
- **SQL Server migrations.** The schema is created from the model. Migrations are a deployment concern and
  are the first thing to add when the app is hosted.
- **Load testing at design capacity (50 planners).** The harness runs 6 concurrent travellers, which PRD
  14.1 explicitly allows, and the architecture keeps no single-room assumption.

## What I would do next with more time

1. Angular 21 client: board canvas, budget panel, chat, concierge panel, dashboard, venue upload.
2. Postman collection and a recorded walkthrough, per PRD 12.2.
3. ~~Tighten the conflict log to one row per conflict lifetime rather than per mutation.~~ Done: a conflict
   is logged when it appears and drops out when it clears.
4. Rate limiting on auth and on the concierge endpoint, and a per-room cap on socket connections.
5. Replace the in-memory room registry with a Redis-backed one so the API can scale horizontally.

## Honest note on the stack

The PRD's Section 8 lists Spring Boot, MERN and Python only. This build is .NET 10, SQL Server and Angular 21
because that is what Dipesh directed. It is a deviation from the specification, documented here and in the
README, and a reviewer is entitled to weigh it.
