/* Ảnh giới thiệu trạm (trang Sửa trạm): thu nhỏ ảnh ngay trên điện thoại trước khi gửi (đỡ tốn 4G),
   gửi bằng fetch, kéo thả đổi thứ tự. Máy chủ vẫn xử lý lại toàn bộ (xoay, thu nhỏ, bỏ EXIF). */
(function () {
    'use strict';

    var MAX_EDGE = 2048;

    function token(form) {
        var t = form.querySelector('input[name="__RequestVerificationToken"]') ||
            document.querySelector('input[name="__RequestVerificationToken"]');
        return t ? t.value : '';
    }

    // Thu nhỏ còn cạnh dài ≤ 2048 px, JPEG 0.86. Trình duyệt không đọc được (VD HEIC trên Windows) → gửi tệp gốc.
    function shrink(file) {
        if (!/^image\//.test(file.type) || !window.createImageBitmap) return Promise.resolve(file);
        return createImageBitmap(file, { imageOrientation: 'from-image' }).then(function (bmp) {
            var scale = Math.min(1, MAX_EDGE / Math.max(bmp.width, bmp.height));
            if (scale === 1 && file.size < 1.5 * 1024 * 1024 && file.type === 'image/jpeg') { bmp.close(); return file; }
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
                    resolve(blob ? new File([blob], (file.name || 'anh').replace(/\.[^.]+$/, '') + '.jpg', { type: 'image/jpeg' }) : file);
                }, 'image/jpeg', 0.86);
            });
        }).catch(function () { return file; });
    }

    document.querySelectorAll('form.photo-upload').forEach(function (form) {
        var input = form.querySelector('input[type=file]');
        var progress = form.querySelector('.photo-progress');
        var txt = progress.querySelector('.txt');
        var max = parseInt(form.dataset.max, 10) || 8;
        var busy = false;

        function show(msg, isError) {
            progress.classList.remove('d-none');
            progress.querySelector('.spinner-border').classList.toggle('d-none', !!isError);
            txt.textContent = msg;
            txt.classList.toggle('text-danger', !!isError);
        }

        input.addEventListener('change', function () {
            if (busy || !input.files.length) return;
            var files = Array.prototype.slice.call(input.files);
            if (files.length > max) {
                show('Chỉ thêm được ' + max + ' ảnh nữa — sẽ lấy ' + max + ' ảnh đầu tiên.', false);
                files = files.slice(0, max);
            }
            busy = true;
            show('Đang chuẩn bị ' + files.length + ' ảnh…');
            Promise.all(files.map(shrink)).then(function (ready) {
                var fd = new FormData();
                ready.forEach(function (f) { fd.append('anh', f, f.name); });
                fd.append('__RequestVerificationToken', token(form));
                show('Đang tải lên ' + ready.length + ' ảnh…');
                return fetch(form.action, { method: 'POST', body: fd, headers: { 'X-Fetch': '1' } });
            }).then(function (r) {
                if (r.status === 413) throw new Error('Ảnh quá lớn. Vui lòng chọn ít ảnh hơn mỗi lần.');
                if (!r.ok) throw new Error('Chưa tải được ảnh. Vui lòng thử lại.');
                return r.json();
            }).then(function (res) {
                if (!res.ok) throw new Error(res.message);
                show(res.message);
                location.hash = 'anh';
                location.reload();
            }).catch(function (err) {
                busy = false;
                input.value = '';
                show(err.message || 'Chưa tải được ảnh. Vui lòng thử lại.', true);
            });
        });
    });

    // Kéo thả đổi thứ tự (chuột). Điện thoại dùng nút mũi tên.
    document.querySelectorAll('.photo-grid').forEach(function (grid) {
        var dragged = null;
        grid.addEventListener('dragstart', function (e) {
            dragged = e.target.closest('.photo-item');
            if (!dragged) return;
            dragged.classList.add('dragging');
            e.dataTransfer.effectAllowed = 'move';
        });
        grid.addEventListener('dragover', function (e) {
            if (!dragged) return;
            e.preventDefault();
            var over = e.target.closest('.photo-item');
            if (!over || over === dragged) return;
            var r = over.getBoundingClientRect();
            var after = (e.clientX - r.left) > r.width / 2;
            grid.insertBefore(dragged, after ? over.nextSibling : over);
        });
        grid.addEventListener('dragend', function () {
            if (!dragged) return;
            dragged.classList.remove('dragging');
            dragged = null;
            var fd = new FormData();
            grid.querySelectorAll('.photo-item').forEach(function (it) { fd.append('ids', it.dataset.id); });
            fd.append('__RequestVerificationToken', token(grid.closest('.card') || document));
            fetch(grid.dataset.sortUrl, { method: 'POST', body: fd })
                .then(function () { location.hash = 'anh'; location.reload(); });
        });
    });
})();
