// TramHub – Tối ưu trình duyệt nhúng Zalo (Zalo In-App Browser)
// 1. Giữ SĐT khách hàng qua localStorage xuyên suốt /s/{slug}, /rewards, /carwash.
// 2. Xử lý chọn ảnh chụp màn hình ổn định trên cả iOS và Android WebView của Zalo.
(function () {
    'use strict';

    var STORAGE_KEY = 'tramhub_customer_phone';

    function readPhone() {
        try { return localStorage.getItem(STORAGE_KEY) || ''; }
        catch { return ''; }
    }

    function savePhone(raw) {
        if (!raw) return;
        var digits = String(raw).replace(/\D/g, '');
        if (digits.startsWith('84') && digits.length === 11) digits = '0' + digits.slice(2);
        if (digits.length >= 9 && digits.length <= 11) {
            try { localStorage.setItem(STORAGE_KEY, digits); } catch { /* chế độ ẩn danh */ }
        }
    }

    var saved = readPhone();

    // Tự điền SĐT vào các ô nhập có data-phone-persist và lưu lại khi khách sửa.
    document.querySelectorAll('[data-phone-persist]').forEach(function (input) {
        if (input instanceof HTMLInputElement) {
            if (!input.value && saved) input.value = saved;
            else if (input.value) savePhone(input.value);

            input.addEventListener('change', function () { savePhone(input.value); });
            input.addEventListener('blur', function () { savePhone(input.value); });
            if (input.form) {
                input.form.addEventListener('submit', function () { savePhone(input.value); });
            }
        }
    });

    // Hiển thị SĐT đã nhớ trên các trang khác (Đổi quà / Rửa xe) nếu có.
    if (saved) {
        document.querySelectorAll('[data-phone-display]').forEach(function (el) {
            el.textContent = saved;
            var wrap = el.closest('[data-phone-wrap]');
            if (wrap) wrap.classList.remove('d-none');
        });
        document.querySelectorAll('a[data-phone-otp-link]').forEach(function (a) {
            var base = a.getAttribute('href') || '';
            if (base && base.indexOf('sdt=') === -1) {
                a.setAttribute('href', base + (base.indexOf('?') >= 0 ? '&' : '?') + 'sdt=' + encodeURIComponent(saved));
            }
        });
    }

    // Xem trước ảnh chụp màn hình — tương thích Zalo In-App Browser (iOS & Android).
    document.querySelectorAll('input[type="file"][data-receipt-preview]').forEach(function (input) {
        input.addEventListener('change', function () {
            var file = input.files && input.files[0];
            if (!file) return;
            var img = document.getElementById(input.dataset.receiptPreview);
            var text = document.getElementById(input.dataset.receiptText || 'pickText');
            if (!img) return;

            var show = function (src) {
                img.src = src;
                img.classList.remove('d-none');
                if (text) text.innerHTML = '<span class="small text-secondary"><i class="bi bi-arrow-repeat"></i> Bấm để chọn ảnh khác</span>';
            };

            if (window.URL && URL.createObjectURL) {
                show(URL.createObjectURL(file));
            } else if (window.FileReader) {
                var reader = new FileReader();
                reader.onload = function (ev) { if (ev.target && ev.target.result) show(ev.target.result); };
                reader.readAsDataURL(file);
            }
        });
    });
})();
