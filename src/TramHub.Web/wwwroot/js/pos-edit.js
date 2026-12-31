/* Sửa đơn chưa thu: hộp "Bớt món" (nút [data-bot-mon] = địa chỉ gửi, data-ten, data-sl) và ô chọn số lượng [data-step]. */
(function () {
    'use strict';
    var hop = document.getElementById('bot-mon');
    if (!hop) return;
    var form = hop.querySelector('form'), o = form.elements.bot, max = 1;
    function dat(n) {
        o.value = Math.max(1, Math.min(max, n));
        hop.querySelector('[data-bot-sl]').textContent = o.value;
        hop.querySelector('[data-bot-con]').textContent = max === +o.value ? 'Bỏ hẳn món này khỏi đơn' : 'Còn lại ' + (max - o.value) + ' phần';
    }
    document.addEventListener('click', function (e) {
        var b = e.target.closest('[data-bot-mon]');
        if (b) {
            form.reset();
            form.action = b.dataset.botMon;
            max = +b.dataset.sl;
            hop.querySelector('[data-bot-ten]').textContent = b.dataset.ten;
            hop.querySelector('[data-bot-hang]').classList.toggle('d-none', max === 1);
            dat(1);
            bootstrap.Modal.getOrCreateInstance(hop).show();
            return;
        }
        var s = e.target.closest('[data-bot-buoc]');
        if (s) dat(+o.value + +s.dataset.botBuoc);
    });
})();
