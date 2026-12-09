# ADR-0033: Open source under the MIT License

- **Status:** Accepted
- **Date:** 2026-12-09
- **Requirements:** QUAL-009

## Context

The repository had no license, so nobody outside could legally use, change or share
it, which defeats the point of a workshop framework that teams copy and adapt to their
own stack. All runtime dependencies are permissive (MIT, Apache-2.0, BSD-3-Clause). The
repository bundles the Geist fonts (SIL OFL 1.1) and a few Lucide icons (ISC, partly
MIT through Feather). lightningcss (MPL-2.0) runs inside Vite at build time only.

## Decision

- The project is licensed under the **MIT License** (`LICENSE`), copyright Michael Künstl.
- Third-party material checked into the repository keeps its license and is listed,
  with its license text, in `THIRD-PARTY-NOTICES.md`; the fonts' `OFL-Geist.txt` stays
  next to the fonts. The notices also list the build dependencies and their licenses.
- Contributions are accepted under the same license, inbound = outbound
  (`CONTRIBUTING.md`); no CLA and no sign-off is required.
- Vulnerabilities are reported privately through GitHub (`SECURITY.md`).
- `Directory.Build.props` and `ui/package.json` declare the license, so packages and
  assemblies carry it.
- A new runtime dependency under a copyleft license needs an ADR first.

## Alternatives

- **Apache-2.0:** adds a patent grant and a NOTICE file. More process than a
  workshop framework needs; MIT matches the dependencies.
- **AGPL-3.0 or MPL-2.0:** would oblige teams who adapt the factory to their on-prem
  stack to publish their changes. That stops exactly the adoption the workshop wants.
- **No license / source-available:** legally keeps everyone out.

## Consequences

- Anyone may use, change and redistribute the code, also in closed products, as long
  as they keep the copyright and license notice.
- The license does not cover trademarks: the Künstl name and brand and the vendor names
  (Jira, Bitbucket, TeamCity, GitHub Copilot) stay with their owners.
- Every new bundled asset must be added to `THIRD-PARTY-NOTICES.md`.
