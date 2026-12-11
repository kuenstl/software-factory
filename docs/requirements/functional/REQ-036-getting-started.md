## REQ-036: Getting started page

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** After the setup (the installer and its secrets in REQ-017, the Windows Server install in REQ-018, real mode in REQ-031) a developer opens a factory they have never used. One page should say whether the setup worked and how a ticket goes through the four stages, so that the first day does not start with the docs.
- **Gherkin:** `Acceptance/Features/GettingStarted.feature`
- **Tests:** Vitest `ui/src/lib/onboarding.test.ts`; Playwright `ui/e2e/getting-started.spec.ts`, `ui/e2e/pages.spec.ts` (navigation)
- **Implementation:** `ui/src/lib/onboarding.ts`, `ui/src/routes/start/*`, `ui/src/routes/+page.svelte` (notice), `ui/src/routes/+layout.svelte` (navigation)

### User story

As a developer who has just set up the factory, I want one page that checks the setup and walks me through my first ticket, so that I know the factory can work tonight and what to do first.

### Acceptance criteria

1. The UI has a "Getting started" page at `/start`, linked in the navigation's "Factory" group.
2. Its "Setup" section names the mode in one line (in demo mode on a desktop backend, the line points to the first-run wizard of REQ-017 AC5: in the app's window with a "Switch to real mode" button, REQ-017 AC5.6; in a browser to the app's "Set up…") and checks four things from `/api/health`, each with a state as a dot and a word: tickets synced from the issue tracker, Jira or GitHub Issues (REQ-039) (how many and when; "Problem" with the error when the last sync failed; "Not yet" before the first sync), a valid factory configuration (its commit; "Problem" with the number of problems otherwise), at least one executor (by a readable name) and the night window (its times and limits). Commits and times are set in mono. A tally says how many of the four are done. A check that is not done says how to fix it, and the section links to Health & settings. When all four are done, the section folds them into one line that opens to show them.
3. Its "Your first ticket" section lists the four stages I–IV in workflow order, as the navigation names them, with one sentence on what a person does there. A stage with open items links to its page; stage I links to the first ticket waiting to be refined, by its key. The first stage with open items is the current one (stage I when none has any): its chip is filled and its link is the page's primary action. A stage with nothing open has no link and says when it opens.
4. The "Needs you" overview shows a notice that links to the getting-started page, until the person hides it with its "Hide" button or with "Go to Needs you" on the getting-started page. The choice is kept in the browser.
5. The page reads only `/api/health` and `/api/overview` (REQ-019) and shows ticket text as text only (REQ-020 AC3).

### Out of scope

- The first-run wizard of the desktop app (REQ-017 AC5): the page checks a setup, it does not make one.
- Connectivity checks and token expiry (REQ-008).
- Keeping the hidden notice per user on the backend.

### Open questions

- None.
