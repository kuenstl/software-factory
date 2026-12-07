import adapter from '@sveltejs/adapter-static';
import { sveltekit } from '@sveltejs/kit/vite';
import { defineConfig } from 'vitest/config';

// `npm run dev` serves the UI on http://localhost:5173/ui/ and passes /api to the backend
// started with `dotnet run --project src/Factory.Web` (demo mode, http://localhost:5114).
export default defineConfig({
  plugins: [
    sveltekit({
      // A single-page app (ADR-0019): no server rendering, every route falls back to index.html.
      // The build goes straight into the backend's web root, which serves it under /ui/ (REQ-020).
      adapter: adapter({
        pages: '../src/Factory.Web/wwwroot/ui',
        fallback: 'index.html',
        strict: true
      }),
      // Served under /ui/ until the Blazor pages are removed (docs/desktop-and-server.md, phase 6).
      paths: { base: '/ui', relative: false }
    })
  ],
  server: {
    // The UI shares the backend's stylesheet and fonts (src/Factory.Web/wwwroot, DESIGN.md).
    fs: { allow: ['../src/Factory.Web/wwwroot'] },
    proxy: { '/api': 'http://localhost:5114' }
  },
  test: {
    include: ['src/**/*.test.ts']
  }
});
