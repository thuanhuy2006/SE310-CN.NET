import { defineConfig } from 'vite';

export default defineConfig({
  base: '/shop/',
  appType: 'mpa',
  build: { outDir: '../wwwroot/shop', emptyOutDir: true },
  server: {
    host: '127.0.0.1',
    proxy: {
      '^/(api|Identity|Buyer|Seller|Admin|css|lib|js|_content|uploads|covers)(/|\\?|$)': 'http://127.0.0.1:5100',
      '^/BookHaven\\.Web(?:\\.[a-z0-9]+)?\\.styles\\.css(?:\\?|$)': 'http://127.0.0.1:5100',
    },
  },
});
