// Farmsley's service worker. For now it only makes the app installable; it doesn't cache anything,
// so every page still comes fresh from the server. Offline support will build on this file.
self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', event => event.waitUntil(self.clients.claim()));
