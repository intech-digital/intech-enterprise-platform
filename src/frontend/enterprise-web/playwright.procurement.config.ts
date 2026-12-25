import { defineConfig, devices } from '@playwright/test';

export default defineConfig({
  testDir: './tests/browser', testMatch: 'procurement.spec.ts', workers: 1, timeout: 170000,
  reporter: process.env.PLAYWRIGHT_JSON_OUTPUT_FILE ? [['list'], ['json']] : 'list',
  outputDir: process.env.INTECH_PROCUREMENT_TEST_ARTIFACTS ?? 'test-results/procurement',
  expect: { timeout: 12000 },
  use: { baseURL: 'http://127.0.0.1:5197', trace: 'off', screenshot: 'off', video: 'off', actionTimeout: 12000 },
  projects: [{ name: 'desktop', use: { ...devices['Desktop Chrome'] } }, { name: 'mobile', use: { ...devices['Pixel 7'] } }],
  webServer: { command: 'node node_modules/vite/bin/vite.js --host 127.0.0.1 --port 5197 --strictPort',
    url: 'http://127.0.0.1:5197', reuseExistingServer: false, env: { INTECH_API_PORT: '5196', INTECH_WEB_PORT: '5197' } },
});
