// EVStation – hành vi dùng chung.
(function () {
    'use strict';

    // Biểu mẫu có data-loading: khóa nút gửi + hiện vòng quay để chống bấm đúp.
    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-loading')) return;
        if (window.jQuery && jQuery(form).valid && !jQuery(form).valid()) return;
        form.querySelectorAll('button[type=submit], button:not([type])').forEach(function (btn) {
            btn.disabled = true;
            if (!btn.dataset.originalHtml) btn.dataset.originalHtml = btn.innerHTML;
            btn.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>' + (form.dataset.loading || 'Đang xử lý...');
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
        bootstrap.Modal.getOrCreateInstance(document.getElementById('confirmModal')).hide();
        if (pendingForm) pendingForm.submit();
    });

    // Bộ lọc tự tải lại khi đổi lựa chọn.
    document.querySelectorAll('form[data-autosubmit] select, form[data-autosubmit] input[type=date]').forEach(function (el) {
        el.addEventListener('change', function () { el.form.submit(); });
    });
})();
