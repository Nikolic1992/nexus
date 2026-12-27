import { fileURLToPath, URL } from 'node:url';
import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';
import { contentSecurityPolicyPlugin } from './content-security-policy.ts';

const apiUrl = process.env.NEXUS_API_URL ?? 'http://localhost:5080';

export default defineConfig({
  plugins: [react(), tailwindcss(), contentSecurityPolicyPlugin()],
  resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
  build: {
    rolldownOptions: {
      output: {
        codeSplitting: {
          // Changes only when dependencies are upgraded, so returning users keep it cached across releases.
          groups: [
            { name: 'framework', test: /node_modules[\\/](react|react-dom|react-router|scheduler)[\\/]/ },
          ],
        },
      },
    },
  },
  server: {
    port: 5174,
    strictPort: true,
    // The browser only ever talks to one origin, in development and production alike. That is what
    // lets the refresh token be a SameSite=Strict cookie and removes the need for CORS (ADR 0004).
    proxy: {
      '/api': {
        target: apiUrl,
        configure: (proxy) => {
          // Without this, a download that the API breaks off would never end in the browser.
          proxy.on('proxyRes', (answer, _request, response) => {
            answer.on('close', () => {
              if (!answer.complete) response.destroy();
            });
          });
        },
      },
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    // Longer than the wait in setup.ts, so that a failure says what was missing and not just that time ran out.
    testTimeout: 30_000,
    restoreMocks: true,
    unstubGlobals: true,
  },
});
