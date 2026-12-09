# Third-party notices

The Software Factory is licensed under the [MIT License](LICENSE). This file lists
third-party material that is **checked into this repository** and ships with the
built UI, and the licenses of the packages the build pulls in.

## Bundled in the repository

### Geist and Geist Mono fonts

- Files: `ui/src/styles/fonts/*.woff2`
- License: SIL Open Font License 1.1, full text in
  [`ui/src/styles/fonts/OFL-Geist.txt`](ui/src/styles/fonts/OFL-Geist.txt)
- Copyright 2024 The Geist Project Authors (https://github.com/vercel/geist-font)

The fonts stay under the OFL; the MIT License of this project does not apply to them.

### Lucide icons

- Files: the SVG paths in `ui/src/lib/components/Icon.svelte` (from `lucide-static` 0.554.0)
- License: ISC; some icons (`info`, `x`, `check` among them) derive from Feather (MIT).
  The license text as published by the Lucide project:

```text
ISC License

Copyright (c) 2026 Lucide Icons and Contributors

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

---

The MIT License (MIT) (for the Lucide icons derived from Feather)

Copyright (c) 2013-present Cole Bemis

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Packages restored at build time

These are not checked in; NuGet and npm download them. Versions are pinned in
[`Directory.Packages.props`](Directory.Packages.props) and
[`ui/package-lock.json`](ui/package-lock.json).

| Package | Used for | License |
| --- | --- | --- |
| Microsoft.EntityFrameworkCore.Sqlite, .Design | Persistence | MIT |
| Microsoft.AspNetCore.Mvc.Testing, Microsoft.NET.Test.Sdk | Tests | MIT |
| xunit, xunit.runner.visualstudio | Tests | Apache-2.0 |
| Reqnroll.xUnit | Acceptance tests | BSD-3-Clause |
| coverlet.collector | Coverage gate | MIT |
| YamlDotNet | Factory configuration | MIT |
| GitHub.Copilot.SDK | Copilot executor | MIT |
| Svelte, SvelteKit, Vite, Vitest, svelte-check | UI build and tests (dev only) | MIT |
| TypeScript, Playwright | UI build and tests (dev only) | Apache-2.0 |
| lightningcss (through Vite) | CSS processing at build time (dev only) | MPL-2.0 |

All npm packages are development dependencies: the built UI in
`src/Factory.Web/wwwroot/ui` contains the compiled Svelte runtime (MIT) and this
project's own code, not the build tools. lightningcss is the only package under a
copyleft license (MPL-2.0, file-level); it runs during the build and is not bundled.

The GitHub Copilot SDK drives the Copilot CLI, which is **not** part of this repository.
Using it needs a GitHub Copilot subscription and is governed by GitHub's terms.

## Names and trademarks

Jira, Bitbucket, TeamCity, GitHub and Copilot are trademarks of their owners; this
project is not affiliated with or endorsed by them. "Künstl" and the Künstl green are
the author's brand: the MIT License covers the code, not the right to present a fork as
the author's product.
