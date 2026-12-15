import { defineConfig, devices } from '@playwright/test';
import { mkdtempSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

// End-to-end tests of the built UI against the backend in demo mode (REQ-020, ADR-0027).
// `npm run e2e` builds the UI into the backend's web root, starts the backend on its own port
// with a fresh data folder, and drives Chromium through the UI it serves at /.

const port = 5199;

// One data folder per run, so every run starts from the demo data. Set once: the workers
// load this file again and inherit the environment.
process.env.FACTORY_E2E_DATA ??= mkdtempSync(join(tmpdir(), 'factory-e2e-'));

export default defineConfig({
  testDir: 'e2e',
  // One backend with one database: the tests run one after another.
  workers: 1,
  fullyParallel: false,
  forbidOnly: !!process.env.CI,
  timeout: 90_000,
  expect: { timeout: 10_000 },
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: `http://127.0.0.1:${port}`,
    actionTimeout: 15_000,
    trace: 'off'
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: {
    command: 'dotnet run --project ../src/Factory.Web --no-launch-profile',
    url: `http://127.0.0.1:${port}/healthz`,
    timeout: 240_000,
    // Never a backend that is already running: its data is not the demo data any more.
    reuseExistingServer: false,
    stdout: 'ignore',
    stderr: 'pipe',
    env: {
      ASPNETCORE_URLS: `http://127.0.0.1:${port}`,
      Factory__Mode: 'Demo',
      // Runs end at once, as the tests expect; the live progress has its own unit tests (REQ-006 AC11).
      Factory__DemoRunStepDelay: '00:00:00',
      // No Stryker in the end-to-end tests: it would need the network and minutes per run (REQ-bgg8 AC9).
      Factory__Mutation__Tester: 'Off',
      // Hidden scenarios are off by default (ADR-xj9m); the end-to-end tests exercise them.
      Factory__Scenarios__Hidden: 'true',
      Factory__DataDirectory: process.env.FACTORY_E2E_DATA
    }
  }
});
