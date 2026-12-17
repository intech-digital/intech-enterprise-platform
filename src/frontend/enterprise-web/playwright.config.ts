import { defineConfig, devices } from '@playwright/test';
export default defineConfig({ testDir: './tests/browser', testMatch: 'smoke.spec.ts', use: { baseURL: 'http://127.0.0.1:5181', trace: 'retain-on-failure' },
  projects: [{ name: 'desktop', use: { ...devices['Desktop Chrome'] } }, { name: 'mobile', use: { ...devices['Pixel 7'] } }],
  webServer: [
    { command: 'dotnet run --no-build --no-launch-profile --project ../../backend/Intech.Api', url: 'http://127.0.0.1:5180/health/live', reuseExistingServer: false, env: { DOTNET_ENVIRONMENT: 'Test', ASPNETCORE_ENVIRONMENT: 'Test', ASPNETCORE_URLS: 'http://127.0.0.1:5180' } },
    { command: 'npm run dev', url: 'http://127.0.0.1:5181', reuseExistingServer: false },
  ],
});
