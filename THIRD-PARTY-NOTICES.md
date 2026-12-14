# Third-party notices

The Software Factory is licensed under the [MIT License](LICENSE). This file lists
third-party material that is **checked into this repository** and ships with the
built UI, the packages compiled into the built UI, and the licenses of the packages the build pulls in.

## Bundled in the repository

### Geist and Geist Mono fonts

- Files: `ui/src/styles/fonts/*.woff2`; drawn into the Windows installer's sidebar
  (`desktop/src-tauri/nsis/sidebar.bmp`)
- License: SIL Open Font License 1.1, full text in
  [`ui/src/styles/fonts/OFL-Geist.txt`](ui/src/styles/fonts/OFL-Geist.txt)
- Copyright 2024 The Geist Project Authors (https://github.com/vercel/geist-font)

The fonts stay under the OFL; the MIT License of this project does not apply to them.

### Lucide icons

- Files: the SVG paths in `ui/src/lib/components/Icon.svelte` and the title bar of
  `desktop/dist/index.html` (from `lucide-static` 0.554.0)
- License: ISC; some icons (`info`, `x`, `check` among them) derive from Feather (MIT).
  The `LICENSE` of Lucide at tag 0.554.0, verbatim:

```text
ISC License

Copyright (c) for portions of Lucide are held by Cole Bemis 2013-2023 as part of Feather (MIT). All other copyright (c) for Lucide are held by Lucide Contributors 2025.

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

The MIT License (MIT) (for portions derived from Feather)

Copyright (c) 2013-2023 Cole Bemis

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

### Tauri's NSIS installer template

- File: `desktop/src-tauri/nsis/installer.nsi`, a modified copy of `installer.nsi` from
  tauri-bundler 2.11.0 (https://github.com/tauri-apps/tauri), compiled into the Windows
  installer (ADR-4dkg); the changes are marked `SOFTWARE FACTORY`
- License: Apache-2.0 OR MIT; under MIT:

```text
MIT License

Copyright (c) 2017 - Present Tauri Apps Contributors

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

## Bundled into the built UI

`npm run build` compiles the UI into `src/Factory.Web/wwwroot/ui`. Besides this
project's own code, that bundle contains parts of three npm packages (found from the
build's source maps). The build copies `LICENSE` and this file next to the bundle
(`ui/scripts/copy-notices.mjs`), so their notices ship with it.

### svelte 5.60.2

License: MIT. Its `LICENSE`, verbatim:

```text
Copyright (c) 2016-2026 [Svelte Contributors](https://github.com/sveltejs/svelte/graphs/contributors)

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### @sveltejs/kit 3.5.0

License: MIT. Its `LICENSE`, verbatim:

```text
Copyright (c) 2020 [these people](https://github.com/sveltejs/kit/graphs/contributors)

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### devalue 6.0.4

License: MIT. Its `LICENSE`, verbatim:

```text
Copyright (c) 2018-19 [these people](https://github.com/rich-harris/devalue/graphs/contributors)

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

## Packages restored at build time

These are not checked in; NuGet and npm download them. Versions are pinned in
[`Directory.Packages.props`](Directory.Packages.props) and
[`ui/package-lock.json`](ui/package-lock.json), [`desktop/package-lock.json`](desktop/package-lock.json) and
[`desktop/src-tauri/Cargo.lock`](desktop/src-tauri/Cargo.lock).

| Package | Used for | License |
| --- | --- | --- |
| Microsoft.EntityFrameworkCore.Sqlite, .Design | Persistence | MIT |
| Microsoft.AspNetCore.Mvc.Testing, Microsoft.NET.Test.Sdk | Tests | MIT |
| xunit, xunit.runner.visualstudio | Tests | Apache-2.0 |
| PdfPig | Text of PDF context files (REQ-037, ADR-0046) | Apache-2.0 |
| DocumentFormat.OpenXml, DocumentFormat.OpenXml.Framework | Text of Word context files (REQ-037, ADR-0046) | MIT |
| Reqnroll.xUnit | Acceptance tests; the demo repository's steps for hidden scenarios (ADR-0085) | BSD-3-Clause |
| coverlet.collector | Coverage gate | MIT |
| FsCheck.Xunit, FsCheck, FSharp.Core | Property tests; the demo repository's property tests (REQ-bgg8) | BSD-3-Clause; FSharp.Core MIT |
| dotnet-stryker (.NET tool, `dotnet-tools.json`) | Mutation testing of the factory's checks and of the demo repository's runs (dev only, REQ-bgg8) | Apache-2.0 |
| YamlDotNet | Factory configuration | MIT |
| Microsoft.Copilot.SDK | Copilot executor | MIT |
| Microsoft.AspNetCore.Authentication.Negotiate, Microsoft.Extensions.Hosting.WindowsServices | Server hosting (REQ-018) | MIT |
| Anthropic | Claude executor (ADR-0039) | Apache-2.0 |
| Svelte, SvelteKit, Vite, Vitest, svelte-check | UI build and tests (dev only) | MIT |
| TypeScript, Playwright | UI build and tests (dev only) | Apache-2.0 |
| lightningcss (through Vite) | CSS processing at build time (dev only) | MPL-2.0 |
| @tauri-apps/cli | Desktop app build (dev only) | Apache-2.0 OR MIT |

All npm packages are development dependencies; only the three listed under
"Bundled into the built UI" end up in the bundle, the build tools do not. lightningcss is the only package under a
copyleft license (MPL-2.0, file-level); it runs during the build and is not bundled.

## Compiled into the desktop app

The desktop app (`desktop/src-tauri`, ADR-0038) is a Rust program built from Tauri 2 and
the crates in `Cargo.lock`: 327 crates on Linux, the updater (ADR-42kt) included. Almost all are under MIT, Apache-2.0 or both;
a few under BSD-3-Clause, ISC, Zlib, Unicode-3.0, Unlicense, 0BSD or CC0-1.0, each as an option
or together with MIT or Apache-2.0. The license of each crate is in its `Cargo.toml`
(`cargo metadata` lists them).

One crate compiled into the app is under a copyleft license: **option-ext** 0.2.0 (MPL-2.0,
file-level), used unmodified through `dirs`; its source is at
https://crates.io/crates/option-ext. cssparser, cssparser-macros, selectors and dtoa-short
(MPL-2.0) run only in Tauri's build-time macros and are not in the app.

The GitHub Copilot SDK drives the Copilot CLI, which is **not** part of this repository.
Using it needs a GitHub Copilot subscription and is governed by GitHub's terms.
The Anthropic SDK (Apache-2.0, its `LICENSE` ships in the package) calls the Claude API;
using it needs an Anthropic account and is governed by Anthropic's terms.

## Names and trademarks

Jira, Bitbucket, TeamCity, GitHub and Copilot are trademarks of their owners; this
project is not affiliated with or endorsed by them. "Künstl" and the Künstl green are
the author's brand: the MIT License covers the code, not the right to present a fork as
the author's product.
