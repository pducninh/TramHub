/* Thực đơn có ảnh (POS): thu nhỏ ảnh món ngay trên máy trước khi gửi (đỡ tốn 4G), xem trước ảnh,
   lọc món theo nhóm + tìm không dấu. Máy chủ vẫn xử lý lại toàn bộ ảnh (xoay, thu nhỏ, bỏ EXIF). */
(function () {
    'use strict';

    var MAX_EDGE = 1600;

    // Cạnh dài ≤ 1600 px, JPEG 0.86. Trình duyệt không đọc được (VD HEIC trên Windows) → giữ tệp gốc.
    function shrink(file) {
        if (!/^image\//.test(file.type) || !window.createImageBitmap) return Promise.resolve(file);
        return createImageBitmap(file, { imageOrientation: 'from-image' }).then(function (bmp) {
            var scale = Math.min(1, MAX_EDGE / Math.max(bmp.width, bmp.height));
            if (scale === 1 && file.size < 1024 * 1024 && file.type === 'image/jpeg') { bmp.close(); return file; }
            var c = document.createElement('canvas');
            c.width = Math.round(bmp.width * scale);
            c.height = Math.round(bmp.height * scale);
            var ctx = c.getContext('2d');
            ctx.fillStyle = '#fff';
            ctx.fillRect(0, 0, c.width, c.height);
            ctx.drawImage(bmp, 0, 0, c.width, c.height);
            bmp.close();
            return new Promise(function (resolve) {
                c.toBlob(function (blob) {
                    resolve(blob ? new File([blob], (file.name || 'mon').replace(/\.[^.]+$/, '') + '.jpg', { type: 'image/jpeg' }) : file);
                }, 'image/jpeg', 0.86);
            });
        }).catch(function () { return file; });
    }

    function replaceFile(input, file) {
        try {
            var dt = new DataTransfer();
            dt.items.add(file);
            input.files = dt.files;
        } catch (e) { /* trình duyệt cũ: gửi tệp gốc, máy chủ vẫn thu nhỏ */ }
    }

    function showPreview(box, url) {
        if (!box) return;
        box.classList.remove('is-empty');
        box.querySelectorAll('img, .bi, .ph').forEach(function (n) { n.remove(); });
        var img = document.createElement('img');
        img.src = url;
        img.alt = '';
        box.prepend(img);
    }

    // input[type=file][data-photo]: data-preview = id ô xem trước; data-autosubmit = tự gửi form (đổi ảnh nhanh trên danh sách).
    document.querySelectorAll('input[type=file][data-photo]').forEach(function (input) {
        input.addEventListener('change', function () {
            var f = input.files && input.files[0];
            if (!f) return;
            var box = input.dataset.preview ? document.getElementById(input.dataset.preview) : input.closest('.pos-thumb');
            var xoa = input.dataset.remove ? document.getElementById(input.dataset.remove) : null;
            if (xoa) xoa.value = 'false';
            if (box) box.classList.add('opacity-50');
            shrink(f).then(function (small) {
                if (small !== f) replaceFile(input, small);
                showPreview(box, URL.createObjectURL(small));
                if (box) box.classList.remove('opacity-50');
                document.querySelectorAll('[data-photo-remove="' + input.id + '"]').forEach(function (b) { b.classList.remove('d-none'); });
                if (input.hasAttribute('data-autosubmit')) {
                    var form = input.form;
                    if (form.requestSubmit) form.requestSubmit(); else form.submit();
                }
            });
        });
    });

    // Nút "Bỏ ảnh" của form món: xóa tệp đã chọn + đánh dấu bỏ ảnh hiện có.
    document.querySelectorAll('[data-photo-remove]').forEach(function (btn) {
        btn.addEventListener('click', function () {
            var input = document.getElementById(btn.dataset.photoRemove);
            var box = document.getElementById(input.dataset.preview);
            var xoa = document.getElementById(input.dataset.remove);
            input.value = '';
            if (xoa) xoa.value = 'true';
            if (box) {
                box.querySelectorAll('img').forEach(function (n) { n.remove(); });
                box.classList.add('is-empty');
                box.insertAdjacentHTML('afterbegin', '<i class="bi bi-camera"></i><span class="ph">' + (box.dataset.empty || 'Thêm ảnh') + '</span>');
            }
            btn.classList.add('d-none');
        });
    });

    // ---------- Lọc món: [data-menu-filter] chứa ô tìm, chip nhóm, món [data-menu-item] (data-key, data-nhom) ----------
    function fold(s) {
        return (s || '').toLowerCase().replace(/đ/g, 'd').normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/\s+/g, ' ').trim();
    }
    window.posFold = fold;

    document.querySelectorAll('[data-menu-filter]').forEach(function (root) {
        var search = root.querySelector('[data-menu-search]');
        var chips = root.querySelectorAll('[data-menu-chip]');
        var items = root.querySelectorAll('[data-menu-item]');
        var groups = root.querySelectorAll('[data-menu-group]');
        var empty = root.querySelector('[data-menu-empty]');
        var nhom = '';
        items.forEach(function (it) { it.dataset.fold = fold(it.dataset.key); });

        function apply() {
            var q = fold(search ? search.value : '');
            var shown = 0;
            items.forEach(function (it) {
                var ok = (!nhom || it.dataset.nhom === nhom) && (!q || it.dataset.fold.indexOf(q) >= 0);
                it.classList.toggle('d-none', !ok);
                if (ok) shown++;
            });
            groups.forEach(function (g) {
                g.classList.toggle('d-none', !g.querySelector('[data-menu-item]:not(.d-none)'));
            });
            if (empty) empty.style.display = shown === 0 ? 'block' : 'none';
            root.dispatchEvent(new CustomEvent('menu:filtered', { detail: { shown: shown } }));
        }

        chips.forEach(function (c) {
            c.addEventListener('click', function () {
                nhom = c.dataset.menuChip;
                chips.forEach(function (x) { x.classList.toggle('active', x === c); x.setAttribute('aria-pressed', x === c ? 'true' : 'false'); });
                apply();
            });
        });
        if (search) search.addEventListener('input', apply);
    });
})();
