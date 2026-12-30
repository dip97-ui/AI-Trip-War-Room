// Multi-traveller simulation for the AI Trip War Room backend.
//
// It drives the system the way real clients do: registers travellers, creates a room, opens one
// WebSocket per traveller, pins and moves items from one client while the others record when the
// change arrives, then reports measured numbers rather than estimates.
//
//   API_BASE=http://127.0.0.1:5311 CLIENTS=6 ROUNDS=20 node simulate.mjs

import { writeFileSync } from 'node:fs';
import WebSocket from 'ws';

const API = process.env.API_BASE ?? 'http://127.0.0.1:5311';
const WS = API.replace(/^http/, 'ws');
const CLIENTS = Number(process.env.CLIENTS ?? 6);
const ROUNDS = Number(process.env.ROUNDS ?? 20);
const DESTINATION = 'Lisbon, Portugal';

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const percentile = (values, p) => {
  if (values.length === 0) return null;
  const sorted = [...values].sort((a, b) => a - b);
  const index = Math.min(sorted.length - 1, Math.ceil((p / 100) * sorted.length) - 1);
  return Number(sorted[index].toFixed(2));
};
const summary = (values) => ({
  count: values.length,
  p50: percentile(values, 50),
  p95: percentile(values, 95),
  max: values.length ? Number(Math.max(...values).toFixed(2)) : null,
  mean: values.length ? Number((values.reduce((a, b) => a + b, 0) / values.length).toFixed(2)) : null
});

async function api(path, { method = 'GET', token, body } = {}) {
  const response = await fetch(`${API}${path}`, {
    method,
    headers: {
      'Content-Type': 'application/json',
      ...(token ? { Authorization: `Bearer ${token}` } : {})
    },
    body: body === undefined ? undefined : JSON.stringify(body)
  });
  const text = await response.text();
  const payload = text ? JSON.parse(text) : null;
  if (!response.ok) {
    const error = new Error(`${method} ${path} -> ${response.status}: ${text.slice(0, 200)}`);
    error.status = response.status;
    throw error;
  }
  return payload;
}

async function register(name) {
  const email = `${name.toLowerCase().replace(/[^a-z]/g, '')}-${Date.now()}-${Math.floor(Math.random() * 1e6)}@example.com`;
  const auth = await api('/api/v1/auth/register', {
    method: 'POST',
    body: { email, displayName: name, password: 'boardroom1', role: 'Planner', budgetCeiling: 70, dietaryTags: ['vegetarian'] }
  });
  return auth;
}

function connect(tripId, token) {
  return new Promise((resolve, reject) => {
    const socket = new WebSocket(`${WS}/ws/trips/${tripId}?access_token=${encodeURIComponent(token)}`);
    const inbox = [];
    const waiters = [];

    socket.on('message', (raw) => {
      const frame = JSON.parse(raw.toString());
      const waiterIndex = waiters.findIndex((w) => w.event === frame.event);
      if (waiterIndex >= 0) {
        const [waiter] = waiters.splice(waiterIndex, 1);
        clearTimeout(waiter.timer);
        waiter.resolve(frame);
      } else {
        inbox.push(frame);
      }
    });

    socket.on('error', reject);
    socket.on('open', () => resolve({ socket, inbox, waiters }));
  });
}

function nextEvent(client, event, timeoutMs = 5000) {
  const buffered = client.inbox.findIndex((f) => f.event === event);
  if (buffered >= 0) return Promise.resolve(client.inbox.splice(buffered, 1)[0]);

  return new Promise((resolve, reject) => {
    const waiter = { event, resolve, timer: setTimeout(() => reject(new Error(`timed out waiting for ${event}`)), timeoutMs) };
    client.waiters.push(waiter);
  });
}

async function main() {
  console.log(`Simulating ${CLIENTS} travellers over ${ROUNDS} rounds against ${API}`);

  const leader = await register('Leader');
  const travellers = [];
  for (let i = 1; i < CLIENTS; i += 1) travellers.push(await register(`Traveller ${i}`));

  const start = new Date(Date.UTC(2027, 2, 1));
  const end = new Date(Date.UTC(2027, 2, 4));
  const trip = await api('/api/v1/trips', {
    method: 'POST',
    token: leader.accessToken,
    body: {
      destination: DESTINATION,
      startDate: start.toISOString().slice(0, 10),
      endDate: end.toISOString().slice(0, 10),
      totalBudget: 500,
      maxParticipants: CLIENTS + 2
    }
  });

  for (const traveller of travellers) {
    await api('/api/v1/trips/join', { method: 'POST', token: traveller.accessToken, body: { inviteCode: trip.inviteCode, role: 'Planner' } });
  }

  const catalogue = await api(`/api/v1/destinations/${encodeURIComponent(DESTINATION)}/venues`, { token: leader.accessToken });
  const dinnerVenues = catalogue.venues.filter((v) => v.category === 'dinner');

  const leaderClient = await connect(trip.tripId, leader.accessToken);
  await nextEvent(leaderClient, 'trip.sync.snapshot');

  const followerClients = [];
  for (const traveller of travellers) {
    const client = await connect(trip.tripId, traveller.accessToken);
    await nextEvent(client, 'trip.sync.snapshot');
    followerClients.push(client);
  }

  // 1. Board sync drift: pin from the leader, measure arrival on every other socket.
  const drift = [];
  const items = [];
  for (let round = 0; round < ROUNDS; round += 1) {
    const venue = dinnerVenues[round % dinnerVenues.length];
    const dayIndex = round % 3;
    const hour = 12 + (round % 8);
    const sentAt = performance.now();

    leaderClient.socket.send(JSON.stringify({
      event: 'trip.board.pin',
      payload: { venueId: venue.venueId, dayIndex, startTime: `${String(hour).padStart(2, '0')}:00:00`, endTime: `${String(hour + 1).padStart(2, '0')}:00:00` }
    }));

    const arrivals = await Promise.all(followerClients.map((c) => nextEvent(c, 'trip.board.update')));
    arrivals.forEach((frame) => drift.push(performance.now() - sentAt));
    items.push(arrivals[0].payload.itemId);
    await sleep(25);
  }

  // 2. Move drift on an existing item (the lifecycle path clients use while dragging).
  const moveDrift = [];
  for (let round = 0; round < Math.min(10, items.length); round += 1) {
    const itemId = items[round];
    const state = await api(`/api/v1/trips/${trip.tripId}/board`, { token: leader.accessToken });
    const item = state.items.find((i) => i.itemId === itemId);
    const sentAt = performance.now();

    leaderClient.socket.send(JSON.stringify({
      event: 'trip.board.move',
      payload: { itemId, dayIndex: 0, startTime: '09:00:00', endTime: '10:00:00', positionVersion: item.positionVersion }
    }));

    const arrivals = await Promise.all(followerClients.map((c) => nextEvent(c, 'trip.board.update')));
    arrivals.forEach(() => moveDrift.push(performance.now() - sentAt));
    await sleep(25);
  }

  // 3. Socket round-trip latency.
  const pingLatency = [];
  for (let i = 0; i < 15; i += 1) {
    const clientSentAt = Math.round(performance.now());
    leaderClient.socket.send(JSON.stringify({ event: 'trip.sync.ping', payload: { clientSentAt } }));
    await nextEvent(leaderClient, 'trip.sync.pong');
    pingLatency.push(performance.now() - clientSentAt);
    await sleep(10);
  }

  // 4. Concurrent move on the same item with the same version: exactly one writer may win.
  const contested = items[0];
  const before = await api(`/api/v1/trips/${trip.tripId}/board`, { token: leader.accessToken });
  const contestedItem = before.items.find((i) => i.itemId === contested);

  const racers = [leaderClient, followerClients[0]];
  const raceResults = await Promise.all(racers.map(async (client, index) => {
    client.socket.send(JSON.stringify({
      event: 'trip.board.move',
      payload: { itemId: contested, dayIndex: 0, startTime: index === 0 ? '16:00:00' : '17:00:00', endTime: index === 0 ? '17:00:00' : '18:00:00', positionVersion: contestedItem.positionVersion }
    }));

    const outcome = await Promise.race([
      nextEvent(client, 'trip.error', 3000).then((f) => ({ outcome: 'rejected', message: f.payload.message })),
      nextEvent(client, 'trip.board.rejected', 3000).then((f) => ({ outcome: 'rejected', message: 'stale position version' })),
      sleep(1500).then(() => ({ outcome: 'accepted' }))
    ]);
    return { client: index === 0 ? 'leader' : 'traveller-1', ...outcome };
  }));

  const after = await api(`/api/v1/trips/${trip.tripId}/board`, { token: leader.accessToken });
  const finalItem = after.items.find((i) => i.itemId === contested);

  // 5. REST latency on the hot read path, and AI concierge latency.
  const boardLatency = [];
  for (let i = 0; i < 20; i += 1) {
    const started = performance.now();
    await api(`/api/v1/trips/${trip.tripId}/board`, { token: leader.accessToken });
    boardLatency.push(performance.now() - started);
  }

  const aiLatency = [];
  const aiAnswers = [];
  for (let i = 0; i < 10; i += 1) {
    const started = performance.now();
    const answer = await api(`/api/v1/trips/${trip.tripId}/ai/ask`, {
      method: 'POST',
      token: leader.accessToken,
      body: { question: 'Suggest a vegetarian dinner under 25 per person within 2 km', anchorItemId: items[i % items.length] }
    });
    aiLatency.push(performance.now() - started);
    aiAnswers.push({ suggestedVenueId: answer.suggestedVenueId, sources: answer.sourceEvents.length, candidates: answer.candidates.length });
  }

  const analytics = await api(`/api/v1/trips/${trip.tripId}/analytics`, { token: leader.accessToken });

  for (const client of [leaderClient, ...followerClients]) client.socket.close();

  const report = {
    generatedAt: new Date().toISOString(),
    api: API,
    clients: CLIENTS,
    rounds: ROUNDS,
    tripId: trip.tripId,
    boardSyncDriftMs: summary(drift),
    moveDriftMs: summary(moveDrift),
    socketRoundTripMs: summary(pingLatency),
    boardReadMs: summary(boardLatency),
    aiConciergeMs: summary(aiLatency),
    concurrentMove: { racers: raceResults, finalStartTime: finalItem?.startTime, finalVersion: finalItem?.positionVersion },
    aiAnswers,
    sessionAnalytics: {
      peakConcurrentPlanners: analytics.peakConcurrentPlanners,
      conciergeQuestions: analytics.conciergeQuestions,
      conflictsFlagged: analytics.conflictsFlagged,
      conflictsResolved: analytics.conflictsResolved,
      itemsPinned: analytics.itemsPinned,
      finalPerPerson: analytics.finalPerPersonBudget?.map((p) => ({ name: p.displayName, total: p.total }))
    },
    targets: { syncDriftMs: 100, boardReadMs: 200, aiMs: 3000 }
  };

  writeFileSync(new URL('./last-run.json', import.meta.url), JSON.stringify(report, null, 2));
  console.log(`drift p95 ${report.boardSyncDriftMs.p95}ms | move p95 ${report.moveDriftMs.p95}ms | ping p95 ${report.socketRoundTripMs.p95}ms | board p95 ${report.boardReadMs.p95}ms | ai p95 ${report.aiConciergeMs.p95}ms`);
}

main().catch((error) => {
  console.error('Harness failed:', error.message);
  process.exit(1);
});
