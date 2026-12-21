import { defineConfig } from 'vite';
export default defineConfig({
  base: './',
  build: { target: 'es2020', outDir: 'dist', chunkSizeWarningLimit: 1500,
    rollupOptions: { input: { main: 'index.html' } } },
  server: { host: true },
});
