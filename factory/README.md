# factory/ — the team's factory configuration

Participants change the factory's behaviour here, not in code. The
orchestrator reloads these files per run and stores the git commit of this
folder with every run (REQ-010, QUAL-007).

Planned content (milestone 3):

```
prompts/<run type>/v1.md, v2.md   versioned run prompt templates
refinement/system.md              refinement agent instructions ("grilling")
refinement/spec-template.md
review/reviewer.md, review/skills/
risk-zones.yaml                   path globs -> tier (high, medium, low)
run-types.yaml                    per run type: prompt, allowed tools, protected paths, budgets
budgets.yaml                      max runs per night, budget per run, timeout
```
