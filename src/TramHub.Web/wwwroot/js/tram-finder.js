/* Bộ tìm trạm tramhub.vn: ô tìm, "Gần tôi", lọc, danh sách + bản đồ Leaflet.
   Dữ liệu từ GET /tram/tim (JSON). Thẻ trạm giữ đồng bộ với Views/Shared/Site/_StationCard.cshtml. */
(function () {
    'use strict';

    var VN_CENTER = [16.2, 106.3];

    function esc(s) {
        return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
            return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
        });
    }

    function debounce(fn, ms) {
        var t;
        return function () { clearTimeout(t); t = setTimeout(fn, ms); };
    }

    function tags(st) {
        var h = '';
        (st.dichVu || []).forEach(function (d) { h += '<span class="tag tag-service"><i class="bi ' + esc(d[1]) + '"></i> ' + esc(d[0]) + '</span>'; });
        (st.tienIch || []).forEach(function (a) { h += '<span class="tag" title="' + esc(a[0]) + '"><i class="bi ' + esc(a[1]) + '"></i> ' + esc(a[0]) + '</span>'; });
        return h;
    }

    function card(st) {
        return '<div class="station-card' + (st.anh ? ' has-photo' : '') + '" data-ma="' + esc(st.ma) + '">' +
            (st.anh ? '<img class="card-photo" src="' + esc(st.anh) + '" alt="" loading="lazy" />' : '') +
            '<div><div class="d-flex justify-content-between align-items-start gap-2">' +
            '<a class="station-name stretched-link" href="' + esc(st.url) + '">' + esc(st.ten) + '</a>' +
            (st.km != null ? '<span class="station-km">' + esc(fmtKm(st.km)) + '</span>' : '') +
            '</div>' +
            '<div class="small text-secondary">' + esc(st.diaChi || st.tinh || '') + '</div>' +
            '<div class="station-tags">' + tags(st) + '</div>' +
            '</div></div>';
    }

    function fmtKm(km) {
        return (Math.round(km * 10) / 10).toLocaleString('vi-VN') + ' km';
    }

    function popup(st) {
        return '<div class="map-popup">' + (st.anh ? '<img src="' + esc(st.anh) + '" alt="" />' : '') +
            '<div class="fw-semibold">' + esc(st.ten) + '</div>' +
            '<div class="small text-secondary mb-2">' + esc(st.diaChi || st.tinh || '') + '</div>' +
            '<a class="btn btn-sm btn-ev" href="' + esc(st.url) + '">Xem trạm</a> ' +
            (st.chiDuong ? '<a class="btn btn-sm btn-outline-ev" target="_blank" rel="noopener" href="' + esc(st.chiDuong) + '"><i class="bi bi-sign-turn-right"></i> Chỉ đường</a>' : '') +
            '</div>';
    }

    function Finder(root) {
        this.root = root;
        this.form = root.querySelector('.finder-form');
        this.list = root.querySelector('.finder-list');
        this.status = root.querySelector('.finder-status');
        this.body = root.querySelector('.finder-body');
        this.mapEl = root.querySelector('.finder-map');
        this.nearBtn = root.querySelector('[data-near]');
        this.api = root.dataset.api;
        this.sync = root.dataset.sync === '1';
        this.near = null;
        this.map = null;
        this.markers = {};
        this.reqId = 0;
        this.items = [];
        this.bind();
        this.search();
    }

    Finder.prototype.bind = function () {
        var self = this;
        var later = debounce(function () { self.search(); }, 350);
        this.form.addEventListener('submit', function (e) { e.preventDefault(); self.search(); });
        this.form.querySelector('[name=q]').addEventListener('input', later);
        this.form.addEventListener('change', function (e) {
            if (e.target.name === 'dv') {
                // Mỗi lần chỉ lọc một dịch vụ.
                self.form.querySelectorAll('[name=dv]').forEach(function (x) { if (x !== e.target) x.checked = false; });
            }
            if (e.target.name !== 'q') self.search();
        });
        this.nearBtn.addEventListener('click', function () { self.locate(); });
        var clear = this.root.querySelector('[data-clear-filters]');
        if (clear) clear.addEventListener('click', function () {
            self.form.querySelector('[name=q]').value = '';
            self.form.querySelector('[name=tinh]').value = '';
            self.form.querySelectorAll('[name=dv], [name=ti]').forEach(function (x) { x.checked = false; });
            self.near = null;
            self.nearBtn.classList.remove('active');
            if (self.me && self.map) { self.map.removeLayer(self.me); self.me = null; }
            self.search();
            self.form.querySelector('[name=q]').focus();
        });
        this.root.querySelectorAll('[data-tab]').forEach(function (b) {
            b.addEventListener('click', function () { self.showTab(b.dataset.tab); });
        });
        this.list.addEventListener('mouseover', function (e) {
            var c = e.target.closest('.station-card');
            if (c && window.matchMedia('(min-width: 768px)').matches) self.focus(c.dataset.ma, false);
        });
    };

    Finder.prototype.showTab = function (tab) {
        this.body.dataset.view = tab;
        this.root.querySelectorAll('[data-tab]').forEach(function (b) { b.classList.toggle('active', b.dataset.tab === tab); });
        if (tab === 'map') { this.ensureMap(); var m = this.map; setTimeout(function () { m.invalidateSize(); }, 50); this.fit(); }
    };

    Finder.prototype.params = function () {
        var p = new URLSearchParams();
        var q = this.form.querySelector('[name=q]').value.trim();
        if (q) p.set('q', q);
        var tinh = this.form.querySelector('[name=tinh]').value;
        if (tinh) p.set('tinh', tinh);
        var dv = this.form.querySelector('[name=dv]:checked');
        if (dv) p.set('dv', dv.value);
        var ti = 0;
        this.form.querySelectorAll('[name=ti]:checked').forEach(function (x) { ti |= parseInt(x.value, 10); });
        if (ti) p.set('ti', String(ti));
        return p;
    };

    Finder.prototype.search = function () {
        var self = this;
        var p = this.params();
        if (this.sync) {
            var qs = p.toString();
            history.replaceState(null, '', '/tram' + (qs ? '?' + qs : ''));
        }
        if (this.near) { p.set('lat', this.near[0]); p.set('lng', this.near[1]); }
        p.set('take', '200');
        var id = ++this.reqId;
        this.root.classList.add('is-loading');
        this.status.innerHTML = '<span class="is-loading-status"><span class="spinner-border spinner-border-sm" aria-hidden="true"></span> Đang tìm trạm…</span>';
        fetch(this.api + '?' + p.toString(), { headers: { 'Accept': 'application/json' } })
            .then(function (r) {
                if (r.status === 429) throw new Error('Bạn tìm hơi nhanh, vui lòng đợi giây lát.');
                if (!r.ok) throw new Error('Chưa tải được danh sách trạm. Vui lòng thử lại.');
                return r.json();
            })
            .then(function (data) { if (id === self.reqId) self.render(data); })
            .catch(function (err) { if (id === self.reqId) self.status.textContent = err.message; })
            .finally(function () { if (id === self.reqId) self.root.classList.remove('is-loading'); });
    };

    Finder.prototype.render = function (data) {
        this.items = data.items || [];
        if (data.tongSoTram === 0) {
            this.status.textContent = 'Hệ thống đang cập nhật trạm.';
        } else {
            this.status.textContent = this.items.length + ' trạm' + (this.near ? ' · gần bạn nhất trước' : '');
        }
        if (!this.items.length) {
            this.list.innerHTML = data.tongSoTram === 0
                ? '<div class="finder-empty">Các trạm đầu tiên đang được đưa lên hệ thống.</div>'
                : '<div class="finder-empty">Không có trạm phù hợp. Thử bỏ bớt bộ lọc hoặc tìm bằng tên tỉnh.</div>';
        } else {
            this.list.innerHTML = this.items.map(card).join('');
        }
        if (this.map || window.matchMedia('(min-width: 768px)').matches) { this.ensureMap(); this.drawMarkers(); }
    };

    Finder.prototype.ensureMap = function () {
        if (this.map || !window.L) return;
        this.map = L.map(this.mapEl, { scrollWheelZoom: false }).setView(VN_CENTER, 5);
        L.tileLayer(this.root.dataset.tile, { maxZoom: 19, attribution: this.root.dataset.attr }).addTo(this.map);
        var m = this.map;
        this.mapEl.addEventListener('click', function () { m.scrollWheelZoom.enable(); }, { once: true });
        this.drawMarkers();
    };

    Finder.prototype.drawMarkers = function () {
        if (!this.map) return;
        var self = this;
        Object.keys(this.markers).forEach(function (k) { self.map.removeLayer(self.markers[k]); });
        this.markers = {};
        this.items.forEach(function (st) {
            if (st.lat == null || st.lng == null) return;
            self.markers[st.ma] = L.marker([st.lat, st.lng], { title: st.ten }).bindPopup(popup(st)).addTo(self.map);
        });
        this.fit();
    };

    Finder.prototype.fit = function () {
        if (!this.map) return;
        var pts = [];
        var self = this;
        // Gần tôi: khung nhìn ôm 5 trạm gần nhất + vị trí người dùng; còn lại ôm tất cả.
        var src = this.near ? this.items.slice(0, 5) : this.items;
        src.forEach(function (st) { if (st.lat != null) pts.push([st.lat, st.lng]); });
        if (this.near) pts.push(this.near);
        if (pts.length === 1) this.map.setView(pts[0], 14);
        else if (pts.length > 1) this.map.fitBounds(pts, { padding: [30, 30], maxZoom: 15 });
        else if (!self.near) this.map.setView(VN_CENTER, 5);
    };

    Finder.prototype.focus = function (ma, open) {
        var mk = this.markers[ma];
        if (!mk || !this.map) return;
        this.map.panTo(mk.getLatLng());
        if (open) mk.openPopup();
    };

    Finder.prototype.locate = function () {
        var self = this;
        if (!navigator.geolocation) { this.status.textContent = 'Trình duyệt không hỗ trợ lấy vị trí.'; return; }
        if (this.near) {
            // Bấm lần nữa: tắt "Gần tôi".
            this.near = null;
            this.nearBtn.classList.remove('active');
            if (this.me && this.map) { this.map.removeLayer(this.me); this.me = null; }
            this.search();
            return;
        }
        this.status.textContent = 'Đang lấy vị trí của bạn…';
        navigator.geolocation.getCurrentPosition(function (pos) {
            self.near = [Math.round(pos.coords.latitude * 1e5) / 1e5, Math.round(pos.coords.longitude * 1e5) / 1e5];
            self.nearBtn.classList.add('active');
            // Tìm gần tôi thì bỏ lọc tỉnh để không sót trạm bên kia ranh giới.
            self.form.querySelector('[name=tinh]').value = '';
            self.ensureMap();
            if (self.map) {
                if (self.me) self.map.removeLayer(self.me);
                self.me = L.circleMarker(self.near, { radius: 8, color: '#fff', weight: 3, fillColor: '#1a73e8', fillOpacity: 1 })
                    .bindTooltip('Bạn đang ở đây').addTo(self.map);
            }
            self.search();
        }, function (err) {
            self.status.textContent = err.code === 1
                ? 'Bạn chưa cho phép lấy vị trí. Hãy bật quyền vị trí cho trình duyệt hoặc gõ tên tỉnh/đường để tìm.'
                : 'Chưa lấy được vị trí. Vui lòng thử lại hoặc gõ tên tỉnh/đường để tìm.';
        }, { enableHighAccuracy: true, timeout: 10000, maximumAge: 60000 });
    };

    document.querySelectorAll('.finder').forEach(function (el) { new Finder(el); });
})();
