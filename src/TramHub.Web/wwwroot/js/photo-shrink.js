/* Thu nhỏ ảnh chụp (cạnh dài 1600 px) trước khi gửi: <input type="file" data-shrink>. Không làm được thì gửi tệp gốc. */
(function () {
    'use strict';
    var MAX = 1600;

    document.querySelectorAll('input[type="file"][data-shrink]').forEach(function (input) {
        input.addEventListener('change', function () {
            var file = input.files && input.files[0];
            if (!file || !window.createImageBitmap || !window.DataTransfer) return;
            var button = input.form && input.form.querySelector('[type="submit"]');
            if (button) button.disabled = true;
            createImageBitmap(file, { imageOrientation: 'from-image' }).then(function (bmp) {
                var scale = Math.min(1, MAX / Math.max(bmp.width, bmp.height));
                if (scale === 1 && file.size < 1024 * 1024) { bmp.close(); return null; }
                var c = document.createElement('canvas');
                c.width = Math.round(bmp.width * scale);
                c.height = Math.round(bmp.height * scale);
                c.getContext('2d').drawImage(bmp, 0, 0, c.width, c.height);
                bmp.close();
                return new Promise(function (resolve) { c.toBlob(resolve, 'image/jpeg', 0.85); });
            }).then(function (blob) {
                // Khách đã chọn ảnh khác trong lúc thu nhỏ → bỏ kết quả cũ.
                if (!blob || input.files[0] !== file) return;
                var dt = new DataTransfer();
                dt.items.add(new File([blob], 'tru-sac.jpg', { type: 'image/jpeg' }));
                input.files = dt.files;
            }).catch(function () { /* gửi tệp gốc */ }).then(function () {
                if (button) button.disabled = false;
            });
        });
    });
})();
