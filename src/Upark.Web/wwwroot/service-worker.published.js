// Service worker de uPark (PWA). Cachea el "shell" de la aplicación para que abra sin conexión;
// los datos (Supabase) NUNCA se cachean aquí: la app muestra «Sin conexión» con sus propios últimos datos.
self.importScripts('./service-worker-assets.js');
self.addEventListener('install', event => event.waitUntil(onInstall(event)));
self.addEventListener('activate', event => event.waitUntil(onActivate(event)));
self.addEventListener('fetch', event => event.respondWith(onFetch(event)));
self.addEventListener('message', event => { if (event.data === 'skipWaiting') self.skipWaiting(); });

const cacheNamePrefix = 'upark-shell-';
const cacheName = `${cacheNamePrefix}${self.assetsManifest.version}`;
const offlineAssetsInclude = [/\.dll$/, /\.pdb$/, /\.wasm/, /\.html/, /\.js$/, /\.json$/, /\.css$/, /\.woff2?$/, /\.png$/, /\.svg$/, /\.ico$/, /\.blat$/, /\.dat$/, /\.webmanifest$/];
// La configuración (URL/clave pública de Supabase) no se cachea: se pide siempre a la red si hay conexión.
const offlineAssetsExclude = [/^service-worker\.js$/, /^appsettings.*\.json$/];

const base = '/';
const baseUrl = new URL(base, self.origin);
const manifestUrlList = self.assetsManifest.assets.map(asset => new URL(asset.url, baseUrl).href);

async function onInstall() {
    const assetsRequests = self.assetsManifest.assets
        .filter(asset => offlineAssetsInclude.some(pattern => pattern.test(asset.url)))
        .filter(asset => !offlineAssetsExclude.some(pattern => pattern.test(asset.url)))
        .map(asset => new Request(asset.url, { integrity: asset.hash, cache: 'no-cache' }));
    const cache = await caches.open(cacheName);
    await cache.addAll(assetsRequests);
}

async function onActivate() {
    const cacheKeys = await caches.keys();
    await Promise.all(cacheKeys
        .filter(key => key.startsWith(cacheNamePrefix) && key !== cacheName)
        .map(key => caches.delete(key)));
}

async function onFetch(event) {
    const req = event.request;
    if (req.method !== 'GET') return fetch(req);
    const url = new URL(req.url);
    // Solo se atiende lo del mismo origen; las llamadas a Supabase van directo a la red.
    if (url.origin !== self.location.origin) return fetch(req);

    const isNavigation = req.mode === 'navigate' && !manifestUrlList.some(u => u === req.url);
    const cache = await caches.open(cacheName);
    const cached = await cache.match(isNavigation ? 'index.html' : req);
    if (cached) return cached;
    try {
        return await fetch(req);
    } catch (e) {
        if (isNavigation) return (await cache.match('offline.html')) || Response.error();
        return Response.error();
    }
}

self.addEventListener('notificationclick', event => {
    event.notification.close();
    const url = (event.notification.data && event.notification.data.url) || '/avisos';
    event.waitUntil(self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(list => {
        for (const c of list) { if ('focus' in c) { c.navigate(url); return c.focus(); } }
        return self.clients.openWindow(url);
    }));
});
