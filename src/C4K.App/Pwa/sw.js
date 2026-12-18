const VERSION = '__C4K_UI_VERSION__';
const CACHE = 'c4k-ui-' + VERSION;
const SHELL = ['/admin/', '/list', '/admin/pwa/app.js', '/admin/pwa/app.css',
  '/admin/pwa/mobile.js',
  '/admin/pwa/install.js', '/admin/pwa/manifest.webmanifest',
  '/admin/pwa/icon-192.png', '/admin/pwa/icon-512.png'];
self.addEventListener('install', event => {
  event.waitUntil((async () => {
    const cache = await caches.open(CACHE);
    try {
      for (const path of SHELL) {
        const response = await fetch(path, { cache: 'no-store' });
        if (!response.ok || response.headers.get('X-C4K-UI-Version') !== VERSION)
          throw Error('Interface changed during installation');
        await cache.put(path, response);
      }
    } catch (error) { await caches.delete(CACHE); throw error; }
  })());
});
self.addEventListener('activate', event => {
  event.waitUntil((async () => {
    for (const name of await caches.keys())
      if (name.startsWith('c4k-ui-') && name !== CACHE) await caches.delete(name);
    await self.clients.claim();
  })());
});
self.addEventListener('message', event => {
  if (event.data?.type === 'ACTIVATE_UPDATE') event.waitUntil(self.skipWaiting());
});
self.addEventListener('fetch', event => {
  const url = new URL(event.request.url);
  if (event.request.method !== 'GET' || url.origin !== self.location.origin ||
      url.search || !SHELL.includes(url.pathname)) return;
  event.respondWith((async () => {
    const cached = await (await caches.open(CACHE)).match(url.pathname);
    // Never combine assets from a different release with this cached shell.
    if (cached) return cached;
    return new Response('Interface indisponível. Reinicie o C4K e recarregue.', {
      status: 503, headers: { 'Content-Type': 'text/plain; charset=utf-8' }
    });
  })());
});
