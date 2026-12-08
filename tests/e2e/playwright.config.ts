import { defineConfig, devices } from '@playwright/test';

/**
 * E2E tests for Kraftvaerk.Umbraco.Blockfilter against a running dev site.
 *
 *   UMBRACO_URL      site to test (default: the v17 site, https://localhost:44117)
 *   UMBRACO_VERSION  label used in report names (17 | 18 | 19), informational only
 *
 * ./build.ps1 e2e starts the sites, sets these variables and runs this suite for each version.
 */
const baseURL = process.env.UMBRACO_URL ?? 'https://localhost:44117';
const version = process.env.UMBRACO_VERSION ?? 'local';

export const STORAGE_STATE = '.auth/admin.json';

export default defineConfig({
  testDir: './tests',
  fullyParallel: false,
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  timeout: 60_000,
  expect: { timeout: 15_000 },
  outputDir: `test-results/v${version}`,
  reporter: [
    ['list'],
    ['json', { outputFile: `test-results/v${version}/results.json` }],
  ],
  use: {
    baseURL,
    ignoreHTTPSErrors: true,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    { name: 'setup', testMatch: /.*\.setup\.ts/ },
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'], storageState: STORAGE_STATE },
      dependencies: ['setup'],
    },
  ],
});
