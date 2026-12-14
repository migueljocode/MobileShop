(function () {
    'use strict';

    document.addEventListener('DOMContentLoaded', function () {
        var form = document.getElementById('dashboardInventorySearchForm');
        var queryInput = document.getElementById('dashboardInventoryQuery');
        var typeSelect = document.getElementById('dashboardInventoryType');
        var availabilitySelect = document.getElementById('dashboardInventoryAvailability');
        var clearButton = document.getElementById('dashboardInventoryClear');
        var summaryEl = document.getElementById('dashboardSearchSummary');
        var resultsWrap = document.getElementById('dashboardSearchResults');
        var resultsBody = document.getElementById('dashboardSearchResultsBody');
        var emptyWrap = document.getElementById('dashboardSearchEmpty');

        var modalEl = document.getElementById('dashboardProductDetailsModal');
        var modalTitleEl = document.getElementById('dashboardProductDetailsModalLabel');
        var modalSubtitleEl = document.getElementById('dashboardProductDetailsSubtitle');
        var modalErrorEl = document.getElementById('dashboardProductDetailsError');
        var modalLoadingEl = document.getElementById('dashboardProductDetailsLoading');
        var modalContentEl = document.getElementById('dashboardProductDetailsContent');
        var modalBadgesEl = document.getElementById('dashboardProductDetailsBadges');
        var modalPriceEl = document.getElementById('dashboardProductDetailsPrice');
        var modalCoreEl = document.getElementById('dashboardProductDetailsCore');
        var modalSpecsEl = document.getElementById('dashboardProductDetailsSpecs');
        var modalModelsWrap = document.getElementById('dashboardProductDetailsModelsWrap');
        var modalModelsList = document.getElementById('dashboardProductDetailsModels');
        var modalNoTransactionsEl = document.getElementById('dashboardProductDetailsNoTransactions');
        var modalTransactionsWrap = document.getElementById('dashboardProductDetailsTransactionsWrap');
        var modalTransactionsBody = document.getElementById('dashboardProductDetailsTransactionsBody');
        var modalEditLink = document.getElementById('dashboardProductDetailsEditLink');
        var modalFullLink = document.getElementById('dashboardProductDetailsFullLink');

        if (!form || !queryInput || !typeSelect || !availabilitySelect || !summaryEl || !resultsWrap || !resultsBody || !emptyWrap) {
            return;
        }

        var debounceTimer = null;
        var searchController = null;
        var searchRequestId = 0;
        var detailsController = null;
        var detailsRequestId = 0;
        var isResetting = false;
        var modalInstance = null;

        function getModalInstance() {
            if (!modalEl || !window.bootstrap || !window.bootstrap.Modal) {
                return null;
            }
            if (!modalInstance) {
                modalInstance = window.bootstrap.Modal.getOrCreateInstance(modalEl);
            }
            return modalInstance;
        }

        function isDigitsOnly(value) {
            return typeof value === 'string' && value.length > 0 && /^\d+$/.test(value);
        }

        function createStatusChip(text, modifier) {
            var span = document.createElement('span');
            span.className = 'status-chip status-chip--' + modifier;
            span.textContent = text;
            return span;
        }

        function resetSearchView() {
            if (debounceTimer) {
                window.clearTimeout(debounceTimer);
                debounceTimer = null;
            }
            if (searchController) {
                searchController.abort();
                searchController = null;
            }
            searchRequestId += 1;

            summaryEl.textContent = '';
            resultsBody.replaceChildren();
            resultsWrap.classList.add('d-none');
            emptyWrap.classList.add('d-none');
            if (clearButton) {
                clearButton.classList.add('d-none');
            }
        }

        function buildSummaryText(shownCount, totalCount) {
            if (totalCount === 0) {
                return 'No matching products found.';
            }
            if (totalCount > shownCount) {
                return 'Showing ' + shownCount + ' of ' + totalCount + ' matching products.';
            }
            if (totalCount === 1) {
                return '1 matching product found.';
            }
            return totalCount + ' matching products found.';
        }

        function renderSearchResults(data) {
            var items = Array.isArray(data && data.items) ? data.items : [];
            var totalCount = typeof (data && data.totalCount) === 'number' ? data.totalCount : items.length;

            if (clearButton) {
                clearButton.classList.remove('d-none');
            }

            summaryEl.textContent = buildSummaryText(items.length, totalCount);

            if (items.length === 0) {
                resultsBody.replaceChildren();
                resultsWrap.classList.add('d-none');
                emptyWrap.classList.remove('d-none');
                return;
            }

            var fragment = document.createDocumentFragment();
            items.forEach(function (item) {
                var tr = document.createElement('tr');

                var tdType = document.createElement('td');
                tdType.textContent = item.type || '';
                tr.appendChild(tdType);

                var tdName = document.createElement('td');
                tdName.setAttribute('dir', 'auto');
                tdName.textContent = item.name || '';
                tr.appendChild(tdName);

                var tdIdentifier = document.createElement('td');
                tdIdentifier.setAttribute('dir', 'auto');
                if (isDigitsOnly(item.identifier)) {
                    tdIdentifier.className = 'num';
                }
                tdIdentifier.textContent = item.identifier || '';
                tr.appendChild(tdIdentifier);

                var tdPart = document.createElement('td');
                tdPart.textContent = item.partNumberLabel || 'N/A';
                tr.appendChild(tdPart);

                var tdColor = document.createElement('td');
                tdColor.textContent = item.color || 'N/A';
                tr.appendChild(tdColor);

                var tdPrice = document.createElement('td');
                tdPrice.className = 'num';
                tdPrice.textContent = item.priceLabel || '';
                tr.appendChild(tdPrice);

                var tdStatus = document.createElement('td');
                var statusChips = document.createElement('div');
                statusChips.className = 'status-chips';
                statusChips.appendChild(createStatusChip(item.isSold ? 'Sold' : 'Available', item.isSold ? 'sold' : 'available'));
                if (item.isSecondHand) {
                    statusChips.appendChild(createStatusChip('Second-hand', 'used'));
                }
                tdStatus.appendChild(statusChips);
                tr.appendChild(tdStatus);

                var tdActions = document.createElement('td');
                var actionsWrap = document.createElement('div');
                actionsWrap.className = 'd-flex flex-wrap gap-2';

                var detailsBtn = document.createElement('button');
                detailsBtn.type = 'button';
                detailsBtn.className = 'btn btn-outline-primary btn-sm';
                detailsBtn.setAttribute('data-quick-details', '');
                detailsBtn.setAttribute('data-product-id', String(item.productId));
                detailsBtn.setAttribute('data-product-type', item.typeKey || '');
                detailsBtn.textContent = 'Details';
                actionsWrap.appendChild(detailsBtn);

                var fullLink = document.createElement('a');
                fullLink.className = 'btn btn-outline-secondary btn-sm';
                fullLink.href = '/Products/Details?id=' + encodeURIComponent(String(item.productId)) + '&type=' + encodeURIComponent(item.typeKey || '');
                fullLink.textContent = 'Full page';
                actionsWrap.appendChild(fullLink);

                tdActions.appendChild(actionsWrap);
                tr.appendChild(tdActions);

                fragment.appendChild(tr);
            });

            resultsBody.replaceChildren(fragment);
            emptyWrap.classList.add('d-none');
            resultsWrap.classList.remove('d-none');
        }

        function runSearch() {
            var q = queryInput.value.trim();
            var type = typeSelect.value || 'all';
            var availability = availabilitySelect.value || 'all';

            if (q.length === 0 && type === 'all' && availability === 'all') {
                resetSearchView();
                return;
            }

            if (searchController) {
                searchController.abort();
            }

            searchController = new AbortController();
            var currentRequestId = ++searchRequestId;

            if (clearButton) {
                clearButton.classList.remove('d-none');
            }
            summaryEl.textContent = 'Searching inventory...';

            var params = new URLSearchParams({
                handler: 'SearchInventory',
                q: q,
                type: type,
                availability: availability
            });

            fetch('/?' + params.toString(), {
                method: 'GET',
                headers: { 'Accept': 'application/json' },
                signal: searchController.signal
            })
                .then(function (response) {
                    if (!response.ok) {
                        throw new Error('Failed to search inventory.');
                    }
                    return response.json();
                })
                .then(function (data) {
                    if (currentRequestId !== searchRequestId) {
                        return;
                    }
                    renderSearchResults(data);
                })
                .catch(function (error) {
                    if (error && error.name === 'AbortError') {
                        return;
                    }
                    if (currentRequestId !== searchRequestId) {
                        return;
                    }
                    resultsBody.replaceChildren();
                    resultsWrap.classList.add('d-none');
                    emptyWrap.classList.add('d-none');
                    summaryEl.textContent = 'Unable to search inventory right now. Please try again.';
                });
        }

        function appendDefinitionPair(dlEl, label, value) {
            var dt = document.createElement('dt');
            dt.className = 'col-sm-4 text-muted';
            dt.textContent = label;
            dlEl.appendChild(dt);

            var dd = document.createElement('dd');
            dd.className = 'col-sm-8';
            dd.setAttribute('dir', 'auto');
            dd.textContent = value;
            dlEl.appendChild(dd);
        }

        function showModalError(message) {
            modalLoadingEl.classList.add('d-none');
            modalContentEl.classList.add('d-none');
            modalErrorEl.textContent = message;
            modalErrorEl.classList.remove('d-none');
            if (modalEditLink) {
                modalEditLink.classList.add('d-none');
            }
            if (modalFullLink) {
                modalFullLink.classList.add('d-none');
            }
        }

        function renderProductDetailsModal(details) {
            modalTitleEl.textContent = details.title || 'Product details';
            modalSubtitleEl.textContent = details.type || '';

            modalBadgesEl.replaceChildren();
            modalBadgesEl.appendChild(createStatusChip(details.isSold ? 'Sold' : 'Available', details.isSold ? 'sold' : 'available'));
            if (details.isSecondHand) {
                modalBadgesEl.appendChild(createStatusChip('Second-hand', 'used'));
            }

            modalPriceEl.textContent = details.priceLabel || '';

            modalCoreEl.replaceChildren();
            appendDefinitionPair(modalCoreEl, 'Identifier', details.identifier || 'N/A');
            appendDefinitionPair(modalCoreEl, 'Color', details.color || 'N/A');
            appendDefinitionPair(modalCoreEl, 'Owner', details.ownerLabel || 'Not sold');
            appendDefinitionPair(modalCoreEl, 'Second-hand', details.isSecondHand ? 'Yes' : 'No');
            appendDefinitionPair(modalCoreEl, 'Guarantee', details.guaranteeLabel || 'None');

            modalSpecsEl.replaceChildren();
            if (Array.isArray(details.specs)) {
                details.specs.forEach(function (spec) {
                    appendDefinitionPair(modalSpecsEl, spec.label || '', spec.value || 'N/A');
                });
            }

            var models = Array.isArray(details.compatibleModels) ? details.compatibleModels : [];
            if (models.length > 0) {
                var modelsFragment = document.createDocumentFragment();
                models.forEach(function (modelName) {
                    var li = document.createElement('li');
                    li.textContent = modelName;
                    modelsFragment.appendChild(li);
                });
                modalModelsList.replaceChildren(modelsFragment);
                modalModelsWrap.classList.remove('d-none');
            } else {
                modalModelsList.replaceChildren();
                modalModelsWrap.classList.add('d-none');
            }

            var transactions = Array.isArray(details.transactions) ? details.transactions : [];
            if (transactions.length > 0) {
                var txFragment = document.createDocumentFragment();
                transactions.forEach(function (tx) {
                    var tr = document.createElement('tr');

                    var tdDate = document.createElement('td');
                    tdDate.textContent = tx.dateJalali || '';
                    tr.appendChild(tdDate);

                    var tdDirection = document.createElement('td');
                    tdDirection.textContent = tx.directionLabel || '';
                    tr.appendChild(tdDirection);

                    var tdPrice = document.createElement('td');
                    tdPrice.className = 'num';
                    tdPrice.textContent = tx.finishedPriceLabel || '';
                    tr.appendChild(tdPrice);

                    var tdSeller = document.createElement('td');
                    tdSeller.textContent = tx.sellerLabel || '';
                    tr.appendChild(tdSeller);

                    var tdCustomer = document.createElement('td');
                    tdCustomer.textContent = tx.customerLabel || '';
                    tr.appendChild(tdCustomer);

                    txFragment.appendChild(tr);
                });
                modalTransactionsBody.replaceChildren(txFragment);
                modalNoTransactionsEl.classList.add('d-none');
                modalTransactionsWrap.classList.remove('d-none');
            } else {
                modalTransactionsBody.replaceChildren();
                modalTransactionsWrap.classList.add('d-none');
                modalNoTransactionsEl.classList.remove('d-none');
            }

            var typeParam = details.typeKey || '';
            var idParam = String(details.productId);
            if (modalEditLink) {
                modalEditLink.href = '/Products/Edit?id=' + encodeURIComponent(idParam) + '&type=' + encodeURIComponent(typeParam);
                modalEditLink.classList.remove('d-none');
            }
            if (modalFullLink) {
                modalFullLink.href = '/Products/Details?id=' + encodeURIComponent(idParam) + '&type=' + encodeURIComponent(typeParam);
                modalFullLink.classList.remove('d-none');
            }

            modalErrorEl.classList.add('d-none');
            modalLoadingEl.classList.add('d-none');
            modalContentEl.classList.remove('d-none');
        }

        function openDetailsModal(productId, productType) {
            if (!modalEl) {
                return;
            }

            if (detailsController) {
                detailsController.abort();
            }
            detailsController = new AbortController();
            var currentDetailsRequestId = ++detailsRequestId;

            modalTitleEl.textContent = 'Product details';
            modalSubtitleEl.textContent = '';
            modalErrorEl.classList.add('d-none');
            modalErrorEl.textContent = '';
            modalContentEl.classList.add('d-none');
            modalLoadingEl.classList.remove('d-none');
            if (modalEditLink) {
                modalEditLink.classList.add('d-none');
            }
            if (modalFullLink) {
                modalFullLink.classList.add('d-none');
            }

            var modal = getModalInstance();
            if (modal) {
                modal.show();
            }

            var params = new URLSearchParams({
                handler: 'ProductDetails',
                id: String(productId),
                type: productType
            });

            fetch('/?' + params.toString(), {
                method: 'GET',
                headers: { 'Accept': 'application/json' },
                signal: detailsController.signal
            })
                .then(function (response) {
                    if (response.status === 404) {
                        throw new Error('This product could not be found. It may have been removed.');
                    }
                    if (!response.ok) {
                        throw new Error('Unable to load product details right now.');
                    }
                    return response.json();
                })
                .then(function (data) {
                    if (currentDetailsRequestId !== detailsRequestId) {
                        return;
                    }
                    renderProductDetailsModal(data);
                })
                .catch(function (error) {
                    if (error && error.name === 'AbortError') {
                        return;
                    }
                    if (currentDetailsRequestId !== detailsRequestId) {
                        return;
                    }
                    showModalError((error && error.message) || 'Unable to load product details.');
                });
        }

        queryInput.addEventListener('input', function () {
            if (debounceTimer) {
                window.clearTimeout(debounceTimer);
            }
            debounceTimer = window.setTimeout(function () {
                runSearch();
            }, 220);
        });

        typeSelect.addEventListener('change', function () {
            if (isResetting) {
                return;
            }
            if (debounceTimer) {
                window.clearTimeout(debounceTimer);
                debounceTimer = null;
            }
            runSearch();
        });

        availabilitySelect.addEventListener('change', function () {
            if (isResetting) {
                return;
            }
            if (debounceTimer) {
                window.clearTimeout(debounceTimer);
                debounceTimer = null;
            }
            runSearch();
        });

        form.addEventListener('submit', function (event) {
            event.preventDefault();
            if (debounceTimer) {
                window.clearTimeout(debounceTimer);
                debounceTimer = null;
            }
            runSearch();
        });

        if (clearButton) {
            clearButton.addEventListener('click', function () {
                isResetting = true;
                queryInput.value = '';
                typeSelect.value = 'all';
                availabilitySelect.value = 'all';
                typeSelect.dispatchEvent(new Event('change', { bubbles: false }));
                availabilitySelect.dispatchEvent(new Event('change', { bubbles: false }));
                isResetting = false;
                resetSearchView();
                queryInput.focus();
            });
        }

        resultsWrap.addEventListener('click', function (event) {
            var trigger = event.target.closest('[data-quick-details]');
            if (!trigger) {
                return;
            }
            var productId = trigger.getAttribute('data-product-id');
            var productType = trigger.getAttribute('data-product-type') || '';
            if (!productId) {
                return;
            }
            openDetailsModal(productId, productType);
        });
    });
})();
