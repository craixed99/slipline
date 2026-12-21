import { defineConfig } from 'vite';
import { execSync } from 'node:child_process';

function sha(): string {
  if (process.env.GITHUB_SHA) return process.env.GITHUB_SHA.slice(0, 7);
  try { return execSync('git rev-parse --short HEAD', { stdio: ['ignore', 'pipe', 'ignore'] }).toString().trim(); }
  catch { return 'dev'; }
}

export default defineConfig({
  base: './',
  define: {
    __BUILD_SHA__: JSON.stringify(sha()),
    __BUILD_TIME__: JSON.stringify(new Date().toISOString().slice(0, 16).replace('T', ' ') + ' UTC'),
  },
  build: { target: 'es2020', outDir: 'dist', chunkSizeWarningLimit: 1500,
    rollupOptions: { input: { main: 'index.html' } } },
  server: { host: true },
});
