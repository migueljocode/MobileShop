(function () {
    'use strict';

    document.addEventListener('DOMContentLoaded', function () {
        var form = document.getElementById('bulkDeleteProductsForm');
        if (!form) return;

        var selectAll = document.getElementById('selectAllProducts');
        var countLabel = document.getElementById('selectedProductsCount');
        var editButton = document.getElementById('bulkEditProductsBtn');
        var deleteButton = document.getElementById('bulkDeleteProductsBtn');
        var soldHint = document.getElementById('soldProductsHint');
        var soldHeadline = document.getElementById('soldProductsHeadline');
        var mixedHint = document.getElementById('mixedTypesHint');
        var checkboxes = Array.from(form.querySelectorAll('.js-product-select'));

        function getCheckedBoxes() {
            return checkboxes.filter(function (checkbox) {
                return checkbox.checked;
            });
        }

        function updateSelectionState() {
            var checked = getCheckedBoxes();
            var count = checked.length;
            var soldCount = checked.filter(function (checkbox) {
                return checkbox.dataset.sold === 'true';
            }).length;

            var distinctTypes = new Set(
                checked
                    .map(function (checkbox) { return (checkbox.dataset.productType || '').trim(); })
                    .filter(function (type) { return type.length > 0; })
            );

            if (countLabel) {
                countLabel.textContent = count + ' selected';
            }

            if (editButton) {
                editButton.disabled = !(count >= 1 && distinctTypes.size === 1);
            }

            if (deleteButton) {
                deleteButton.disabled = count === 0;
            }

            if (mixedHint) {
                mixedHint.hidden = distinctTypes.size <= 1;
            }

            if (selectAll) {
                selectAll.checked = checkboxes.length > 0 && count === checkboxes.length;
                selectAll.indeterminate = count > 0 && count < checkboxes.length;
            }

            if (soldHint && soldHeadline) {
                if (soldCount > 0) {
                    soldHeadline.textContent = soldCount === 1
                        ? '1 selected product is already sold.'
                        : soldCount + ' selected products are already sold.';
                    soldHint.hidden = false;
                } else {
                    soldHeadline.textContent = '';
                    soldHint.hidden = true;
                }
            }
        }

        if (selectAll) {
            selectAll.addEventListener('change', function () {
                checkboxes.forEach(function (checkbox) {
                    checkbox.checked = selectAll.checked;
                });
                updateSelectionState();
            });
        }

        form.addEventListener('change', function (event) {
            if (event.target.classList && event.target.classList.contains('js-product-select')) {
                updateSelectionState();
            }
        });

        form.addEventListener('submit', function (event) {
            var checked = getCheckedBoxes();
            var count = checked.length;
            if (count === 0) {
                event.preventDefault();
                return;
            }

            if (editButton && event.submitter === editButton) {
                return;
            }

            if (deleteButton && event.submitter && event.submitter !== deleteButton) {
                return;
            }

            var soldCount = checked.filter(function (checkbox) {
                return checkbox.dataset.sold === 'true';
            }).length;
            var message = soldCount === 0
                ? 'Remove ' + count + (count === 1 ? ' selected product?' : ' selected products?')
                : (count === 1
                    ? 'The selected product is already sold.'
                    : soldCount + ' of the ' + count + ' selected products are already sold.')
                  + '\n\n' + (form.dataset.soldWarning || '') + '\n\nRemove anyway?';

            if (!window.confirm(message)) {
                event.preventDefault();
            }
        });

        window.addEventListener('pageshow', updateSelectionState);
        updateSelectionState();
    });
})();
