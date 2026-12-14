// Reports > Distribution: opens the saved tab, wires employee modals/actions, and keeps the "Edit shares" modal live.
(function () {
    'use strict';

    var bootstrap = window.bootstrap;

    function hideEmployeeError(modalEl) {
        if (!modalEl) {
            return;
        }
        var err = modalEl.querySelector('[data-employee-error]');
        if (err) {
            err.classList.add('d-none');
            err.textContent = '';
        }
    }

    function wireEmployeeModalFocus(modalEl) {
        if (!modalEl) {
            return;
        }
        modalEl.addEventListener('shown.bs.modal', function () {
            var firstInput = modalEl.querySelector('input[name="employeeInput.FirstName"]');
            if (firstInput) {
                firstInput.focus();
            }
        });
    }

    // A redirect after saving or an error re-render lands on #distribution; show that tab.
    var tabsEl = document.getElementById('profitLossTabs');
    if ((window.location.hash === '#distribution' || (tabsEl && tabsEl.dataset.activeTab === 'distribution')) && bootstrap) {
        var tab = document.getElementById('distribution-tab');
        if (tab) {
            bootstrap.Tab.getOrCreateInstance(tab).show();
        }
    }

    var addEmployeeModal = document.getElementById('addEmployeeModal');
    var editEmployeeModal = document.getElementById('editEmployeeModal');
    var editEmployeeForm = document.getElementById('editEmployeeForm');

    wireEmployeeModalFocus(addEmployeeModal);
    wireEmployeeModalFocus(editEmployeeModal);

    var addEmployeeTriggers = document.querySelectorAll('[data-bs-target="#addEmployeeModal"]');
    addEmployeeTriggers.forEach(function (trigger) {
        trigger.addEventListener('click', function () {
            hideEmployeeError(addEmployeeModal);
        });
    });

    if (editEmployeeModal && editEmployeeForm) {
        var editTriggers = document.querySelectorAll('[data-edit-employee]');
        editTriggers.forEach(function (button) {
            button.addEventListener('click', function () {
                var idInput = editEmployeeForm.querySelector('input[name="employeeId"]');
                var firstNameInput = editEmployeeForm.querySelector('input[name="employeeInput.FirstName"]');
                var lastNameInput = editEmployeeForm.querySelector('input[name="employeeInput.LastName"]');
                var phoneInput = editEmployeeForm.querySelector('input[name="employeeInput.PhoneNumber"]');
                var shareInput = editEmployeeForm.querySelector('input[name="employeeInput.SharePercent"]');
                var hireDateInput = editEmployeeForm.querySelector('input[name="employeeInput.HireDate"]');
                var isActiveInput = editEmployeeForm.querySelector('input[type="checkbox"][name="employeeInput.IsActive"]');
                var notesInput = editEmployeeForm.querySelector('textarea[name="employeeInput.Notes"]');

                if (idInput) idInput.value = button.dataset.employeeId || '';
                if (firstNameInput) firstNameInput.value = button.dataset.firstName || '';
                if (lastNameInput) lastNameInput.value = button.dataset.lastName || '';
                if (phoneInput) phoneInput.value = button.dataset.phoneNumber || '';
                if (shareInput) shareInput.value = button.dataset.sharePercent || '0';
                if (hireDateInput) hireDateInput.value = button.dataset.hireDate || '';
                if (isActiveInput) isActiveInput.checked = button.dataset.isActive === 'true';
                if (notesInput) notesInput.value = button.dataset.notes || '';

                hideEmployeeError(editEmployeeModal);
                if (bootstrap) {
                    bootstrap.Modal.getOrCreateInstance(editEmployeeModal).show();
                }
            });
        });
    }

    document.querySelectorAll('[data-delete-employee-form]').forEach(function (deleteForm) {
        deleteForm.addEventListener('submit', function (event) {
            var name = deleteForm.dataset.employeeName || 'this employee';
            if (!window.confirm('Remove ' + name + ' from employees?')) {
                event.preventDefault();
            }
        });
    });

    if (addEmployeeModal && addEmployeeModal.dataset.openOnLoad === 'true' && bootstrap) {
        bootstrap.Modal.getOrCreateInstance(addEmployeeModal).show();
    }
    if (editEmployeeModal && editEmployeeModal.dataset.openOnLoad === 'true' && bootstrap) {
        bootstrap.Modal.getOrCreateInstance(editEmployeeModal).show();
    }

    var modal = document.getElementById('editSharesModal');
    var form = document.getElementById('editSharesForm');
    if (!modal || !form) {
        return;
    }

    var saveButton = form.querySelector('[data-save]');
    var summary = modal.querySelector('[data-summary]');
    var totalProfit = BigInt(modal.dataset.totalProfit || '0');
    var rows = Array.prototype.slice.call(modal.querySelectorAll('[data-share-row]'));
    var shopRow = modal.querySelector('[data-shop-row]');
    var ZERO = BigInt(0);
    var HUNDRED = BigInt(100);

    // Same rounding as the server: floor(profit × percent / 100); no profit means no payout.
    function floorShare(profit, percent) {
        if (profit <= ZERO) {
            return ZERO;
        }
        return profit * BigInt(percent) / HUNDRED;
    }

    // Mirrors ToGroupedDigits: spaces between digit groups. The unit is stated once above the editor.
    function formatAmount(value) {
        var negative = value < ZERO;
        var digits = (negative ? -value : value).toString();
        return (negative ? '-' : '') + digits.replace(/\B(?=(\d{3})+(?!\d))/g, ' ');
    }

    function formatDelta(delta) {
        return (delta > ZERO ? '+' : '') + formatAmount(delta);
    }

    // Returns the whole-number percent, or null when the input is empty, not an integer or outside 0–100.
    function parsePercent(raw) {
        var text = (raw || '').trim();
        if (!/^\d+$/.test(text)) {
            return null;
        }
        var value = parseInt(text, 10);
        return value <= 100 ? value : null;
    }

    function setText(scope, selector, text) {
        var element = scope.querySelector(selector);
        if (element) {
            element.textContent = text;
        }
    }

    function renderRow(row, originalPercent, currentPercent, wasAmount, nowAmount) {
        var changed = currentPercent !== null && currentPercent !== originalPercent;
        row.classList.toggle('is-changed', changed);

        var nowText = nowAmount === null ? '—' : formatAmount(nowAmount);
        setText(row, '[data-amount]', nowText);
        setText(row, '[data-was]', formatAmount(wasAmount));
        setText(row, '[data-now]', nowText);

        var delta = changed && nowAmount !== null ? nowAmount - wasAmount : null;
        var deltaElement = row.querySelector('[data-delta]');
        if (deltaElement) {
            deltaElement.textContent = delta === null ? '' : formatDelta(delta);
            deltaElement.classList.toggle('is-up', delta !== null && delta > ZERO);
            deltaElement.classList.toggle('is-down', delta !== null && delta < ZERO);
        }

        setText(row, '[data-change]', changed ? 'was ' + originalPercent + '% → ' + currentPercent + '%' : '');
    }

    function recalc() {
        var sum = 0;
        var allValid = true;
        var wasEmployeesTotal = ZERO;
        var nowEmployeesTotal = ZERO;

        rows.forEach(function (row) {
            var input = row.querySelector('[data-share-input]');
            var original = parseInt(row.dataset.originalPercent, 10);
            var percent = parsePercent(input.value);
            var wasAmount = floorShare(totalProfit, original);
            var nowAmount = percent === null ? null : floorShare(totalProfit, percent);

            input.setAttribute('aria-invalid', percent === null ? 'true' : 'false');
            wasEmployeesTotal += wasAmount;

            if (percent === null) {
                allValid = false;
            } else {
                sum += percent;
                nowEmployeesTotal += nowAmount;
            }

            renderRow(row, original, percent, wasAmount, nowAmount);
        });

        var valid = allValid && sum <= 100;
        var shopOriginal = parseInt(shopRow.dataset.originalPercent, 10);
        var shopPercent = valid ? 100 - sum : null;
        var shopWas = totalProfit - wasEmployeesTotal;
        var shopNow = valid ? totalProfit - nowEmployeesTotal : null;

        renderRow(shopRow, shopOriginal, shopPercent, shopWas, shopNow);
        setText(shopRow, '[data-shop-share]', shopPercent === null ? '—' : shopPercent + '%');

        var text;
        if (!allValid) {
            text = 'Enter whole numbers from 0 to 100.';
        } else if (sum > 100) {
            text = 'Over by ' + (sum - 100) + '%';
        } else {
            text = 'Total ' + sum + '% · Shop gets ' + (100 - sum) + '%';
        }

        summary.textContent = text;
        summary.classList.toggle('text-danger', !valid);
        if (saveButton) {
            saveButton.disabled = !valid;
        }
    }

    // Back to the saved values, so every opening starts from the server's numbers.
    function resetValues() {
        rows.forEach(function (row) {
            row.querySelector('[data-share-input]').value = row.dataset.originalPercent;
        });
        recalc();
    }

    modal.addEventListener('input', function (event) {
        if (event.target.matches('[data-share-input]')) {
            recalc();
        }
    });

    var resetButton = modal.querySelector('[data-reset]');
    if (resetButton) {
        resetButton.addEventListener('click', resetValues);
    }

    modal.addEventListener('hidden.bs.modal', resetValues);

    form.addEventListener('submit', function (event) {
        if (saveButton && saveButton.disabled) {
            event.preventDefault();
        }
    });

    recalc();

    // After a rejected save the server re-renders the modal already open with the message.
    if (modal.dataset.openOnLoad === 'true' && bootstrap) {
        bootstrap.Modal.getOrCreateInstance(modal).show();
    }
})();
