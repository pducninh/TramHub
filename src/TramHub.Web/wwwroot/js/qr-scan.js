// Quét QR mã quà bằng camera (BarcodeDetector). Dùng chung: Xác nhận mã (trạm) và Xác nhận mã quà (quán).
// Cần các phần tử: #scanBtn, #scanBox, #scanVideo, #scanMsg, ô #ma trong form #codeForm.
(function () {
    var btn = document.getElementById('scanBtn');
    if (!btn) return;
    if (!('BarcodeDetector' in window) || !navigator.mediaDevices) {
        btn.innerHTML = '<i class="bi bi-info-circle"></i> Trình duyệt này chưa hỗ trợ quét QR – vui lòng nhập mã';
        btn.disabled = true;
        return;
    }
    var stream = null;
    btn.addEventListener('click', async function () {
        try {
            var detector = new BarcodeDetector({ formats: ['qr_code'] });
            stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' } });
            var video = document.getElementById('scanVideo');
            video.srcObject = stream;
            await video.play();
            document.getElementById('scanBox').classList.remove('d-none');
            btn.classList.add('d-none');
            var tick = async function () {
                if (!stream) return;
                try {
                    var codes = await detector.detect(video);
                    if (codes.length) {
                        stream.getTracks().forEach(function (t) { t.stop(); });
                        stream = null;
                        document.getElementById('ma').value = codes[0].rawValue;
                        document.getElementById('codeForm').submit();
                        return;
                    }
                } catch (e) { }
                requestAnimationFrame(tick);
            };
            tick();
        } catch (e) {
            document.getElementById('scanMsg').textContent = 'Không mở được camera. Vui lòng cho phép truy cập camera hoặc nhập mã.';
            document.getElementById('scanBox').classList.remove('d-none');
        }
    });
})();
