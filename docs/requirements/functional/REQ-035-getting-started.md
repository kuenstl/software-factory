## REQ-035: Getting started page

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** After the setup (the installer and its secrets in REQ-017, the Windows Server install in REQ-018, real mode in REQ-031) a developer opens a factory they have never used. One page should say whether the setup worked and how a ticket goes through the four stages, so that the first day does not start with the docs.

### User story

As a developer who has just set up the factory, I want one page that checks the setup and walks me through my first ticket, so that I know the factory can work tonight and what to do first.

### Acceptance criteria

1. The UI has a "Getting started" page at `/start`, linked in the navigation's "Factory" group.
2. Its "Setup" section names the mode and checks four things from `/api/health`, each with a state as a dot and a word: tickets synced from Jira (how many and when; "Problem" with the error when the last sync failed; "Not yet" before the first sync), a valid factory configuration (its commit; "Problem" with the number of problems otherwise), at least one executor (their names) and the night window (its times and limits). A tally says how many of the four are done. While one is not done, the section links to Health & settings.
3. Its "Your first ticket" section lists the four stages I–IV in workflow order, as the navigation names them, with one sentence on what a person does there and a link to the stage's page. Stage I links to the first ticket waiting to be refined, by its key, when there is one.
4. The "Needs you" overview shows a notice that links to the getting-started page, until the person hides it with its "Hide" button or with "Go to Needs you" on the getting-started page. The choice is kept in the browser.
5. The page reads only `/api/health` and `/api/overview` (REQ-019) and shows ticket text as text only (REQ-020 AC3).

### Out of scope

- The first-run wizard of the desktop app (REQ-017 AC5): the page checks a setup, it does not make one.
- Connectivity checks and token expiry (REQ-008).
- Keeping the hidden notice per user on the backend.

### Open questions

- None.
