## REQ-038: EARS rules and separate feature files

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** The workshop teaches station 1 as "EARS states the rule, Gherkin shows an example": one rule in one of five sentence patterns, then one or more Given/When/Then scenarios for it. The agent writes failing tests from the visible scenarios; the team keeps one or two back as hidden scenarios to score the run. Until now a rule was a free-text name, every example became a hidden scenario, and the same examples were also listed in the spec, so the agent saw them anyway.
- **Gherkin:** `Acceptance/Features/EarsAndFeatureFiles.feature`
- **Tests:** `Refinements/EarsRequirementTests`, `Refinements/RefinementDraftTests` (visible and hidden files, spec, Definition of Ready), `Refinements/RefinementConversationTests` (EARS refusal), `Bundles/BundleStoreTests` and `Bundles/BundleValidatorTests` (`features/`), `Web/RefinementServiceTests` (hide an example), `Web/HiddenScenariosOffTests` (AC10), `Web/WebApiTests`; Vitest `ui/src/lib/syntax.test.ts` (`highlightSentence`); Playwright `ui/e2e/refinement-chat.spec.ts`, `ui/e2e/demo-day.spec.ts`
- **Implementation:** `Factory.Core/Refinement/EarsRequirement.cs`, `Factory.Core/Refinement/RefinementDraft.cs`, `Factory.Core/Refinement/GherkinExamples.cs`, `Factory.Core/Bundles/*`, `Factory.Web/Hosting/RefinementService.cs`, `Factory.Web/Api/RefinementEndpoints.cs`, `Factory.Web/Hosting/NightRunner.cs` (AC10), `Factory.Core/FactoryMode.cs` (AC10), `ui/src/lib/syntax.ts`, `ui/src/lib/components/Sentence.svelte`, `ui/src/lib/components/RefinementChat.svelte`

### User story

As a developer refining a ticket, I want every rule written as an EARS requirement and its examples split into visible and hidden feature files, so that the agent implements against clear rules and visible scenarios while the hidden ones still measure the result.

### Acceptance criteria

1. In the rules step each line is one rule written as `<name>: <EARS sentence>`. The sentence follows one of the EARS patterns, recognised by its first word and the word "shall": **ubiquitous** ("The … shall …"), **event-driven** ("When …, the … shall …"), **state-driven** ("While …, the … shall …"), **unwanted behaviour** ("If …, then the … shall …"), **optional feature** ("Where …, the … shall …"), or **complex** (a While clause together with a When clause). A line that has no name or no EARS sentence is refused with a hint that shows the form, and the chat stays on the rules step.
2. The draft shows each rule with its name, its EARS sentence and the name of its pattern.
3. Each rule has a **visible** feature file `<ticket key>-<rule slug>.feature` with one scenario per visible example, and, when at least one of its examples is hidden, a **hidden** feature file of the same name with one scenario per hidden example. Each feature file states the rule's EARS sentence under its `Feature:` line.
4. When the draft is built, the last example of every rule with two or more examples is hidden. In the draft the user can hide or show each example while the refinement is not approved; the feature files follow at once.
5. The Definition of Ready also requires that every rule is written in EARS and that every rule keeps at least one visible example.
6. The spec lists, for each rule, its EARS sentence, its pattern and its visible feature file, never an example. The Jira comment written on approval adds the visible feature files; it never contains a hidden example.
7. A run's context bundle holds the visible feature files in `features/`. A `.feature` file anywhere else in the bundle, or any text of a hidden scenario, fails validation (REQ-011).
8. Gherkin keywords (Feature, Scenario, Given, When, Then, And, But, tags and comments) and EARS keywords (When, While, If, then, Where, shall) are highlighted in the draft's feature files (the EARS line under `Feature:` included, wrapped rather than cut off), in the chat, in the rules of the Plan page and in the spec section of the review board, where a clause word after a comma counts in a line that says "shall" ("If …, then the … shall"). In the chat and the Plan page's prose only a line that is a rule (it says "shall") or a Given/When/Then example (it starts with "Given", or "When …, then …", and the step lines right after it) is highlighted; in ordinary prose a clause word stays plain ("…, and both read that table"). Highlighting only colours text; nothing from a ticket or repository becomes markup (QUAL-004).

9. The pull request of a run carries the visible and the hidden feature files of its refinement, without the `@factory-hidden` tag, in a second commit after verification (REQ-qj87 AC10, ADR-phw6); the hidden ones stay hidden until then.
10. Hidden scenarios are off by default and turned on with the machine setting `Factory:Scenarios:Hidden` (`false` by default, ADR-xj9m). While it is `false`: a draft hides no example, and every example is in the visible feature file; hiding an example is refused with "Hidden scenarios are turned off on this factory (Factory:Scenarios:Hidden)."; there is no check against today's code (refused, never started on its own), so no step definitions are written, and the Definition of Ready does not ask for one; approving a draft built while they were on shows its hidden examples first. A run is graded by its test command alone: a run type with `verifyFailToPass` or `verifyPassToPass` is verified without them and its summary says so, and the pull request gets no second commit (neither feature files nor step definitions). The draft shows no hide boxes, no check and no hidden section, only a line that hidden scenarios are off.

### Business rules

- Hidden examples reach only the orchestrator: never the spec, the bundle, a Jira comment or a sub-task. A sub-task names its rule's EARS sentence and its visible feature file, not the examples, so hiding an example never needs a sub-task to change.
- A refinement drafted before this requirement keeps its rules and hidden feature files; it misses the EARS check of the Definition of Ready until it is started over, and an approved one keeps working.
- The planning agent gets each rule as `<name>: <EARS sentence>` and the visible feature files, never a hidden one.

### Out of scope

- Editing a rule's EARS sentence or an example in the draft; start the step over instead (REQ-002).
- Checking the EARS sentence beyond its pattern (for example whether "the system" is the product's name).
- Running the visible scenarios in the orchestrator; the agent turns them into tests in the repository.

### Open questions

- None.
