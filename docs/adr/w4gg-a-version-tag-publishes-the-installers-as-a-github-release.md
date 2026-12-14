# ADR-w4gg: A version tag publishes the installers as a GitHub release

- **Status:** Accepted
- **Date:** 2026-12-14
- **Requirements:** REQ-017

## Context

The installers exist only as artifacts of CI runs on `main` (ADR-0067): they need a GitHub
sign-in to download, are kept 14 days, and carry the version `0.1.0` from `tauri.conf.json`
whatever was built. Users should find a versioned download on the repository's Releases page.

## Decision

Pushing a tag `vMAJOR.MINOR.PATCH` (such as `v0.2.0`) runs the `Build` workflow for that
commit, all jobs included, as on `main`. In the `desktop` job,
`desktop/scripts/release-version.mjs` turns the tag into the version and writes
`{"version":"0.2.0"}` to `release.conf.json`, which `tauri build --config` merges over
`tauri.conf.json`, so the installers' names and metadata carry the tag's version. A tag of any
other shape fails the job. A last job, `release`, runs only for such a tag and only when the
documentation, .NET, UI and desktop jobs passed; it downloads the `desktop-Windows` and
`desktop-Linux` artifacts and creates the GitHub release of the tag with the NSIS installer,
the .deb and the AppImage (`gh release create --verify-tag --generate-notes`). It is the only job
with `contents: write`. A release that already exists for the tag makes the job fail rather
than replace its files.

The release stays in `build.yml`, as ADR-0067 argued against a second workflow that repeats the
desktop build steps.

## Alternatives

- **A separate release workflow:** the desktop build steps twice (ADR-0067).
- **Releasing from every push to `main`:** a release per merge, with no version a person chose.
- **Bumping `tauri.conf.json` and `Cargo.toml` in a commit per release:** the version in
  `Cargo.toml` is also in `Cargo.lock`, which `--locked` checks; a tag is one step instead of a
  commit and a tag that must agree.
- **Pre-release tags (`v1.2.3-beta.1`):** left out for now; Windows file versions take numbers
  only, and the simpler rule needs no check of how the NSIS bundler treats them.

## Consequences

Releasing is `git tag v0.2.0 && git push origin v0.2.0`. The run builds everything once more
(up to an hour). The installers are not signed (REQ-017, open question), so Windows SmartScreen
warns on download. `tauri.conf.json` keeps `0.1.0` for local and CI builds that are not releases;
the backend's own assembly version does not follow the tag.
