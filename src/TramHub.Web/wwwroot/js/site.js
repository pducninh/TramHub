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
    document.querySelectorAll('form[data-autosubmit] select, form[data-autosubmit] input[type=date]').forEach(function (el) {
        el.addEventListener('change', function () { el.form.submit(); });
    });
})();
