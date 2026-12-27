const VERSION = '484f65d525f2';
const CACHE_PREFIX = 'farmsley-offline-';
const CACHE = CACHE_PREFIX + VERSION;
const OFFLINE_PAGE = '/offline/index.html';
const SHELL = [
    OFFLINE_PAGE,
    '/offline/offline.css',
    '/offline/offline.js',
    '/offline/forms.js',
    '/offline/queue.js',
    '/offline/herd-copy.js',
    '/offline/database.js',
    '/favicon.png',
];
const LONGEST_PAGE_WAIT = 45000;

async function saveShell() {
    const cache = await caches.open(CACHE);
    await cache.addAll(SHELL.map(path => new Request(path, { cache: 'reload' })));
    await self.skipWaiting();
}

async function dropOldShells() {
    const names = await caches.keys();
    await Promise.all(names.filter(name => name.startsWith(CACHE_PREFIX) && name !== CACHE).map(name => caches.delete(name)));
    await self.clients.claim();
}

async function fromShell(path) {
    const cache = await caches.open(CACHE);
    return await cache.match(path) ?? fetch(path);
}

async function pageOrOffline(request) {
    let timer;
    const tooSlow = new Promise((_, reject) => timer = setTimeout(reject, LONGEST_PAGE_WAIT));
    try {
        return await Promise.race([fetch(request), tooSlow]);
    } catch {
        return fromShell(OFFLINE_PAGE);
    } finally {
        clearTimeout(timer);
    }
}

self.addEventListener('install', event => event.waitUntil(saveShell()));
self.addEventListener('activate', event => event.waitUntil(dropOldShells()));
self.addEventListener('fetch', event => {
    const { request } = event;
    const url = new URL(request.url);
    if (request.method !== 'GET' || url.origin !== self.location.origin) return;

    if (SHELL.includes(url.pathname)) event.respondWith(fromShell(url.pathname));
    else if (request.mode === 'navigate') event.respondWith(pageOrOffline(request));
});
