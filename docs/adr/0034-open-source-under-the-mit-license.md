# ADR-0034: Open source under the MIT License

- **Status:** Accepted
- **Date:** 2026-12-09
- **Requirements:** QUAL-012

## Context

The repository had no license, so nobody outside could legally use, change or share
it, which defeats the point of a workshop framework that teams copy and adapt to their
own stack. All runtime dependencies are permissive (MIT, Apache-2.0, BSD-3-Clause). The
repository bundles the Geist fonts (SIL OFL 1.1) and a few Lucide icons (ISC, partly
MIT through Feather). The built UI compiles in parts of svelte, @sveltejs/kit and devalue
(MIT). lightningcss (MPL-2.0) runs inside Vite at build time only.

## Decision

- The project is licensed under the **MIT License** (`LICENSE`), copyright Michael Künstl.
- Third-party material checked into the repository keeps its license and is listed,
  with its license text, in `THIRD-PARTY-NOTICES.md`; the fonts' `OFL-Geist.txt` stays
  next to the fonts. The notices also carry the license texts of the packages compiled
  into the built UI and list the build dependencies and their licenses.
- `npm run build` copies `LICENSE` and `THIRD-PARTY-NOTICES.md` next to the built UI
  (`ui/scripts/copy-notices.mjs`), so the notices ship with every desktop or server build.
- Contributions are accepted under the same license, inbound = outbound
  (`CONTRIBUTING.md`); no CLA and no sign-off is required.
- Vulnerabilities are reported privately through GitHub's private vulnerability
  reporting, which has to be switched on in the repository settings (`SECURITY.md`).
- `Directory.Build.props` sets `Authors` and `Copyright`, which the assemblies carry, and
  `PackageLicenseExpression`, which only a NuGet package would carry (none is packed
  today). `ui/package.json` declares the license for npm.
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
- Every new bundled asset, and every new package that ends up in the built UI, must be
  added to `THIRD-PARTY-NOTICES.md` (QUAL-012); `LicenseNoticesTests` checks the known ones.
