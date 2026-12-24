// TramHub – hành vi dùng chung.
(function () {
    'use strict';

    // Biểu mẫu có data-loading: khóa nút gửi + hiện vòng quay để chống bấm đúp.
    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-loading')) return;
        if (form.dataset.submitting === 'true') {
            e.preventDefault();
            return;
        }
        if (window.jQuery && typeof jQuery(form).valid === 'function' && !jQuery(form).valid()) return;
        if (!form.checkValidity()) {
            form.reportValidity();
            return;
        }
        form.dataset.submitting = 'true';
        form.querySelectorAll('button[type=submit], button:not([type]), input[type=submit], input[type=image]').forEach(function (btn) {
            btn.disabled = true;
            if (!btn.dataset.originalHtml) btn.dataset.originalHtml = btn.innerHTML;
            if (btn instanceof HTMLButtonElement) {
                btn.innerHTML = '<span class="spinner-border spinner-border-sm me-1" aria-hidden="true"></span>' + (form.dataset.loading || 'Đang xử lý...');
            } else {
                btn.value = form.dataset.loading || 'Đang xử lý...';
            }
        });
    });

    window.addEventListener('pageshow', function () {
        document.querySelectorAll('form[data-loading][data-submitting="true"]').forEach(function (form) {
            delete form.dataset.submitting;
            form.querySelectorAll('button[type=submit], button:not([type]), input[type=submit], input[type=image]').forEach(function (btn) {
                btn.disabled = false;
                if (btn instanceof HTMLButtonElement && btn.dataset.originalHtml) {
                    btn.innerHTML = btn.dataset.originalHtml;
                }
            });

            document.querySelectorAll('.alert.alert-dismissible').forEach(function (alert) {
                window.setTimeout(function () {
                    if (alert.isConnected) bootstrap.Alert.getOrCreateInstance(alert).close();
                }, 8000);
            });
        });
    });

    // Nút có data-confirm: hỏi lại bằng hộp thoại Bootstrap trước khi gửi biểu mẫu.
    var pendingForm = null;
    document.addEventListener('click', function (e) {
        var btn = e.target.closest('[data-confirm]');
        if (!btn) return;
        e.preventDefault();
        pendingForm = btn.closest('form');
        document.getElementById('confirmModalText').textContent = btn.dataset.confirm;
        bootstrap.Modal.getOrCreateInstance(document.getElementById('confirmModal')).show();
    });
    var ok = document.getElementById('confirmModalOk');
    if (ok) ok.addEventListener('click', function () {
        if (!pendingForm) return;
        ok.disabled = true;
        bootstrap.Modal.getOrCreateInstance(document.getElementById('confirmModal')).hide();
        pendingForm.requestSubmit();
        window.setTimeout(function () { ok.disabled = false; pendingForm = null; }, 500);
    });

    // Bộ lọc tự tải lại khi đổi lựa chọn.
    document.querySelectorAll('form[data-autosubmit] select, form[data-autosubmit] input[type=date], form[data-autosubmit] input[type=month]').forEach(function (el) {
        el.addEventListener('change', function () { el.form.submit(); });
    });

    // Biển số: nút chọn nhanh (data-plate-chip="biển số" data-plate-target="#id") + tự viết hoa, đánh dấu nút đang chọn.
    function syncPlateChips(input) {
        var key = (input.value || '').toUpperCase().replace(/[^A-Z0-9]/g, '');
        document.querySelectorAll('[data-plate-chip][data-plate-target="#' + input.id + '"]').forEach(function (chip) {
            var k = chip.getAttribute('data-plate-chip').toUpperCase().replace(/[^A-Z0-9]/g, '');
            chip.classList.toggle('active', k !== '' && k === key);
            chip.setAttribute('aria-pressed', k !== '' && k === key ? 'true' : 'false');
        });
    }
    document.addEventListener('click', function (e) {
        var chip = e.target.closest('[data-plate-chip]');
        if (!chip) return;
        var input = document.querySelector(chip.getAttribute('data-plate-target'));
        if (!input) return;
        input.value = chip.getAttribute('data-plate-chip');
        syncPlateChips(input);
    });
    document.querySelectorAll('input[data-plate]').forEach(function (input) {
        input.addEventListener('input', function () {
            var pos = input.selectionStart;
            input.value = input.value.toUpperCase();
            try { input.setSelectionRange(pos, pos); } catch (err) { /* type không hỗ trợ */ }
            syncPlateChips(input);
        });
        syncPlateChips(input);
    });
})();

// Nút chép nhanh: <button data-copy="giá trị">Chép</button> — đổi chữ thành "Đã chép" trong 2 giây.
(function () {
    document.addEventListener('click', function (e) {
        var btn = e.target.closest('[data-copy]');
        if (!btn) return;
        var value = btn.getAttribute('data-copy');
        var done = function () {
            var old = btn.innerHTML;
            btn.innerHTML = '<i class="bi bi-check2"></i> Đã chép';
            setTimeout(function () { btn.innerHTML = old; }, 2000);
        };
        if (navigator.clipboard && window.isSecureContext) {
            navigator.clipboard.writeText(value).then(done, function () { fallback(); });
        } else {
            fallback();
        }
        function fallback() {
            var ta = document.createElement('textarea');
            ta.value = value;
            ta.setAttribute('readonly', '');
            ta.style.position = 'fixed';
            ta.style.opacity = '0';
            document.body.appendChild(ta);
            ta.select();
            try { document.execCommand('copy'); done(); } catch (err) { /* trình duyệt chặn */ }
            document.body.removeChild(ta);
        }
    });
})();
