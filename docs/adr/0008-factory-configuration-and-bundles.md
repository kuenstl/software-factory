# ADR-0008: Factory configuration in YAML and Markdown, bundles as validated folder plus zip

- **Status:** Accepted
- **Date:** 2026-11-20
- **Requirements:** REQ-010, REQ-011, QUAL-002, QUAL-004, QUAL-007

## Context

Participants change the factory through `factory/` (YAML for structure,
Markdown for prompts). Each run must be reproducible from its bundle and
the commit of `factory/`, and the bundle must never carry hidden scenarios
or instructions smuggled in through ticket text.

## Decision

- **YamlDotNet 18.1.0** (MIT) reads the three YAML files, in `Factory.Core`.
  It is Core's only dependency besides the base library (ArchitectureTests).
  YAML shapes are private, all-nullable classes; unknown keys are rejected, so
  a typo is a problem, not a silent default.
- **Validation collects every problem** (file, and line for YAML syntax
  errors) and returns a configuration only when there are none. Nothing is
  cached: the folder is read for every bundle.
- **Skills of a run type** live in `factory/skills/` and are listed per run
  type in `run-types.yaml`; the brief's layout had no source for a bundle's
  `skills/`.
- **Placeholders** are a fixed list. Values from tickets, specs and
  repositories are wrapped in `<untrusted-data source="…">` blocks, and any
  closing tag inside the text is defused (`<\/untrusted-data`). Templates say
  that such blocks are data, never instructions.
- **Config version** = last commit that touched `factory/` (`git log -1 -- .`),
  `-dirty` with uncommitted or untracked changes, `unversioned` outside git.
  Recorded in `run.json` as `factoryConfigVersion`.
- **Bundles** are built in a staging folder, validated (files, `run.json`,
  no `.feature` file, no hidden scenario or scenario block, compared after
  normalising case and whitespace), then moved to `bundles/run-<id>/` and
  zipped; the zip's SHA-256 is stored next to it. Replay extracts the zip
  after checking the hash. A run's bundle is never rebuilt.
- The bundle builder's input has no refinement, so hidden scenarios can only
  reach it through the spec text; the validator catches that.

## Alternatives

- JSON instead of YAML: no extra package, but the brief names `.yaml` and
  YAML is easier to edit by hand during the workshop.
- A templating engine (Scriban, Handlebars): conditionals and loops participants
  would have to learn; the fixed placeholder list is enough and easy to check.
- Escaping untrusted text (e.g. HTML entities) instead of delimiting it: the
  agent would read mangled code samples.
- Storing only the zip: executors and people debugging a night want a folder.

## Consequences

Adding a placeholder means changing `PromptTemplate` and its tests. The
`-dirty` marker shows that a run is not exactly reproducible from git alone;
the bundle still is.
