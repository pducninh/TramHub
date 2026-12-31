/* Màn hình "Đơn theo bàn" và chi tiết bàn: tự cập nhật 5 giây / lần, kêu chuông khi có đơn mới hoặc bàn gọi,
   gửi thao tác (form[data-post]) không tải lại trang. Máy chủ trả JSON { ok, error, url }. */
(function () {
    'use strict';
    var board = document.querySelector('[data-board]');
    if (!board) return;
    var token = document.querySelector('input[name=__RequestVerificationToken]').value;
    var offline = document.getElementById('board-offline');
    var soundBtn = document.getElementById('board-sound');
    var unlock = document.getElementById('board-unlock');
    var key = 'pos-board:' + (board.dataset.key || '');
    var last = board.innerHTML, busy = false, ctx = null, lastRing = 0;

    // ---------- Chuông ----------
    function store(s, k, v) { try { if (v === undefined) return s.getItem(k); s.setItem(k, v); } catch (e) { } return null; }
    var on = store(localStorage, 'pos-board-sound') !== '0';
    function showSound() {
        if (!soundBtn) return;
        soundBtn.setAttribute('aria-pressed', on ? 'true' : 'false');
        soundBtn.querySelector('span').textContent = on ? 'Chuông: bật' : 'Chuông: tắt';
        soundBtn.querySelector('.bi').className = 'bi ' + (on ? 'bi-bell' : 'bi-bell-slash');
        // Trình duyệt chặn âm thanh cho tới khi người dùng bấm vào trang.
        unlock.classList.toggle('d-none', !on || !ctx || ctx.state === 'running');
    }
    function ring() {
        if (!on || !ctx || ctx.state !== 'running') { showSound(); return; }
        lastRing = Date.now();
        [0, 0.22, 0.6, 0.82].forEach(function (t, i) {
            var o = ctx.createOscillator(), g = ctx.createGain(), at = ctx.currentTime + t;
            o.frequency.value = i % 2 ? 1175 : 880;
            g.gain.setValueAtTime(0.0001, at);
            g.gain.exponentialRampToValueAtTime(0.5, at + 0.02);
            g.gain.exponentialRampToValueAtTime(0.0001, at + 0.2);
            o.connect(g).connect(ctx.destination);
            o.start(at); o.stop(at + 0.22);
        });
    }
    if (soundBtn) {
        var AC = window.AudioContext || window.webkitAudioContext;
        if (AC) { ctx = new AC(); ctx.onstatechange = showSound; }
        document.addEventListener('click', function () { if (ctx && ctx.state !== 'running') ctx.resume(); });
        soundBtn.addEventListener('click', function () {
            on = !on; store(localStorage, 'pos-board-sound', on ? '1' : '0'); showSound();
            if (on && ctx) ctx.resume().then(ring);
        });
        showSound();
    }

    // ---------- Có gì mới? (nhớ mốc trong phiên để in phiếu bếp xong quay lại không kêu lặp) ----------
    function check() {
        var s = board.querySelector('[data-board-state]');
        if (!s) return;
        var n = +s.dataset.moi + +s.dataset.goi;
        document.title = (n ? '(' + n + ') ' : '') + board.dataset.title;
        var seen = (store(sessionStorage, key) || '0:0').split(':');
        var fresh = +s.dataset.moiId > +seen[0] || +s.dataset.goiLuc > +seen[1];
        store(sessionStorage, key, Math.max(+s.dataset.moiId, +seen[0]) + ':' + Math.max(+s.dataset.goiLuc, +seen[1]));
        // Đơn / lời gọi chưa ai nhận thì nhắc lại mỗi 30 giây.
        if (fresh || (n > 0 && Date.now() - lastRing > 30000)) ring();
        if (s.dataset.inBep) location.replace(s.dataset.inBep);
    }

    // Đang hỏi xác nhận hoặc đang chọn bàn thì không thay nội dung (kẻo mất form đang dùng).
    function using() {
        var a = document.activeElement;
        return document.body.classList.contains('modal-open') || (a && a.tagName === 'SELECT' && board.contains(a));
    }
    function refresh() {
        if (busy) return Promise.resolve();
        busy = true;
        return fetch(board.dataset.url, { headers: { 'X-Requested-With': 'fetch' } }).then(function (r) {
            // Hết phiên đăng nhập: máy chủ chuyển sang trang đăng nhập → tải lại để người dùng đăng nhập.
            if (r.redirected || r.status === 401 || r.status === 403 || r.status === 404) { location.reload(); return null; }
            if (!r.ok) throw new Error(r.status);
            return r.text();
        }).then(function (html) {
            if (html === null) return;
            if (offline) offline.classList.add('d-none');
            if (using()) return;
            if (html !== last) { board.innerHTML = html; last = html; }
            check();
        }).catch(function () { if (offline) offline.classList.remove('d-none'); })
          .then(function () { busy = false; });
    }

    function fail(text) {
        var old = document.getElementById('board-error');
        if (old) old.remove();
        var d = document.createElement('div');
        d.id = 'board-error'; d.className = 'alert alert-danger'; d.setAttribute('role', 'alert'); d.textContent = text;
        board.before(d);
        d.scrollIntoView({ block: 'nearest' });
        setTimeout(function () { d.remove(); }, 8000);
    }

    document.addEventListener('submit', function (e) {
        var f = e.target;
        if (!f.matches('form[data-post]')) return;
        e.preventDefault();
        if (f.dataset.sending) return;
        f.dataset.sending = '1';
        var btn = f.querySelector('button[type=submit]');
        if (btn) btn.disabled = true;
        var body = new FormData(f);
        body.append('__RequestVerificationToken', token);
        fetch(f.action, { method: 'POST', body: body }).then(function (r) {
            if (!(r.headers.get('content-type') || '').includes('json')) { location.reload(); return null; }
            return r.json();
        }).then(function (j) {
            if (!j) return;
            var hop = f.closest('.modal');
            if (hop) return new Promise(function (xong) {   // form trong hộp thoại: đóng hộp rồi mới vẽ lại màn hình
                hop.addEventListener('hidden.bs.modal', xong, { once: true });
                bootstrap.Modal.getOrCreateInstance(hop).hide();
            }).then(function () { return j; });
            return j;
        }).then(function (j) {
            if (!j) return;
            if (j.url) { location.href = j.url; return; }
            if (!j.ok) fail(j.error || 'Chưa làm được. Bạn thử lại nhé.');
            last = ''; // luôn vẽ lại để nút đang khóa trở về đúng trạng thái
            return refresh();
        }).catch(function () { fail('Mất kết nối. Kiểm tra mạng rồi thử lại.'); })
          .then(function () { delete f.dataset.sending; if (btn) btn.disabled = false; });
    });

    check();
    setInterval(refresh, 5000);
    document.addEventListener('visibilitychange', function () { if (!document.hidden) refresh(); });
})();
