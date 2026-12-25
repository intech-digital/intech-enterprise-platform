import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';
const apiPort = process.env.INTECH_API_PORT || '5180';
const webPort = process.env.INTECH_WEB_PORT || '5181';
if (!['5180','5182','5184','5196'].includes(apiPort) || !['5181','5183','5185','5197'].includes(webPort)) throw new Error('Unapproved Local frontend port');

export default defineConfig({
  plugins: [react()],
  server: { host: '127.0.0.1', port: Number(webPort), strictPort: true,
    proxy: { '/health': 'http://127.0.0.1:' + apiPort, '/openapi': 'http://127.0.0.1:' + apiPort, '/api': 'http://127.0.0.1:' + apiPort } },
  test: { environment: 'jsdom', setupFiles: ['./src/test-setup.ts'], include: ['src/**/*.test.{ts,tsx}'] },
  build: { rollupOptions: { output: { manualChunks(id) { if (!id.includes('node_modules')) return; if (id.includes('/@mui/') || id.includes('/@emotion/')) return 'mui'; if (id.includes('/@tanstack/')) return 'query'; if (id.includes('/react-router')) return 'router'; if (id.includes('/react/') || id.includes('/react-dom/') || id.includes('/scheduler/')) return 'react'; } } } },
});
