# Trip War Room client (Angular 21)

Thin by design: sign in, open or join a room, then one board screen with the day canvas, budget panel,
venue pinning, the concierge and room chat. Standalone components, signals, typed reactive forms.

```bash
npm install --legacy-peer-deps     # the Angular CLI install needs this on this npm version
npm start                          # dev server on :4200, proxying /api and /ws to the API on :5311
npm run build
```

Run the API first:

```bash
cd .. && dotnet run --project src/TripWarRoom.Api --urls http://localhost:5311
```

The client holds the JWT in localStorage, attaches it to every API call through an interceptor, and passes
it to the socket in the query string because a browser cannot set headers on a WebSocket handshake. The
socket reconnects with a backoff and the server sends a fresh snapshot on reconnect, so a dropped connection
recovers without losing the board.

Not built yet: the admin venue-upload screen and the dashboard analytics view. Both endpoints exist and are
in the Postman collection.
