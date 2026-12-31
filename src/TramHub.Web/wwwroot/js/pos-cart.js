/* Giỏ hàng dùng chung cho màn hình bán hàng và trang khách gọi món: mỗi dòng = món + lựa chọn (size, topping) + ghi chú.
   Dữ liệu món và chương trình giá nằm ở <script type="application/json" id="pos-data"> (PosMenuHtml.CartData).
   Số tiền ở đây chỉ để xem trước: máy chủ luôn tính lại từ thực đơn. */
window.PosCart = function (opt) {
    'use strict';
    const data = JSON.parse(document.getElementById('pos-data').textContent);
    const mon = data.mon, TOI_DA = 99, DONG = 30;
    let lines = [];
    const fmt = n => n.toLocaleString('vi-VN') + ' đ';
    const tao = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; };
    const khoa = l => l.id + '|' + l.o.join(',') + '|' + l.note;
    const gop = s => (s || '').replace(/\s+/g, ' ').trim();

    function chon(l) { // các lựa chọn của dòng, theo thứ tự nhóm
        const xs = [];
        mon[l.id].nhom.forEach(g => g.xs.forEach(x => { if (l.o.includes(x.id)) xs.push(x); }));
        return xs;
    }
    const gia = l => mon[l.id].gia + chon(l).reduce((t, x) => t + x.gia, 0);
    const phu = l => [chon(l).map(x => x.ten).join(', '), l.note ? '“' + l.note + '”' : ''].filter(Boolean).join(' · ');
    const tongHang = () => lines.reduce((t, l) => t + l.n * gia(l), 0);

    // Xem trước giảm giá / phụ thu tự áp dụng (cùng cách tính với PosPriceRules).
    function muc(p, tien) {
        if (tien <= 0 || tien < p.min) return 0;
        let x = p.pt ? Math.floor(tien * p.pt / 100 / 500) * 500 : p.st;
        if (p.pt && p.max) x = Math.min(x, p.max);
        return p.phu ? x : Math.min(x, tien);
    }
    function tinh() {
        const hang = tongHang();
        const nhat = (la, tien) => data.km.filter(p => p.phu === la).map(p => ({ ten: p.ten, tien: muc(p, tien) })).filter(p => p.tien > 0).sort((a, b) => b.tien - a.tien)[0] || null;
        const giam = nhat(false, hang), them = nhat(true, hang - (giam ? giam.tien : 0));
        return { hang, giam, phuThu: them, tong: hang - (giam ? giam.tien : 0) + (them ? them.tien : 0) };
    }

    function them(l) {
        const cu = lines.find(x => khoa(x) === khoa(l));
        if (cu) cu.n = Math.min(TOI_DA, cu.n + l.n);
        else if (lines.length < DONG) lines.push(l);
        doi();
    }
    function doi() {
        lines = lines.filter(l => l.n > 0);
        const box = opt.inputs;
        box.replaceChildren();
        const an = (ten, v) => { const i = tao('input'); i.type = 'hidden'; i.name = ten; i.value = v; box.append(i); };
        lines.forEach((l, i) => {
            an(`items[${i}].ProductId`, l.id); an(`items[${i}].Qty`, l.n);
            l.o.forEach((o, j) => an(`items[${i}].Options[${j}]`, o));
            if (l.note) an(`items[${i}].GhiChu`, l.note);
        });
        if (opt.key) try { sessionStorage.setItem(opt.key, JSON.stringify(lines)); } catch { }
        opt.onChange(api);
    }

    // ---------- Vẽ danh sách dòng (−, +, bấm vào tên để sửa) ----------
    function ve(box) {
        box.replaceChildren(...lines.map((l, i) => {
            const d = tao('div', 'cart-line'), ten = tao('button', 'cart-name'), nut = tao('div', 'cart-step');
            ten.type = 'button';
            ten.append(tao('span', 'fw-semibold d-block', mon[l.id].ten));
            if (phu(l)) ten.append(tao('span', 'small text-secondary d-block', phu(l)));
            ten.append(tao('span', 'small d-block', fmt(l.n * gia(l)) + ' · Sửa'));
            ten.addEventListener('click', () => mo(l.id, i));
            const b = (chu, d2, nhan) => { const x = tao('button', 'btn btn-outline-secondary pos-tap', chu); x.type = 'button'; x.setAttribute('aria-label', nhan + ' ' + mon[l.id].ten); x.addEventListener('click', () => { l.n = Math.min(TOI_DA, l.n + d2); doi(); }); return x; };
            nut.append(b('−', -1, 'Bớt'), tao('strong', '', l.n), b('+', 1, 'Thêm'));
            d.append(ten, nut);
            return d;
        }));
    }
    function veTong(box) {
        const t = tinh(), dong = (a, b, cls) => { const d = tao('div', 'd-flex justify-content-between gap-3 ' + (cls || '')); d.append(tao('span', '', a), tao('span', 'text-nowrap', b)); return d; };
        box.replaceChildren();
        if (t.giam || t.phuThu) box.append(dong('Tiền hàng', fmt(t.hang)));
        if (t.giam) box.append(dong(t.giam.ten, '−' + fmt(t.giam.tien), 'text-success'));
        if (t.phuThu) box.append(dong(t.phuThu.ten, '+' + fmt(t.phuThu.tien)));
        box.append(dong('Tổng', fmt(t.tong), 'fw-bold fs-5'));
    }

    // ---------- Hộp chọn size / topping / ghi chú ----------
    const hop = document.getElementById('mon-hop'), el = n => hop.querySelector('[data-m="' + n + '"]');
    let dang = null; // { id, i: dòng đang sửa hoặc null, n }
    function mo(id, i) {
        const p = mon[id], l = i == null ? null : lines[i];
        if (!p) return;
        dang = { id: +id, i: i == null ? null : i, n: l ? l.n : 1 };
        el('ten').textContent = p.ten;
        el('gia').textContent = fmt(p.gia);
        el('note').value = l ? l.note : '';
        el('loi').textContent = '';
        el('nhom').replaceChildren(...p.nhom.map(g => {
            const f = tao('fieldset', 'mb-3'), h = tao('legend', 'form-label fs-6 fw-semibold', g.ten), hang = tao('div', 'd-flex flex-wrap gap-2');
            h.append(tao('span', 'small text-secondary fw-normal', g.nhieu ? ' (chọn nhiều)' : g.batBuoc ? ' (chọn một)' : ' (không bắt buộc)'));
            g.xs.forEach((x, k) => {
                const c = tao('input', 'btn-check'), nhan = tao('label', 'btn btn-outline-primary pos-tap', x.ten + (x.gia ? ' +' + fmt(x.gia) : ''));
                c.type = g.nhieu || !g.batBuoc ? 'checkbox' : 'radio'; c.name = 'g' + g.id; c.id = 'opt-' + x.id; c.value = x.id; nhan.htmlFor = c.id;
                c.checked = l ? l.o.includes(x.id) : g.batBuoc && !g.nhieu && k === 0;
                c.addEventListener('change', () => { // nhóm chọn một, không bắt buộc: bấm lại để bỏ
                    if (!g.nhieu && c.checked) hang.querySelectorAll('input').forEach(o => { if (o !== c) o.checked = false; });
                    veHop();
                });
                hang.append(c, nhan);
            });
            f.append(h, hang);
            return f;
        }));
        opt.onOpen?.(id, hop);
        veHop();
        bootstrap.Modal.getOrCreateInstance(hop).show();
    }
    const doc = () => ({ id: dang.id, n: dang.n, o: [...el('nhom').querySelectorAll('input:checked')].map(x => +x.value).sort((a, b) => a - b), note: gop(el('note').value) });
    function veHop() {
        el('sl').textContent = dang.n;
        el('ok').textContent = dang.n === 0 ? 'Bỏ món này' : (dang.i == null ? 'Thêm · ' : 'Cập nhật · ') + fmt(dang.n * gia(doc()));
    }
    hop.querySelectorAll('[data-buoc]').forEach(b => b.addEventListener('click', () => {
        dang.n = Math.max(dang.i == null ? 1 : 0, Math.min(TOI_DA, dang.n + +b.dataset.buoc)); veHop();
    }));
    el('ok').addEventListener('click', () => {
        const l = doc(), thieu = mon[dang.id].nhom.find(g => g.batBuoc && !g.xs.some(x => l.o.includes(x.id)));
        if (thieu && l.n > 0) { el('loi').textContent = 'Bạn chọn ' + thieu.ten + ' giúp nhé.'; return; }
        if (dang.i != null) lines.splice(dang.i, 1);
        if (l.n > 0) them(l); else doi();
        bootstrap.Modal.getInstance(hop).hide();
    });
    el('note').addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); el('ok').click(); } });

    const api = {
        fmt, tinh, ve, veTong, mo,
        lines: () => lines,
        count: () => lines.reduce((t, l) => t + l.n, 0),
        qty: id => lines.reduce((t, l) => t + (l.id === +id ? l.n : 0), 0),
        // Bấm nhanh "+": món có size / topping thì mở hộp chọn, món thường thêm luôn.
        add: id => mon[id].nhom.length ? mo(id) : them({ id: +id, n: 1, o: [], note: '' }),
        minus: id => { const l = lines.findLast ? lines.findLast(x => x.id === +id) : [...lines].reverse().find(x => x.id === +id); if (l) { l.n--; doi(); } },
        clear: () => { lines = []; doi(); },
        text: () => lines.map(l => l.n + '× ' + mon[l.id].ten + (phu(l) ? ' (' + phu(l) + ')' : '')).join(', '),
        start: () => {
            // Giữ giỏ khi tải lại trang (VD gửi lỗi quay lại); bỏ món / lựa chọn không còn bán.
            if (opt.key) try {
                const cu = JSON.parse(sessionStorage.getItem(opt.key) || '[]');
                if (Array.isArray(cu)) lines = cu.filter(l => mon[l.id] && l.n > 0).slice(0, DONG).map(l => {
                    const p = mon[l.id], co = p.nhom.flatMap(g => g.xs.map(x => x.id)), o = (l.o || []).filter(x => co.includes(x));
                    return { id: +l.id, n: Math.min(TOI_DA, l.n | 0), o, note: gop(l.note).slice(0, 100) };
                }).filter(l => mon[l.id].nhom.every(g => !g.batBuoc || g.xs.some(x => l.o.includes(x.id))));
            } catch { }
            doi();
        },
    };
    return api;
};
