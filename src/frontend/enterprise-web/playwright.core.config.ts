import { defineConfig, devices } from '@playwright/test';
export default defineConfig({ testDir: './tests/browser', testMatch: 'core.spec.ts', workers: 1, use: { baseURL: 'http://127.0.0.1:5181', trace: 'off' },
  projects: [{ name: 'desktop', use: { ...devices['Desktop Chrome'] } }, { name: 'mobile', use: { ...devices['Pixel 7'] } }],
  webServer: [
    { command: 'node ../../../tools/core-browser-host.cjs', url: 'http://127.0.0.1:5180/health/ready', reuseExistingServer: false, timeout: 120000 },
    { command: 'npm run dev', url: 'http://127.0.0.1:5181', reuseExistingServer: false },
  ],
});
