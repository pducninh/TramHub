/* Khối "Lúc này" ở Trang quán: tự cập nhật 15 giây / lần khi trang đang mở. */
(function () {
    'use strict';
    var box = document.querySelector('[data-live]');
    if (!box) return;
    var offline = document.getElementById('live-offline'), busy = false;
    function refresh() {
        if (busy || document.hidden) return;
        busy = true;
        fetch(box.dataset.url, { headers: { 'X-Requested-With': 'fetch' } }).then(function (r) {
            // Hết phiên đăng nhập hoặc mất quyền: tải lại để đăng nhập.
            if (r.redirected || r.status === 401 || r.status === 403) { location.reload(); return null; }
            if (!r.ok) throw new Error(r.status);
            return r.text();
        }).then(function (html) {
            if (html === null) return;
            offline.classList.add('d-none');
            if (!box.contains(document.activeElement)) box.innerHTML = html;
        }).catch(function () { offline.classList.remove('d-none'); })
          .then(function () { busy = false; });
    }
    setInterval(refresh, 15000);
    document.addEventListener('visibilitychange', refresh);
})();
