# ADR-0032: Live updates are Server-Sent Events that name the changed areas

- **Status:** Accepted
- **Date:** 2026-12-09
- **Requirements:** REQ-030, REQ-019, REQ-020, REQ-017

## Context

ADR-0019 left live updates for later: "polling or a SignalR hub". Until now a page read
its data again only after its own write, so night progress, another person's refinement
or a new review stayed invisible until a reload. The UI signs in to the desktop backend
with a bearer token in the `Authorization` header (ADR-0030), never in the address,
because addresses end up in logs and history. In a browser, a WebSocket and an
`EventSource` cannot send that header; SignalR's JavaScript client then puts the token in
the query string (`access_token`).

## Decision

- The backend offers one stream, `GET /api/events`, as Server-Sent Events
  (`TypedResults.ServerSentEvents`, part of ASP.NET Core 10). It needs a sign-in like every
  other API endpoint. It opens with a `ready` event, then sends `changed` events whose data
  is an area: `tickets`, `refinements`, `runs`, `reviews` or `audit`.
- Events carry no data. A page reads its data again through the API it already uses, so
  there is one way data reaches the UI and no second contract to keep in step.
- The areas come from the database, not from the services: an EF Core
  `SaveChangesInterceptor` (`ChangeFeedInterceptor`) reads which entity types a save adds,
  changes or deletes, maps each to its area (an owned entity counts for its owner) and
  announces them on the `ChangeFeed` after the save succeeded. Every writer, the night runner
  included, is covered without a call of its own; a test fails when an entity has no area.
- The `ChangeFeed` keeps, per subscriber, the areas not read yet and a wake-up signal of
  capacity one: a slow client gets each area once, and its memory stays bounded.
- The stream ends when the client goes away or the application stops
  (`IHostApplicationLifetime.ApplicationStopping`), so it never holds up a shutdown. While
  nothing changes it sends a `ping` event every 15 s (`ChangeFeed.KeepAlive`): proxies such as
  nginx close a connection that is silent for 60 s, and the UI needs a sign of life to tell a
  quiet stream from a dead one. An SSE comment would do the same, but
  `TypedResults.ServerSentEvents` writes only events.
- The UI reads the stream with `fetch` and a small parser (`ui/src/lib/live.ts`), with the
  same `Authorization` header as every other request, and connects again after 1 s, doubling
  to at most 30 s, also when the stream has said nothing for 45 s (after a laptop slept, the
  connection can look open while nothing arrives). Each load function declares the areas it
  shows with `depends('factory:<area>')`; a `changed` event calls `invalidate` for that area,
  and every `ready` calls `invalidateAll`, the first one included: the page loaded its data
  before the stream was subscribed, and a change in between would otherwise stay unseen. The
  sidebar shows "Live" or "Reconnecting…".

## Alternatives

- **SignalR:** groups, a typed hub and transport fallback, but a second client package and a
  token in the query string for WebSockets in the desktop app. The factory has one kind of
  message, from server to client, which SSE carries over plain HTTP.
- **`EventSource`:** the browser's own SSE client, with reconnection built in, but it cannot
  send the `Authorization` header.
- **Polling every few seconds:** the simplest code, but a page reads everything all the time
  and still lags behind.
- **Publishing from each service:** explicit, but every new save would need a call, and a
  missed one stays unnoticed; the interceptor covers them all in one place.
- **Pushing the changed data:** fewer reads, but a second shape of every page's data.

## Consequences

- An open page reads its data again after every change of an area it shows, also its own
  writes (a write and its announcement may read twice). Pages that keep user input check
  whether their data really changed before they replace it (REQ-030 AC6).
- Every open tab holds one HTTP connection; on a team server (REQ-018) that counts against
  the connection limits of the host.
- A change made outside the factory's database (in Jira or Bitbucket directly) is not
  announced; pages show it after their next read.
