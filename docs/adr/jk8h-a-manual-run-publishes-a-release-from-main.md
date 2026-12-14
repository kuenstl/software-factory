# ADR-jk8h: A manual run publishes a release from main

- **Status:** Accepted
- **Date:** 2026-12-14
- **Requirements:** REQ-017

## Context

ADR-w4gg publishes a release when someone pushes a tag `vMAJOR.MINOR.PATCH`. Pushing a tag needs
git on a computer. GitHub's web pages make a tag only together with a release, published at once
without installers. With such a release the `release` job would fail, and it is not certain that
a tag made there starts the `push` run at all. Releasing should also work from a phone's browser.

## Decision

`build.yml`'s manual run (`workflow_dispatch`) takes an optional input `release`, the version tag,
such as `v0.2.0`. Run on `main` with a version, the workflow builds everything as for a pushed
tag, the `desktop` job gives the installers that version, and the `release` job creates the
release with `gh release create <tag> --target <the commit built>`, which also creates the tag.
The job fails, and publishes nothing, when the run is not on `main` or the tag already exists.
A tag created with the workflow's own token starts no further workflow run, so the release is
built once. Without the input a manual run builds as before (ADR-0067). The tag push of ADR-w4gg
stays as it is.

## Alternatives

- **Creating the tag on GitHub's release page and letting the run fill the release:** the release
  is public before its files exist, and whether that tag starts a run is not verified.
- **Triggering on `release: published`:** together with the tag's own `push` run it may build twice.

## Consequences

Releasing from a browser: Actions, Build, "Run workflow" on `main`, enter `v0.2.0`. A wrong branch
or an existing tag is reported only after the build, by the `release` job.
