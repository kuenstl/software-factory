# ADR-0025: Component tests for the Blazor pages with bUnit

- **Status:** Superseded by ADR-0028
- **Date:** 2026-11-24
- **Requirements:** QUAL-011, REQ-002, REQ-003, REQ-006, REQ-007

## Context

When the coverage gate was added (ADR-0024), the least-covered code was in
the Blazor pages' event handlers. That covers sending an answer, approving a
draft, planning runs, and accepting or posting a finding.
`WebApplicationFactory` tests only see the pages' first server-side render.
Interactive events need a component test host, and the demo app's services
behind it, so the handlers run against the same fakes as the acceptance
scenarios.

## Decision

- Use **bUnit** 2.15.2 (MIT, targets net10.0) in `tests/Factory.Tests`. The
  page tests live in `Web/Pages/*PageTests.cs`.
- `Support/PageHarness` renders a page in a `BunitContext` and falls back to
  a service scope of a `DemoApp`, so every page service is the demo-mode one.
  It signs in the demo user with bUnit's authorization double. `IEnumerable<IExecutor>`
  is passed on explicitly, because bUnit's container answers enumerables
  itself. The harness also seeds data the way the acceptance steps do:
  `ApproveAsync`, `PlanNowAsync`, `TickAsync`.
- Tests await the event they dispatch (`ClickAsync`, `SubmitAsync`,
  `ChangeAsync`), so no test waits on a timer. `WaitForAssertion` is used only
  for the first render after `OnInitializedAsync`.
- With these tests and new unit tests for the configuration loader, night
  runner, planner, tool policy and Copilot answer parsing, coverage rose
  from 88.5% line / 76.3% branch to 94.9% / 86.1%. The QUAL-011 thresholds
  are raised to **94% line / 85% branch**.

## Alternatives

- **Playwright against the running app:** it tests the real browser, but it
  needs a browser on every machine and in CI, and it is slower. It is the
  wrong tool for checking handlers.
- **Moving the handler logic out of the pages:** worth doing where a page
  grows logic. On its own it would leave the wiring between the markup and
  the services untested.

## Consequences

- The pages' interactive behaviour is now tested, including the error
  messages, disabled buttons and empty states.
- bUnit is a second test package that participants meet. It follows bUnit's
  v2 API (`BunitContext`, `Render<T>`), which is recorded in `docs/api-notes.md`.
- Page tests that run a demo night take several seconds each (git
  verification), so seeding a night is kept to the tests that need one.
