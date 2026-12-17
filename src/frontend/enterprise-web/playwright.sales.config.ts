import { defineConfig, devices } from '@playwright/test';
export default defineConfig({ testDir: './tests/sales', workers: 1, fullyParallel: false, timeout: 90000, expect: { timeout: 15000 }, use: { baseURL: 'http://127.0.0.1:5185', trace: 'off', screenshot: 'off', video: 'off', actionTimeout: 15000, navigationTimeout: 20000 },
  projects: [{ name: 'desktop', testMatch: ['sales-workflows.spec.ts','z-automation.spec.ts','zz-notifications.spec.ts','quality.spec.ts','quality-native.spec.ts'], use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 1000 } } }, { name: 'mobile', testMatch: ['sales-mobile.spec.ts','z-automation-mobile.spec.ts','zz-notifications-mobile.spec.ts','quality.spec.ts'], use: { ...devices['Pixel 7'] } }],
  webServer: { command: 'node ../../../tools/sales-browser-host.cjs', url: 'http://127.0.0.1:5185/health/ready', reuseExistingServer: false, timeout: 120000 },
});
