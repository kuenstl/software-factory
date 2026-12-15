## REQ-mj26: Critic rounds before the pull request

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** AI review bots that post everything get ignored: most of their comments lead to no change, and every fix starts a new review round (workshop station 5). The factory already has critics, the risk-based review's two passes (REQ-007); they run only after the pull request is open, so everything they find reaches people. The implementing run should meet its own critics first, fix what they find and hand people only what is left, together with the reason a person has to decide it. Agents check the code; people decide what it should do (ADR-z93g).
- **Gherkin:** `Acceptance/Features/CriticRounds.feature`
- **Tests:** `Review/CriticRulesTests`, `Configuration/CriticRoundsConfigTests`, `Bundles/BundleStoreTests` (round bundles), `Executors/FakeExecutorTests` (critic round), `Executors/BuildAgentExecutorTests` (start patch), `Executors/CopilotSdkExecutorTests` (start patch), `Review/ReviewServiceTests` (escalation), `Runs/NightRunnerTests` (review time-out), Reqnroll `CriticRounds.feature`, Vitest `ui/src/lib/critic-rounds.test.ts`
- **Implementation:** `factory/run-types.yaml` (`criticRounds`), `factory/review/fix-critics.md`, `Factory.Core/Review/CriticRules.cs`, `Factory.Core/Configuration/*`, `Factory.Core/Bundles/*`, `Factory.Core/Execution/WorkspaceInfo.cs`, `Factory.Core/Domain/RunResult.cs` (`CriticRounds`, `Escalations`), `Factory.Core/Domain/ReviewFinding.cs` (`Escalation`), `Factory.Executors/Copilot/CopilotSdkExecutor.cs`, `Factory.Executors/BuildAgent/*`, `agent/factory-ai-run.sh`, `Factory.Executors/Fake/FakeExecutor.cs`, `Factory.Executors/Fake/DemoTeamCityAgent.cs`, `Factory.Web/Hosting/NightRunner.Critics.cs`, `Factory.Web/Hosting/ReviewService.cs`, `Factory.Web/Api/ApiContracts.cs`, `ui/src/lib/critic-rounds.ts`, `ui/src/lib/components/FindingRow.svelte`, `ui/src/routes/implementation/[id]/+page.svelte`

### User story

As a reviewer, I want the factory's run to fix what its own critics find before it opens the pull request, and to tell me why each finding that is left needs me, so that I read few comments and only those a person has to decide.

### Acceptance criteria

1. **Configured per run type.** `criticRounds` in `run-types.yaml` gives a run type's most fix rounds, 0 to 3; without it 0, and no critic runs before the pull request. A run type with rounds needs `factory/review/fix-critics.md`, a prompt template with the sections every run prompt has. Rounds at autonomy `report`, rounds on the `reviewFixRunType` and a number outside 0 to 3 are configuration problems. The demo configuration gives `implement-ticket` 2 rounds.
2. **Critics before anything is pushed.** When a run with rounds has a verified patch (REQ-013), and before its branch is pushed, the factory reviews the patch as the review station reviews a pull request (REQ-007 AC1 to AC4, AC8 to AC10): hunks with their context, the zone's tier, two passes, only findings both passes agree on. The reviewer sessions get the same data as after the pull request, never the run report or the trajectory.
3. **Each finding is routed.** A kept finding is **escalated** to a person when its file is in a risk zone of tier high (`risk-zones.yaml`, not a tier the reviewer raised), or when its category is spec deviation (it is about the spec or intent, not the code). Otherwise it goes to a **fix round** when its severity is minor or higher and its confidence medium or higher. Any other finding (info, or low confidence) is a **note**: it is not fixed and reaches the review board as any finding.
4. **A fix round.** While findings go to a fix round and rounds are left, the run's executor runs again with a new bundle: the run's ticket, spec, plan and visible features, the findings it is to fix and the diff so far, the findings and the diff as untrusted data (QUAL-004), and the prompt `review/fix-critics.md`. Its workspace is the run's base commit with the patch so far applied and not committed, so the executor returns the whole change against the base commit. The build-agent executor gets the patch so far in the bundle zip and the agent script applies it before the agent starts. The round has the run type's budget, tools and protected paths.
5. **A round is checked like the run.** The new patch goes through the patch guard with the run's rules and through verification (tests, hidden scenarios, fail-to-pass or pass-to-pass and mutation testing as the run type says). A round whose execution fails, whose patch the guard rejects or whose verification fails is discarded: the run keeps the patch so far and its verification, the rounds end, and the findings that were sent to it are escalated ("round N failed: …"). A discarded round never fails the run. When the critics' review itself fails (a reviewer error or time-out), that review is recorded as "not reviewed: …", the rounds end, the findings sent to the round before it are escalated ("the critics could not review after round N"), and the run goes on with its verified patch.
6. **Rounds end.** After a round that is kept, the critics review the new patch again. The rounds end when no finding goes to a fix round, when the run type's rounds are used up, or when a round changed nothing. Findings that would go to a fix round when the rounds end are escalated: "the implementer left it unchanged in round N" after a round that changed nothing, else "still reported after N rounds".
7. **Changes a person must see.** A kept round whose change against the patch before it removes or changes a line of a test file (one the base commit has, or one the patch before it added), or removes or changes a public or protected declaration of a C# source file, ends the rounds and is escalated for the run: "round N changed tests: <files>" or "round N changed a public API: <declarations>". The change stays in the patch; a person decides it on the pull request.
8. **The run records the rounds.** The run's result keeps each round (0 is the first review): its number, the findings the critics kept, the findings sent to fix, and what happened (fixed, unchanged, discarded with its reason). It keeps every escalation with its file, line, category, the finding's reason and why a person must decide; one of the run has no file. The tokens and the duration of the rounds count toward the run's.
9. **What reaches the pull request.** The verified patch after the last kept round is pushed and opened as the pull request (REQ-005). Its description has a section "Critic rounds" with each round and each escalation and its reason. The review station then reviews the pull request as before (REQ-007 AC11). A new finding that matches an escalation (same file, within 2 lines, same category) carries why a person must decide; the review board shows it as "Needs a person: <why>". The run's page shows the rounds and the escalations.
10. **The API** names, per run, the critic rounds and the escalations (`GET /api/runs/{id}`), and per finding its escalation (`GET /api/review`) (REQ-019).
11. **Demo mode** runs the rounds without customer systems (QUAL-003): the FakeExecutor's critic round has no canned fix, so it returns the patch so far and says in its run report that it left the findings unchanged. ACME-101 v1's night end is escalated as about the spec, its missing test as left unchanged.

### Business rules

- Rounds are counted from 1; round 0 is the critics' first review of the verified patch.
- The test files and the C# declarations of AC7 are those the patch guard knows (`PatchGuard.IsTestFile`); a declaration is a removed line (against the base commit), or a line the patch before the round added that the round's patch no longer adds, that starts with `public ` or `protected ` once its indentation is gone.
- A run that is not verified, a review fix run (REQ-nj7d) and a report run never get critic rounds.
- The executor of every round is the run's executor; the round's bundle is stored next to the run's (`run-<id>-critic-<round>`) and never rebuilt.

### Out of scope

- Build warnings and analyzers as critics: the test command decides what builds (REQ-013).
- A limit on the number of comments posted: posting stays a person's click (REQ-007 AC12).
- Critic rounds after the pull request is open: those are review fixes, started by a person (REQ-nj7d).

### Open questions

- None.
