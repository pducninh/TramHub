// Điều khiển giao diện rửa xe tự động (mobile-first):
// 1. Lọc gói rửa theo trạm + tính toán phương thức thanh toán (Điểm / Tiền VietQR / Hỗn hợp Điểm + Tiền).
// 2. Theo dõi trạng thái lượt rửa trực tiếp (Chờ thanh toán VietQR → Kết nối máy → Đếm ngược → Hoàn thành).
(function () {
    function fmtMoney(v) {
        return Number(v || 0).toLocaleString('vi-VN') + ' đ';
    }

    // ---- Màn hình chọn khoang, gói & hình thức thanh toán ----
    const form = document.getElementById('cwStartForm');
    if (form) {
        const isLoggedIn = form.dataset.loggedIn === 'true';
        const balance = Number(form.dataset.balance || 0);
        const moneyWallet = form.dataset.moneyWallet === 'true';
        const moneyBalance = Number(form.dataset.moneyBalance || 0);
        const mixedEnabled = form.dataset.mixedEnabled === 'true';
        const pointVnd = Number(form.dataset.pointVnd || 1000);
        const hasVietQr = form.dataset.hasVietqr === 'true';
        const autoPay = form.dataset.autoPay === 'true';

        const bayRadios = Array.from(form.querySelectorAll('[data-bay-radio]'));
        const pkgCards = Array.from(form.querySelectorAll('[data-pkg-card]'));
        const modeInput = document.getElementById('cwPaymentModeInput');
        const payMethodHeading = document.getElementById('cwPayMethodHeading');
        const payMethodList = document.getElementById('cwPayMethodList');
        const submitBtn = document.getElementById('cwSubmitBtn');
        const loginHint = document.getElementById('cwLoginHint');
        const footerNote = document.getElementById('cwFooterNote');
        const nextPackageBtn = document.getElementById('cwNextPackage');
        const nextPaymentBtn = document.getElementById('cwNextPayment');
        const stepPanels = Array.from(form.querySelectorAll('[data-cw-step]'));
        const stepIndicators = Array.from(document.querySelectorAll('[data-cw-step-indicator]'));

        function showStep(step) {
            stepPanels.forEach(panel => panel.classList.toggle('d-none', panel.dataset.cwStep !== String(step)));
            stepIndicators.forEach(indicator => {
                const value = Number(indicator.dataset.cwStepIndicator);
                indicator.classList.toggle('active', value === step);
                indicator.classList.toggle('done', value < step);
            });
            const activePanel = stepPanels.find(panel => panel.dataset.cwStep === String(step));
            if (activePanel) activePanel.scrollIntoView({ behavior: 'smooth', block: 'start' });
        }

        if (nextPackageBtn) nextPackageBtn.addEventListener('click', () => showStep(2));
        if (nextPaymentBtn) nextPaymentBtn.addEventListener('click', () => showStep(3));
        form.querySelectorAll('[data-cw-back]').forEach(btn => {
            btn.addEventListener('click', () => showStep(Number(btn.dataset.cwBack)));
        });

        const modeWalletCard = document.getElementById('cwModeWalletCard');
        const modeWalletRadio = document.getElementById('cwModeWallet');
        const modeWalletDesc = document.getElementById('cwModeWalletDesc');

        const modePointsCard = document.getElementById('cwModePointsCard');
        const modePointsRadio = document.getElementById('cwModePoints');
        const modePointsDesc = document.getElementById('cwModePointsDesc');

        const modeMixedCard = document.getElementById('cwModeMixedCard');
        const modeMixedRadio = document.getElementById('cwModeMixed');
        const modeMixedDesc = document.getElementById('cwModeMixedDesc');

        const modeQrCard = document.getElementById('cwModeQrCard');
        const modeQrRadio = document.getElementById('cwModeQr');
        const modeQrDesc = document.getElementById('cwModeQrDesc');

        function calcMixed(money) {
            if (!mixedEnabled || money <= 0 || pointVnd <= 0 || balance <= 0) {
                return { pts: 0, discount: 0, cash: money };
            }
            const maxByPrice = Math.floor(money / pointVnd);
            const pts = Math.min(balance, maxByPrice);
            const discount = pts * pointVnd;
            return { pts, discount, cash: Math.max(0, money - discount) };
        }

        function syncSelection() {
            const bay = bayRadios.find(r => r.checked && !r.disabled);
            const stationId = bay ? bay.dataset.stationId : null;
            const machines = bay ? Number(bay.dataset.machines) : ~0;
            bayRadios.forEach(r => {
                const card = r.closest('.cw-picker-card');
                if (card) card.classList.toggle('selected', r.checked && !r.disabled);
            });
            if (nextPackageBtn) nextPackageBtn.disabled = !bay;

            let firstVisibleRadio = null;
            let checkedVisible = false;

            pkgCards.forEach(card => {
                const pkgStation = card.dataset.pkgStation;
                const radio = card.querySelector('[data-pkg-radio]');
                const visible = (!stationId || !pkgStation || pkgStation === stationId)
                    && (Number(card.dataset.pkgMachines) & ~machines) === 0;
                card.classList.toggle('d-none', !visible);
                if (!visible && radio) {
                    radio.checked = false;
                } else if (visible && radio) {
                    if (!firstVisibleRadio) firstVisibleRadio = radio;
                    if (radio.checked) checkedVisible = true;
                }
            });
            if (!checkedVisible && firstVisibleRadio) firstVisibleRadio.checked = true;

            const pkg = pkgCards
                .filter(c => !c.classList.contains('d-none'))
                .map(c => c.querySelector('[data-pkg-radio]'))
                .find(r => r && r.checked);
            pkgCards.forEach(card => {
                const radio = card.querySelector('[data-pkg-radio]');
                card.classList.toggle('selected', !!radio && radio.checked);
            });
            if (nextPaymentBtn) nextPaymentBtn.disabled = !pkg;

            if (!pkg) {
                if (submitBtn) submitBtn.disabled = true;
                return;
            }

            const pkgPoints = Number(pkg.dataset.pkgPoints || 0);
            const pkgMoney = Number(pkg.dataset.pkgMoney || 0);
            const isFreePromo = pkg.dataset.pkgFree === 'true';
            const promoName = pkg.dataset.pkgPromo || '';

            if (isFreePromo) {
                if (payMethodHeading) payMethodHeading.classList.add('d-none');
                if (payMethodList) payMethodList.classList.add('d-none');
                if (loginHint) loginHint.classList.add('d-none');
                if (modeInput) modeInput.value = 'mien-phi';
                if (submitBtn) {
                    if (!bay) {
                        submitBtn.disabled = true;
                        submitBtn.innerHTML = '<i class="bi bi-droplet"></i> Chưa có khoang sẵn sàng';
                    } else {
                        submitBtn.disabled = false;
                        submitBtn.innerHTML = '<i class="bi bi-gift-fill"></i> Bắt đầu rửa MIỄN PHÍ (0 đ)';
                        submitBtn.dataset.confirm =
                            `Dùng ưu đãi "${promoName}" để bật máy MIỄN PHÍ tại "${bay.dataset.bayName}" (${pkg.dataset.pkgName})?`;
                    }
                }
                if (footerNote) footerNote.textContent = 'Ưu đãi miễn phí 100% — không thu tiền, không trừ điểm.';
                return;
            }

            if (payMethodHeading) payMethodHeading.classList.remove('d-none');
            if (payMethodList) payMethodList.classList.remove('d-none');

            const mix = calcMixed(pkgMoney);

            // 0. Trả trọn gói bằng tiền đã nạp trước
            if (modeWalletCard && modeWalletRadio) {
                const showWallet = moneyWallet && pkgMoney > 0;
                const enough = showWallet && moneyBalance >= pkgMoney;
                modeWalletCard.classList.toggle('d-none', !showWallet);
                modeWalletCard.classList.toggle('opacity-50', !enough);
                modeWalletRadio.disabled = !enough;
                if (!enough && modeWalletRadio.checked) modeWalletRadio.checked = false;
                modeWalletDesc.textContent = enough
                    ? `Trừ ${fmtMoney(pkgMoney)}, còn ${fmtMoney(moneyBalance - pkgMoney)} · Máy tự chạy ngay`
                    : `Ví có ${fmtMoney(moneyBalance)}, chưa đủ ${fmtMoney(pkgMoney)}`;
            }

            // 1. Có thể trả 100% bằng điểm?
            const canFullPointsDirect = pkgPoints > 0 && isLoggedIn && balance >= pkgPoints;
            const canFullPointsViaMix = pkgPoints === 0 && pkgMoney > 0 && isLoggedIn && mix.pts > 0 && mix.cash === 0;
            const showPoints = pkgPoints > 0 || canFullPointsViaMix;
            const effectiveFullPoints = pkgPoints > 0 ? pkgPoints : mix.pts;

            if (modePointsCard && modePointsRadio) {
                modePointsCard.classList.toggle('d-none', !showPoints);
                const enabled = canFullPointsDirect || canFullPointsViaMix;
                modePointsRadio.disabled = !enabled;
                modePointsCard.classList.toggle('opacity-50', !enabled);
                if (!enabled && modePointsRadio.checked) modePointsRadio.checked = false;
                if (modePointsDesc) {
                    if (!isLoggedIn) modePointsDesc.textContent = `Cần ${effectiveFullPoints.toLocaleString('vi-VN')} điểm — đăng nhập để dùng`;
                    else if (!enabled) modePointsDesc.textContent = `Cần ${effectiveFullPoints.toLocaleString('vi-VN')} điểm (bạn đang có ${balance.toLocaleString('vi-VN')} điểm)`;
                    else modePointsDesc.textContent = `Trừ ${effectiveFullPoints.toLocaleString('vi-VN')} điểm · Máy tự chạy ngay`;
                }
            }

            // 2. Thanh toán hỗn hợp (Điểm + Tiền)? (khi có điểm > 0 nhưng vẫn còn phần tiền > 0)
            const showMixed = isLoggedIn && mixedEnabled && pkgMoney > 0 && mix.pts > 0 && mix.cash > 0;
            if (modeMixedCard && modeMixedRadio) {
                modeMixedCard.classList.toggle('d-none', !showMixed);
                modeMixedRadio.disabled = !showMixed;
                modeMixedRadio.value = hasVietQr ? 'hon-hop-qr' : 'hon-hop-tien-mat';
                if (!showMixed && modeMixedRadio.checked) modeMixedRadio.checked = false;
                if (modeMixedDesc && showMixed) {
                    modeMixedDesc.textContent =
                        `Dùng ${mix.pts.toLocaleString('vi-VN')} điểm (-${fmtMoney(mix.discount)}) + trả thêm ${fmtMoney(mix.cash)}`;
                }
            }

            // 3. Thanh toán 100% bằng tiền (VietQR / Tiền mặt)
            const showQr = pkgMoney > 0;
            if (modeQrCard && modeQrRadio) {
                modeQrCard.classList.toggle('d-none', !showQr);
                modeQrRadio.disabled = !showQr;
                modeQrRadio.value = hasVietQr ? 'qr' : 'tien-mat';
                if (!showQr && modeQrRadio.checked) modeQrRadio.checked = false;
                if (modeQrDesc && showQr) {
                    modeQrDesc.textContent = hasVietQr
                        ? `Quét mã VietQR ${fmtMoney(pkgMoney)} hoặc trả tiền mặt tại quầy`
                        : `Thanh toán ${fmtMoney(pkgMoney)} tại quầy để nhân viên bật máy`;
                }
            }

            // Tự chọn phương thức khả dụng đầu tiên nếu chưa có lựa chọn hợp lệ
            const uiRadios = [modeWalletRadio, modePointsRadio, modeMixedRadio, modeQrRadio].filter(Boolean);
            let selectedMode = uiRadios.find(r => r.checked && !r.disabled);
            if (!selectedMode) {
                selectedMode = uiRadios.find(r => !r.disabled);
                if (selectedMode) selectedMode.checked = true;
            }

            const onlyPointsAndGuest = !isLoggedIn && pkgMoney === 0 && pkgPoints > 0;
            if (loginHint) loginHint.classList.toggle('d-none', !onlyPointsAndGuest);

            if (modeInput) modeInput.value = selectedMode ? selectedMode.value : 'diem';

            if (!submitBtn) return;
            if (!bay || !selectedMode) {
                submitBtn.disabled = true;
                submitBtn.innerHTML = !bay
                    ? '<i class="bi bi-droplet"></i> Chưa có khoang sẵn sàng'
                    : '<i class="bi bi-wallet2"></i> Chưa đủ điểm cho gói này';
                return;
            }

            submitBtn.disabled = false;
            const modeVal = selectedMode.value;
            if (modeVal === 'diem') {
                const ptsText = effectiveFullPoints.toLocaleString('vi-VN');
                submitBtn.innerHTML = `<i class="bi bi-play-circle-fill"></i> Bắt đầu rửa (${ptsText} điểm)`;
                submitBtn.dataset.confirm =
                    `Bật máy tại "${bay.dataset.bayName}" với gói "${pkg.dataset.pkgName}" (${pkg.dataset.pkgDuration}) — trừ ${ptsText} điểm?`;
                if (footerNote) footerNote.textContent = 'Điểm chỉ bị trừ khi máy tại khoang xác nhận đã đóng điện.';
            } else if (modeVal === 'vi-tien') {
                submitBtn.innerHTML = `<i class="bi bi-play-circle-fill"></i> Bắt đầu rửa (${fmtMoney(pkgMoney)})`;
                submitBtn.dataset.confirm =
                    `Bật máy tại "${bay.dataset.bayName}" với gói "${pkg.dataset.pkgName}" (${pkg.dataset.pkgDuration}), trừ ${fmtMoney(pkgMoney)} trong ví?`;
                if (footerNote) footerNote.textContent = 'Tiền chỉ bị trừ khi máy tại khoang xác nhận đã chạy.';
            } else if (modeVal === 'hon-hop-qr' || modeVal === 'hon-hop-tien-mat') {
                submitBtn.innerHTML = hasVietQr
                    ? `<i class="bi bi-qr-code"></i> Lấy mã VietQR (${fmtMoney(mix.cash)} + ${mix.pts} điểm)`
                    : `<i class="bi bi-cash"></i> Tạo yêu cầu (${fmtMoney(mix.cash)} + ${mix.pts} điểm)`;
                submitBtn.dataset.confirm =
                    `Tạo yêu cầu rửa tại "${bay.dataset.bayName}": dùng ${mix.pts.toLocaleString('vi-VN')} điểm + trả thêm ${fmtMoney(mix.cash)}?`;
                if (footerNote) footerNote.textContent = autoPay
                    ? 'Chuyển khoản phần tiền còn thiếu xong, máy tự chạy.'
                    : 'Sau khi thanh toán phần tiền còn thiếu, nhân viên duyệt và máy tự động chạy.';
            } else {
                submitBtn.innerHTML = hasVietQr
                    ? `<i class="bi bi-qr-code"></i> Lấy mã VietQR (${fmtMoney(pkgMoney)})`
                    : `<i class="bi bi-cash"></i> Tạo yêu cầu rửa (${fmtMoney(pkgMoney)})`;
                submitBtn.dataset.confirm =
                    `Tạo yêu cầu rửa tại "${bay.dataset.bayName}" gói "${pkg.dataset.pkgName}" với số tiền ${fmtMoney(pkgMoney)}?`;
                if (footerNote) footerNote.textContent = autoPay
                    ? 'Chuyển khoản xong, máy tại khoang tự chạy. Trả tiền mặt thì nhân viên bật máy.'
                    : 'Sau khi thanh toán, nhân viên bấm duyệt và máy tại khoang sẽ tự chạy ngay.';
            }
        }

        bayRadios.forEach(r => r.addEventListener('change', syncSelection));
        pkgCards.forEach(c => {
            const r = c.querySelector('[data-pkg-radio]');
            if (r) r.addEventListener('change', syncSelection);
        });
        [modeWalletRadio, modePointsRadio, modeMixedRadio, modeQrRadio].forEach(r => {
            if (r) r.addEventListener('change', syncSelection);
        });
        syncSelection();
    }

    document.querySelectorAll('[data-copy-value]').forEach(button => {
        button.addEventListener('click', async () => {
            const value = button.dataset.copyValue || '';
            try {
                await navigator.clipboard.writeText(value);
                button.textContent = 'Đã chép';
            } catch {
                button.textContent = 'Không thể chép';
            }
        });
    });

    // ---- Màn hình theo dõi lượt rửa trực tiếp (Chờ thanh toán → Kết nối máy → Đang rửa) ----
    const liveCard = document.getElementById('cwLiveCard');
    if (liveCard) {
        const url = liveCard.dataset.statusUrl;
        const iconEl = document.getElementById('cwIcon');
        const titleEl = document.getElementById('cwTitle');
        const timerEl = document.getElementById('cwTimer');
        const barEl = document.getElementById('cwBar');
        const payWrap = document.getElementById('cwPayWrap');
        const payNote = document.getElementById('cwPayNote');
        const paidWrap = document.getElementById('cwPaidWrap');
        const paidReason = document.getElementById('cwPaidReason');
        const countdownWrap = document.getElementById('cwCountdownWrap');
        const waitNote = document.getElementById('cwWaitNote');
        const failNote = document.getElementById('cwFailNote');
        const failReason = document.getElementById('cwFailReason');
        const noChargeNote = document.getElementById('cwNoChargeNote');
        const balanceEl = document.getElementById('cwWalletBalance');
        const backBtn = document.getElementById('cwBackBtn');

        let state = liveCard.dataset.initialState;
        let totalSec = Number(liveCard.dataset.totalSec || 0);
        let remainSec = Number(liveCard.dataset.remainingSec || 0);
        let done = paidWrap && !paidWrap.classList.contains('d-none') ? false
            : state !== 'ChoThanhToan' && state !== 'ChoThietBi' && state !== 'DangRua';

        // Chọn máy trên điện thoại: nút sáng theo máy ESP32 báo ĐANG CHẠY THẬT, không sáng theo cú bấm.
        const machineBox = document.getElementById('cwMachines');
        const machineNote = document.getElementById('cwMachineNote');
        const machineBtns = machineBox ? Array.from(machineBox.querySelectorAll('[data-machine]')) : [];
        let wanted = null;
        let wantedAt = 0;
        let sending = false;

        function renderMachines(running) {
            if (!machineBox) return;
            if (wanted !== null && !sending) {
                if (running === wanted) {
                    wanted = null;
                    machineNote.textContent = '';
                } else if (Date.now() - wantedAt > 10000) {
                    wanted = null;
                    machineNote.textContent = 'Máy chưa nhận lệnh. Hãy bấm lại hoặc dùng nút tại khoang.';
                }
            }
            machineBtns.forEach(b => {
                const id = Number(b.dataset.machine);
                if (id === 0) return;
                const on = id === running;
                b.classList.toggle('btn-success', on);
                b.classList.toggle('btn-outline-success', !on);
                b.setAttribute('aria-pressed', on ? 'true' : 'false');
            });
        }

        machineBtns.forEach(b => b.addEventListener('click', async () => {
            if (sending) return;
            sending = true;
            wanted = Number(b.dataset.machine);
            machineBtns.forEach(x => { x.disabled = true; });
            machineNote.textContent = 'Đang gửi lệnh...';
            try {
                const res = await fetch(machineBox.dataset.url, {
                    method: 'POST',
                    body: new URLSearchParams({
                        may: String(wanted),
                        __RequestVerificationToken: machineBox.querySelector('[name="__RequestVerificationToken"]').value,
                    }),
                });
                const data = res.ok ? await res.json() : { ok: false };
                if (!data.ok) {
                    wanted = null;
                    machineNote.textContent = data.error || 'Chưa gửi được lệnh. Hãy bấm lại hoặc dùng nút tại khoang.';
                }
            } catch {
                wanted = null;
                machineNote.textContent = 'Điện thoại đang mất mạng. Hãy dùng nút tại khoang.';
            }
            wantedAt = Date.now();
            sending = false;
            machineBtns.forEach(x => { x.disabled = false; });
        }));
        if (machineBox) renderMachines(Number(machineBox.dataset.running || 0));

        function fmt(sec) {
            const s = Math.max(0, Math.floor(sec));
            const m = Math.floor(s / 60);
            const r = s % 60;
            return String(m).padStart(2, '0') + ':' + String(r).padStart(2, '0');
        }


        // Thời gian còn lại từng máy (gói chia giờ từng máy): số từ máy chủ, giữa hai lần hỏi tự trừ máy đang chạy
        const mtRows = Array.from(document.querySelectorAll('[data-mt]'));
        let mtRunning = machineBox ? Number(machineBox.dataset.running || 0) : 0;
        function renderMachineTimes() {
            mtRows.forEach(r => {
                const remain = Math.max(0, Number(r.dataset.remain || 0));
                const limit = Number(r.dataset.limit || 0);
                const on = Number(r.dataset.mt) === mtRunning && remain > 0;
                r.querySelector('[data-mt-text]').textContent = remain > 0 ? fmt(remain) : 'Hết giờ';
                r.querySelector('[data-mt-on]').classList.toggle('d-none', !on);
                const bar = r.querySelector('[data-mt-bar]');
                bar.style.width = (limit > 0 ? Math.round((100 * remain) / limit) : 0) + '%';
                bar.classList.toggle('bg-secondary', remain <= 0);
                r.classList.toggle('text-secondary', remain <= 0);
                // Máy hết giờ thì khóa nút chọn trên điện thoại
                const btn = machineBox && machineBox.querySelector(`[data-machine="${r.dataset.mt}"]`);
                if (btn && remain <= 0) btn.disabled = true;
            });
        }
        function applyMachineTimes(d) {
            mtRunning = d.mayDangChay || 0;
            (d.gioTungMay || []).forEach(g => {
                const r = mtRows.find(x => Number(x.dataset.mt) === g.may);
                if (r) r.dataset.remain = String(g.conLai);
            });
            renderMachineTimes();
        }
        function tickMachineTimes() {
            const r = mtRows.find(x => Number(x.dataset.mt) === mtRunning);
            if (r) r.dataset.remain = String(Math.max(0, Number(r.dataset.remain || 0) - 1));
            renderMachineTimes();
        }
        renderMachineTimes();
        function renderCountdown() {
            if (!timerEl) return;
            timerEl.textContent = fmt(remainSec);
            if (barEl && totalSec > 0) {
                const pct = Math.max(0, Math.min(100, Math.round((100 * remainSec) / totalSec)));
                barEl.style.width = pct + '%';
            }
        }

        function applyStatus(d) {
            state = d.trangThai;
            totalSec = d.thoiLuongGiay || totalSec;
            remainSec = d.conLaiGiay || 0;
            done = !!d.daKetThuc;
            renderMachines(d.mayDangChay || 0);
            applyMachineTimes(d);

            if (balanceEl && typeof d.soDu === 'number') {
                balanceEl.textContent = d.soDu.toLocaleString('vi-VN');
            }

            if (payWrap) payWrap.classList.toggle('d-none', state !== 'ChoThanhToan' || !!d.daNhanTien);
            if (payNote) {
                payNote.textContent = d.lyDoLoi || '';
                payNote.classList.toggle('d-none', !d.lyDoLoi);
            }
            if (paidWrap) paidWrap.classList.toggle('d-none', !d.coTheBatMay);

            if (d.coTheBatMay) {
                iconEl.innerHTML = '<span class="cw-status-icon"><i class="bi bi-check-circle-fill text-success"></i></span>';
                titleEl.textContent = 'Đã nhận tiền';
                if (paidReason && d.lyDoLoi) paidReason.textContent = d.lyDoLoi;
                countdownWrap.classList.add('d-none');
                waitNote.classList.add('d-none');
                failNote.classList.add('d-none');
            } else if (state === 'ChoThanhToan') {
                iconEl.innerHTML = '<span class="cw-status-icon"><i class="bi bi-qr-code-scan text-ev"></i></span>';
                titleEl.textContent = 'Thanh toán để bật máy';
                countdownWrap.classList.add('d-none');
                waitNote.classList.add('d-none');
                failNote.classList.add('d-none');
            } else if (state === 'ChoThietBi') {
                iconEl.innerHTML = '<div class="spinner-border text-ev cw-status-icon spinner-icon" role="status"></div>';
                titleEl.textContent = 'Đang kết nối máy rửa xe...';
                countdownWrap.classList.add('d-none');
                waitNote.classList.remove('d-none');
                failNote.classList.add('d-none');
            } else if (state === 'DangRua') {
                iconEl.innerHTML = '<span class="cw-status-icon"><i class="bi bi-droplet-fill text-ev"></i></span>';
                titleEl.textContent = 'Đang trong lượt rửa';
                countdownWrap.classList.remove('d-none');
                waitNote.classList.add('d-none');
                failNote.classList.add('d-none');
                renderCountdown();
            } else if (state === 'HoanThanh') {
                iconEl.innerHTML = '<span class="cw-status-icon"><i class="bi bi-check-circle-fill text-success"></i></span>';
                titleEl.textContent = 'Đã rửa xe xong!';
                countdownWrap.classList.add('d-none');
                waitNote.classList.add('d-none');
                failNote.classList.add('d-none');
            } else {
                iconEl.innerHTML = '<span class="cw-status-icon"><i class="bi bi-exclamation-triangle-fill text-danger"></i></span>';
                titleEl.textContent = state === 'QuaHan' ? 'Máy không phản hồi' : (state === 'ThatBai' ? 'Không bật được máy' : 'Lượt rửa đã dừng');
                countdownWrap.classList.add('d-none');
                waitNote.classList.add('d-none');
                failNote.classList.remove('d-none');
                if (failReason) failReason.textContent = d.lyDoLoi || 'Thiết bị chưa phản hồi.';
                if (noChargeNote) noChargeNote.classList.toggle('d-none', !(state === 'QuaHan' || state === 'ThatBai' || noChargeNote.dataset.wallet === 'true'));
            }

            if (done && backBtn) {
                backBtn.classList.remove('btn-outline-secondary');
                backBtn.classList.add('btn-ev');
                backBtn.textContent = 'Rửa lượt mới / Chọn khoang khác';
            }
        }

        if (!done && url) {
            const tick = setInterval(async () => {
                if (state === 'DangRua' && remainSec > 0) {
                    remainSec -= 1;
                    tickMachineTimes();
                    renderCountdown();
                }
                try {
                    const res = await fetch(url, { headers: { 'Accept': 'application/json' }, cache: 'no-store' });
                    if (res.ok) {
                        const data = await res.json();
                        applyStatus(data);
                        if (data.daKetThuc) clearInterval(tick);
                    }
                } catch {
                    // Mạng tạm gián đoạn — thử lại ở nhịp kế tiếp.
                }
            }, 1500);
        }
    }
})();
