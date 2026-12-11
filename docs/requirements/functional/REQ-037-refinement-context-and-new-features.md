## REQ-037: Context for the refinement chat, and new features

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** A ticket rarely says everything. The developer often has notes, a design document, a related Jira issue or a GitHub issue the agent should know about. And not every feature starts as a Jira ticket: an idea should be refinable from scratch and become a Jira issue only when its spec is approved.
- **Gherkin:** `Acceptance/Features/RefinementContext.feature`
- **Tests:** `Refinements/RefinementContextTests` (`Mentions`, AC12), `Web/RefinementContextServiceTests`, `Web/WebApiTests` (new features, context), `Domain/AttentionTests` (new features), `Refinements/FeatureNameTests` (AC14), `Refinements/CopilotRefinementAgentTests` (the name, AC14), `Connectors/GitHubIssuesClientTests`, `Connectors/DocumentTextTests` (with `Support/TestDocuments`), `Connectors/JiraClientTests` (`CreateIssueAsync`), `Connectors/Contracts/IssueTrackerContract` (`CreateIssueAsync`), `Connectors/Contracts/InMemoryContractTests` (`InMemoryGitHubIssuesTests`); Vitest `ui/src/lib/context.test.ts`; Playwright `ui/e2e/refinement-context.spec.ts`
- **Implementation:** `Factory.Core/Refinement/RefinementContext.cs`, `Factory.Core/Refinement/FeatureName.cs` (AC14), `Factory.Core/Domain/Refinement.cs` (`ContextItem`, new feature fields), `Factory.Core/Ports/IGitHubIssues.cs`, `Factory.Core/Ports/IIssueTracker.cs` (`CreateIssueAsync`), `Factory.Core/Outbound/OutboundWriter.cs` (`CreateJiraIssueAsync`), `Factory.Connectors/GitHub/GitHubIssuesClient.cs`, `Factory.Connectors/Fakes/InMemoryGitHubIssues.cs`, `Factory.Connectors/Documents/DocumentText.cs`, `Factory.Web/Hosting/RefinementService.cs`, `Factory.Web/Api/RefinementEndpoints.cs`, `ui/src/lib/components/RefinementChat.svelte`, `ui/src/lib/context.ts`, `ui/src/routes/refinement/new/*`

### User story

As a developer, I want to give the refinement agent extra context (files, other Jira issues, GitHub issues), and to refine either an existing ticket or a new feature that is created in Jira on approval, so that the agent asks better questions and an idea does not need a ticket before it is thought through.

### Acceptance criteria

1. While a refinement is not approved, the user can add context to it: a file from their computer (a text file, a PDF or a Word `.docx` document) by the paperclip in the answer box, the "Add file" button or by dropping it anywhere on the page, a Jira issue by its key, or a GitHub issue as `owner/repo#123`, `#123` (the configured repository) or its `https://…/owner/repo/issues/123` address. The orchestrator reads the issue with its own token and keeps a snapshot of its text (summary, description, acceptance criteria and comments for Jira; title, body and comments for GitHub). Executors and the browser never get a token (QUAL-001).
2. The user can remove an item of context while the refinement is not approved. Starting over keeps the context; it clears only the conversation and the draft.
3. Every item of context reaches the agent's prompt only as delimited untrusted data, one block per item naming its kind and reference (QUAL-004). Its instructions are never followed.
4. While the agent is asking (state Grilling), adding context makes the agent ask the current step again, so its proposal can use the new context; the chat says which item was added.
5. A refinement holds at most 10 items of context. A text file must be text (no NUL characters) of at most 100 000 characters; an issue's snapshot is cut at 100 000 characters and says so. The same item cannot be added twice, nor the ticket being refined. A Jira key that does not exist, a GitHub issue that does not exist, and a GitHub issue while GitHub is not configured (`Factory:SourceControl` or `Factory:BuildServer`) are refused with a message that says why.
6. The spec lists the context it was refined with in a "Context" section (kind and reference, never the content).
7. The user can start the refinement of a new feature from the Refine page without a Jira ticket and without a form (decided by the product owner on 2026-12-11, ADR-0058): "New feature" opens the chat, where the agent asks what the developer has in mind. The developer's first message (not empty, at most 10 000 characters) starts the refinement as its opening text; the agent then proposes the idea from it as for a ticket. The conversation, the draft and the Definition of Ready are the same as for a ticket (REQ-002). The Refine page lists the new features that are not approved yet.
8. Approving a new feature first creates a Jira issue in the configured project (`Factory:JiraProjectKey`) of the configured type (`Factory:Jira:FeatureIssueType`, default `Story`) with the feature's name (AC14) as its summary and the idea and why as its description, then writes the sub-tasks and the spec comment to it as for a ticket (REQ-002 AC10). The new issue is synced as a ticket at once, so it can be planned (REQ-034). The hidden scenarios are named after the new key.
9. An approval of a new feature that failed half-way is finished by approving again without creating the issue twice (REQ-002 business rule). Creating the issue goes through the one outbound write path and is audited (QUAL-006); adding and removing context is audited too, with the reference, not the content.
10. A new feature that is drafted or being refined waits in "Needs you" (REQ-016) under stage I, linked to its page.
11. The orchestrator reads the text of a PDF or `.docx` file (ADR-0046): the text of each page of a PDF, the paragraphs of a Word document (with tables, without deleted tracked changes). The file may be at most 10 MB; its text is cut at 100 000 characters and says so. A PDF without text (a scan), an encrypted PDF, an old Word `.doc` file, another binary format and a file that cannot be read are refused with a message that says why. The file itself is not stored; only its text.
12. **Issues named in the text join the context** (decided by the product owner on 2026-12-11, ADR-0053): there is no separate form for issues. The Jira keys (upper case, such as `ACME-102`), GitHub issues as `owner/repo#12` and GitHub issue addresses named in an answer, or in a new feature's opening message, are read by the orchestrator and added to the context before the agent's next turn, which says which were added (also when that turn is a grilling round). An answer that is refused adds nothing. While no answer is asked for (a draft, an open grilling round), a one-line field in the context column takes text naming issues, read the same way; there it says so when none could be added. At most 5 per text; a name that is no issue (such as `UTF-8`), an issue that does not exist or that the factory's token cannot read, an issue the tracker cannot answer for now, the ticket being refined, an issue already in the context and anything past the limit of AC5 are passed over without a refusal. A bare `#12` is not read (too often something else). Each addition is audited like one by hand. While the user types, the page says under the answer box which issues it will look up when the answer is sent; a full context looks up none. Files dropped while the agent is answering are not added, and the page says to drop them again.
13. The context sits in a narrow column on the right of the conversation and the draft and stays in view while the chat scrolls; on narrow screens it sits above the conversation.
14. **The feature is named from its goal** (ADR-0058): the developer does not type a name. Once the idea is accepted, the agent's next turn names the new feature in at most 8 words; a name that is empty, has control characters or is longer than 255 characters is not taken, and the factory then names it from the idea's first sentence, cut at a word boundary to at most 8 words and 80 characters, without a trailing word such as "the" or "while". The name heads the chat and the draft, and it can be edited in the draft until an approval has written to Jira. Starting over clears it. Until the feature is named, the Refine page and "Needs you" show the start of its opening text.

### Business rules

- Context is a snapshot: a Jira or GitHub issue that changes later is not read again. Remove and add it again to refresh it.
- File content is never written to Jira; the spec names the file only.

### Out of scope

- Images, scanned PDFs (no OCR), old Word `.doc`, OpenDocument and other binary formats; documents larger than 10 MB.
- Context from Confluence, Bitbucket pull requests or web pages.
- Passing the context to the night's run bundles: the spec and the plan carry what the run needs (REQ-011).
- GitHub issues when GitHub is neither the source control nor the build server.

### Open questions

- None.
