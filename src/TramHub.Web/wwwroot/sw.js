// Service worker tối giản cho ứng dụng quản lý trạm: KHÔNG lưu đệm trang có dữ liệu (riêng tư),
// chỉ hiện trang "mất mạng" khi không kết nối được.
const CACHE = 'offline-v1';
const OFFLINE = '/offline.html';

self.addEventListener('install', e => {
    e.waitUntil(caches.open(CACHE).then(c => c.addAll([OFFLINE, '/img/app/icon-192.png'])));
    self.skipWaiting();
});

self.addEventListener('activate', e => {
    e.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k !== CACHE).map(k => caches.delete(k)))));
    self.clients.claim();
});

self.addEventListener('fetch', e => {
    if (e.request.mode !== 'navigate') return;
    e.respondWith(fetch(e.request).catch(() => caches.match(OFFLINE)));
});
