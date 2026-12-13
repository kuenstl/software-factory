# ADR-2ksp: Run budgets in GitHub AI Credits

- **Status:** Accepted
- **Date:** 2026-12-13
- **Requirements:** REQ-008, REQ-010, REQ-014

## Context

The run budget limited a Copilot run by tokens and by premium requests (`maxPremiumRequests`).
Since 1 June 2026 GitHub meters Copilot in GitHub AI Credits (AIC): every model call costs its
input, cached and output tokens at the model's price per million tokens, and 1 AIC is USD 0.01.
Premium requests remain only for legacy annual Pro and Pro+ plans
([billing](https://docs.github.com/en/copilot/concepts/billing-and-usage/individuals/billing),
[models and pricing](https://docs.github.com/en/copilot/reference/copilot-billing/models-and-pricing),
[legacy premium requests](https://docs.github.com/en/copilot/concepts/billing/copilot-requests)).

A token count means little to a Copilot user: the same 400,000 tokens cost very different amounts
on different models. AIC is what their plan allowance and their bill are counted in.

The Copilot SDK (`Microsoft.Copilot.SDK` 2.0.12) reports the charge of each model call as
`AssistantUsageEvent.Data.CopilotUsage.TotalNanoAiu` ("Total cost in nano-AI units for this
request"); its docs say to divide nano-AIU by 1,000,000,000 to get AI Credits. `Data.Cost`, which
the executor used to count as premium requests, is the "model multiplier cost" of the old billing.

## Decision

- A run budget is `maxAiCredits` (AI Credits, decimals allowed) and `timeoutMinutes`, in
  `budgets.yaml` and per run type. `maxTokens` stays as an optional cap; it is the only spend limit
  for the Claude runtimes, which are not billed in AIC.
- `maxPremiumRequests` is read and ignored. The desktop app never overwrites the user's copy of
  `factory/` (ADR-tr8j), so rejecting the old key would stop every existing install at its next
  start; such a copy keeps loading, limited by its tokens and timeout until `maxAiCredits` is added.
- The Copilot executor adds `TotalNanoAiu / 1e9` per call and stops the run (`BudgetExceeded`) once
  the sum passes `maxAiCredits`. A call without a reported amount counts as zero: the token cap and
  the timeout still hold.
- The shipped budgets move from premium requests to ten times as many AI Credits (20 premium
  requests → 200 AIC, USD 2), a starting point each team adjusts to its models.
- The health page shows the budgets in AI Credits and shows the token column only when a budget
  sets `maxTokens`.

## Alternatives

- A price table per model in `factory/`: it would go stale with every price change, and the SDK
  already reports the charge.
- Reject the old key with a message naming the new one: clearer, but it stops existing desktop
  installs, whose `factory/` copy is never updated, until someone edits YAML.
- Keep premium requests next to AI Credits: they apply only to legacy plans and would show a limit
  that no longer stops anything.
- Drop `maxTokens`: Claude runs would have no spend limit besides the timeout.

## Consequences

- Team copies of `factory/` with `maxPremiumRequests` run without an AI Credits limit until the key is
  replaced; the health page then shows "No limit" in the AI Credits column.
- A BYOK model or a runtime version that reports no AIC is limited only by tokens and the timeout.
