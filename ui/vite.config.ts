import adapter from '@sveltejs/adapter-static';
import { sveltekit } from '@sveltejs/kit/vite';
import { defineConfig } from 'vitest/config';

// `npm run dev` serves the UI on http://localhost:5173/ and passes /api to the backend
// started with `dotnet run --project src/Factory.Web` (demo mode, http://localhost:5114).
export default defineConfig({
  plugins: [
    sveltekit({
      // A single-page app (ADR-0019): no server rendering, every route falls back to index.html.
      // The build goes straight into the backend's web root, which serves it at / (REQ-020, ADR-0028).
      adapter: adapter({
        pages: '../src/Factory.Web/wwwroot/ui',
        fallback: 'index.html',
        strict: true
      }),
      // Absolute asset paths, so a deep link such as /refinement/ACME-101 finds them.
      paths: { relative: false }
    })
  ],
  server: {
    proxy: { '/api': 'http://localhost:5114' }
  },
  test: {
    include: ['src/**/*.test.ts']
  }
});
