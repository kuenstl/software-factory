# ADR-0082: The chat polls what the agent is doing during a request

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-002, REQ-037

## Context

A refinement turn with a real agent takes from a few seconds to minutes: the agent reads the code
before the first question and again for the rules (ADR-0073), and every turn is one agent session.
All that time the chat showed only "Thinking…", so the developer could not tell a slow turn from a
stuck one. The agent runtimes already ask the host before every tool use (`IAgentHost.Decide`), so
the factory knows which file the agent reads at any moment. The turn itself is one HTTP request that
returns the saved refinement; a new feature has no refinement id until that request returns.

## Decision

- **The page names the request.** A chat write (start, reply, a new feature's first message) sends a
  random key in the `X-Factory-Activity` header; an endpoint filter on `/api/refinements` follows that
  request under the key in `AgentActivities`, an in-memory singleton, until the request ends.
- **The service and the agent report without new parameters.** `AgentActivities` finds the request's
  entry through an async-local, as a logging scope does. `RefinementService` names the step
  ("Reading the code", "Writing the rules"); the prompt carries an `IProgress<string>` bound to the
  entry, and `CollectingHost` reports each *allowed* tool use in a few words (`ToolActivity`):
  a path relative to the repository, never a command's text.
- **The page polls.** While it waits, the page reads `GET /api/refinements/activity/{key}` once a
  second (204 when nothing runs under the key) and shows the step, the latest tool use, how many and
  the time waited. Only the step is in the status region screen readers announce.
- Nothing is stored or audited: an entry lives as long as its request.

## Alternatives

- **Live updates (REQ-030, ADR-0032).** The event stream carries area names only and makes pages
  reload their data; a tool use every second would reload the whole refinement page each time, and a
  new feature has no page data to reload yet. Polling one small endpoint while one request is open
  is simpler and costs one local request a second.
- **Streaming the turn's answer.** The agent answers with one JSON object parsed at the end; streaming
  would change every endpoint of the chat and the runtimes' contract for little more than this gives.
- **Keying by refinement id.** A refinement that starts, or a new feature, has no id until the
  request returns; a key from the page works for all of them.
- **Passing the reporter as a parameter through the service.** Every chat entry point (start, reply,
  move on, add context, send back, start over) would carry it to the two places that ask the agent.

## Consequences

- The developer sees the agent at work ("Reading src/Acme.Thermostat/Thermostat.cs") instead of a bare
  "Thinking…", and can tell a long turn from a stuck one.
- A runtime that calls `Decide` on another thread still reports to the right request: the reporter is
  bound to the entry when the prompt is built.
- At most 100 requests are followed at once; a key already in use follows nothing new.
- Other chat writes (move on, add context, send back, start over) can send a key too; the page shows
  the activity for start, reply and a new feature's first message for now.
