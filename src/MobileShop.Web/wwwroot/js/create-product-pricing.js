// Shared pricing behaviour for Create, Edit, and Bulk Edit product pages.
//
// In Create mode (read-only [data-finished-price], no [data-separate-pricing]),
// keeps percent <-> amount linked and previews finished price (leaving it blank
// when Paid price and Profit inputs are all blank).
//
// In Separate Pricing mode (form/container has [data-separate-pricing] or
// writable [data-finished-price]), Paid price and Finished price are edited
// independently: changing either price only refreshes the Profit helper readouts
// and NEVER overwrites the other price field. Editing Profit % or Profit amount
// computes Finished price = Paid price + profit without touching Paid price.
//
// Hooks:
//   [data-price]           paid price input
//   [data-percent]         profit % input
//   [data-amount]          profit Toman input
//   [data-finished-price]  finished price display (Create) or input (Edit / Bulk Edit)
document.addEventListener('DOMContentLoaded', function () {
    const priceEl = document.querySelector('[data-price]');
    const percentEl = document.querySelector('[data-percent]');
    const amountEl = document.querySelector('[data-amount]');
    const finishedEl = document.querySelector('[data-finished-price]');

    if (!priceEl || !percentEl || !amountEl) return;

    const formEl = priceEl.closest('form');
    const isSeparateMode = Boolean(
        (formEl && formEl.hasAttribute('data-separate-pricing')) ||
        priceEl.closest('[data-separate-pricing]') ||
        (finishedEl && 'readOnly' in finishedEl && !finishedEl.readOnly)
    );

    function parseMoney(input) {
        return window.parseMoneyInput(input.value);
    }

    function setFinishedDisplay(value, notifyChange) {
        if (!finishedEl) return;

        const text = value === '' ? '' : Math.floor(value).toString();
        if ('value' in finishedEl) {
            finishedEl.value = text;
            window.formatMoneyInput(finishedEl);
            if (notifyChange) {
                finishedEl.dispatchEvent(new Event('change', { bubbles: true }));
            }
        } else {
            finishedEl.textContent = text;
        }
    }

    function syncProfitFromPrices() {
        if (!finishedEl) return;

        const price = parseMoney(priceEl);
        const finished = parseMoney(finishedEl);
        if (isNaN(price) || isNaN(finished) || finished < price) {
            amountEl.value = '';
            percentEl.value = '';
            return;
        }

        const profit = finished - price;
        amountEl.value = Math.floor(profit).toString();
        window.formatMoneyInput(amountEl);
        percentEl.value = price > 0 ? (profit / price * 100).toFixed(2) : '';
    }

    function updateFromPercent() {
        const price = parseMoney(priceEl);
        const percent = parseFloat(percentEl.value);
        if (isNaN(price) || price === 0 || isNaN(percent)) {
            amountEl.value = '';
            if (!isSeparateMode) updateFinished();
            return;
        }

        amountEl.value = Math.floor(price * percent / 100).toString();
        window.formatMoneyInput(amountEl);
        if (isSeparateMode) {
            const finished = Math.max(0, price * (1 + percent / 100));
            setFinishedDisplay(finished, true);
        } else {
            updateFinished();
        }
    }

    function updateFromAmount() {
        const price = parseMoney(priceEl);
        const amount = parseMoney(amountEl);
        if (isSeparateMode) {
            if (isNaN(amount)) {
                percentEl.value = '';
                return;
            }
            percentEl.value = !isNaN(price) && price > 0 ? (amount / price * 100).toFixed(2) : '';
            const finished = Math.max(0, (isNaN(price) ? 0 : price) + amount);
            setFinishedDisplay(finished, true);
            return;
        }

        if (isNaN(price) || price === 0 || isNaN(amount)) {
            percentEl.value = '';
            updateFinished();
            return;
        }
        percentEl.value = (amount / price * 100).toFixed(2);
        updateFinished();
    }

    // Mirrors the server's finished-price rule in Create mode: amount wins if present, else percent, else paid.
    function updateFinished() {
        if (!finishedEl || isSeparateMode) return;

        const price = parseMoney(priceEl);
        const amount = parseMoney(amountEl);
        const percent = parseFloat(percentEl.value);

        if (isNaN(price) && isNaN(amount) && isNaN(percent)) {
            setFinishedDisplay('', false);
            return;
        }

        let finished;
        if (!isNaN(amount)) {
            finished = (isNaN(price) ? 0 : price) + amount;
        } else if (!isNaN(percent)) {
            finished = (isNaN(price) ? 0 : price) * (1 + percent / 100);
        } else {
            finished = isNaN(price) ? 0 : price;
        }

        if (finished < 0) finished = 0;
        setFinishedDisplay(finished, false);
    }

    // In Create mode, re-link percent/amount and refresh finished preview;
    // in Separate mode, only update profit readouts without modifying Finished price.
    function onPaidPriceInput() {
        if (isSeparateMode) {
            syncProfitFromPrices();
            return;
        }

        const percent = parseFloat(percentEl.value);
        const amount = parseMoney(amountEl);
        if (!isNaN(percent)) {
            updateFromPercent();
        } else if (!isNaN(amount)) {
            updateFromAmount();
        } else {
            updateFinished();
        }
    }

    percentEl.addEventListener('input', updateFromPercent);
    amountEl.addEventListener('input', updateFromAmount);
    priceEl.addEventListener('input', onPaidPriceInput);

    if (isSeparateMode && finishedEl) {
        finishedEl.addEventListener('input', syncProfitFromPrices);
    } else {
        // Populate the read-only figure for any value restored on a validation round-trip.
        updateFinished();
    }
});
