const SHELL_CACHE = 'foliom-shell-v1';
const SHELL_URLS = ['/shop/', '/shop/manifest.webmanifest'];

self.addEventListener('install', event => {
  event.waitUntil(
    caches.open(SHELL_CACHE).then(cache => cache.addAll(SHELL_URLS)).then(() => self.skipWaiting())
  );
});

self.addEventListener('activate', event => {
  event.waitUntil(
    caches.keys()
      .then(keys => Promise.all(keys.filter(key => key !== SHELL_CACHE).map(key => caches.delete(key))))
      .then(() => self.clients.claim())
  );
});

self.addEventListener('fetch', event => {
  const { request } = event;
  if (request.method !== 'GET') return;

  const url = new URL(request.url);
  if (url.origin !== self.location.origin) return;

  // Never cache /api/shop/* in plain HTTP cache (ebooks are encrypted in IndexedDB instead)
  if (url.pathname.startsWith('/api/')) return;

  // Navigation to /shop/: network-first, fallback to cached shell when offline
  if (request.mode === 'navigate' && url.pathname.startsWith('/shop')) {
    event.respondWith(
      fetch(request)
        .then(response => {
          if (response.ok) {
            const copy = response.clone();
            caches.open(SHELL_CACHE).then(cache => cache.put('/shop/', copy));
          }
          return response;
        })
        .catch(() => caches.match('/shop/'))
    );
    return;
  }

  // Static app assets (/shop/assets/* and /covers/*): cache-first with background refresh
  if (url.pathname.startsWith('/shop/assets/') || url.pathname.startsWith('/covers/')) {
    event.respondWith(
      caches.match(request).then(cached => {
        const fetched = fetch(request)
          .then(response => {
            if (response.ok) {
              const copy = response.clone();
              caches.open(SHELL_CACHE).then(cache => cache.put(request, copy));
            }
            return response;
          })
          .catch(() => cached);
        return cached || fetched;
      })
    );
  }
});
