# ADR-0056: A new feature starts in the chat, and the agent names it from its goal

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-037 (AC7, AC8, AC14), REQ-002

## Context

A new feature (ADR-0045) started with a form: a summary of at most 255 characters and an optional
description, then the chat. The product owner decided on 2026-12-11 that a new feature starts
right away with the chat and that its name is deduced from the feature's goal. Before the idea has
been thought through, a developer has nothing good to type as a name. The name is still needed:
it becomes the summary of the Jira issue that approval creates.

## Decision

- **No start form.** "New feature" opens the chat page with one agent turn that asks what the
  developer has in mind. The first message is the feature's opening text (`FeatureDescription`).
  Only that message creates the refinement, so a page opened and left alone leaves nothing behind.
  From then on the conversation is the one of ADR-0045: the agent proposes the idea from the
  opening text.
- **The agent names the feature once the idea is accepted.** While a new feature has no name and
  its idea is answered, `RefinementPrompt.NameFeature` is set. The Copilot agent then adds a
  `"name"` (at most 8 words, from the idea) to its JSON answer, and `AgentTurn.Name` carries it.
  The service keeps it in `FeatureSummary`. The name comes from the idea the developer accepted,
  not from a proposal they might still change.
- **A fallback that never fails.** A name that is missing, empty, longer than 255 characters or
  holds control characters is not taken. `FeatureName.From` then names the feature from the idea's
  first sentence (at most 8 words, 80 characters, cut at a word boundary). The demo agent uses the
  same function.
- **The name stays the developer's.** The draft shows it in a field and saves it with the draft
  until an approval has written to Jira. Starting over clears it, with the answers.
- No new columns: `FeatureSummary` is empty until the feature is named, and lists show the start
  of the opening text until then (`FeatureName.Display`).

This supersedes ADR-0045 only where it says a new feature starts from a summary and a description.
The rest of ADR-0045 stands.

## Alternatives

- **The rule-based name alone:** needs no agent change, but names come out as long, plain first
  sentences. It stays as the fallback.
- **Naming the feature on its first message:** before the idea is agreed, the name would often
  describe something the conversation later changes.
- **Creating the refinement when the page opens:** abandoned pages would leave empty new features
  in "Needs you".

## Consequences

The Copilot prompt gets one more property, only on the turn after the idea is accepted. Files
cannot be added before the first message, because there is no refinement to hold them yet; issues
named in the first message still join the context (REQ-037 AC12). The API's `POST
/api/refinements/new` takes `{ "idea": "…" }` instead of a summary and a description.
