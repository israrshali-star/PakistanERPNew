(function () {
    'use strict';

    var receiptModal = null;
    var dataTable = null;
    var canCreate = false;
    var canEdit = false;
    var canDelete = false;
    var customers = [];
    var returnAfterEditUrl = null;
    var openedFromReturnUrl = false;
    var currentCompanyId = 0;
    var maxReceiptAttachments = 10;
    var TRADE_INVOICE_COMPANY_ID = 3;

    function isSafeReturnUrl(url) {
        if (!url || typeof url !== 'string') {
            return false;
        }
        if (url.charAt(0) !== '/' || url.indexOf('//') === 0) {
            return false;
        }
        return url.indexOf('/Customers/Ledger/') === 0
            || url.indexOf('/Customers/Statement/') === 0
            || url === '/SalesInvoices'
            || url.indexOf('/SalesInvoices?') === 0;
    }

    function goBackToReturnUrl() {
        if (!returnAfterEditUrl || !isSafeReturnUrl(returnAfterEditUrl)) {
            return false;
        }
        var url = returnAfterEditUrl;
        returnAfterEditUrl = null;
        openedFromReturnUrl = false;
        window.location.href = url;
        return true;
    }

    function escapeHtml(text) {
        return $('<div>').text(text ?? '').html();
    }

    function formatMoney(value) {
        var num = parseFloat(value) || 0;
        return num.toLocaleString('en-PK', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function formatDate(value) {
        if (!value) {
            return '';
        }
        if (typeof value === 'string') {
            var match = /^(\d{4})-(\d{2})-(\d{2})/.exec(value.trim());
            if (match) {
                return match[3] + '/' + match[2] + '/' + match[1];
            }
        }
        var d = value instanceof Date ? value : new Date(value);
        if (isNaN(d.getTime())) {
            return value;
        }
        return d.toLocaleDateString('en-GB');
    }

    function toInputDate(value) {
        if (!value) {
            return '';
        }

        // Prefer the calendar date from the API string (yyyy-MM-dd…) so timezone
        // conversion does not move the posting date to the previous day.
        if (typeof value === 'string') {
            var match = /^(\d{4})-(\d{2})-(\d{2})/.exec(value.trim());
            if (match) {
                return match[1] + '-' + match[2] + '-' + match[3];
            }
        }

        var d = value instanceof Date ? value : new Date(value);
        if (isNaN(d.getTime())) {
            return '';
        }

        var year = d.getFullYear();
        var month = String(d.getMonth() + 1).padStart(2, '0');
        var day = String(d.getDate()).padStart(2, '0');
        return year + '-' + month + '-' + day;
    }

    function showFormError(message) {
        $('#receipt-form-success').addClass('d-none').text('');
        $('#receipt-form-error').removeClass('d-none').text(message);
    }

    function clearFormError() {
        $('#receipt-form-error').addClass('d-none').text('');
    }

    var formSuccessTimer = null;

    function showFormSuccess(message) {
        $('#receipt-form-error').addClass('d-none').text('');
        $('#receipt-form-success').removeClass('d-none').text(message);
        if (formSuccessTimer) {
            clearTimeout(formSuccessTimer);
        }
        formSuccessTimer = setTimeout(function () {
            formSuccessTimer = null;
            clearFormSuccess();
        }, 2500);
    }

    function clearFormSuccess() {
        if (formSuccessTimer) {
            clearTimeout(formSuccessTimer);
            formSuccessTimer = null;
        }
        $('#receipt-form-success').addClass('d-none').text('');
    }

    function clearFormMessages() {
        clearFormError();
        clearFormSuccess();
    }

    function getApiErrorMessage(xhr, fallback) {
        var body = xhr && xhr.responseJSON;
        if (!body) {
            return fallback;
        }
        return body.message || body.Message || body.title || body.detail || fallback;
    }

    function showCompanyWarning(message) {
        $('#receipt-company-warning')
            .removeClass('d-none')
            .text(message || 'Select a company from the top navbar to manage customer receipts.');
    }

    function hideCompanyWarning() {
        $('#receipt-company-warning').addClass('d-none').text('');
    }

    var amountWordsTimer = null;
    var amountWordsRequest = 0;
    var isSaving = false;

    function updateAmountInWords() {
        var $words = $('#receipt-amount-words');
        var amount = parseFloat($('#receipt-amount').val());
        if (!$words.length) {
            return;
        }

        var requestId = ++amountWordsRequest;
        if (!amount || amount <= 0) {
            $words.text('');
            return;
        }

        clearTimeout(amountWordsTimer);
        amountWordsTimer = setTimeout(function () {
            $.getJSON('/api/lookup/amount-in-words', { amount: amount })
                .done(function (res) {
                    if (requestId !== amountWordsRequest) {
                        return;
                    }
                    $words.text(res.text || '');
                })
                .fail(function () {
                    if (requestId !== amountWordsRequest) {
                        return;
                    }
                    $words.text('');
                });
        }, 250);
    }

    function clearSelect2($el) {
        if (window.setPaSelect2Value) {
            window.setPaSelect2Value($el, '', '');
            return;
        }
        $el.val(null).trigger('change');
    }

    function syncSelect2Width($elements) {
        $elements.each(function () {
            var $el = $(this);
            if ($el.data('select2')) {
                $el.next('.select2-container').css('width', '100%');
            }
        });
    }

    function fetchNextReceiptNumber() {
        return $.ajax({
            url: '/api/customer-receipts/next-receipt-number',
            method: 'GET',
            dataType: 'json',
            cache: false
        })
            .done(function (res) {
                $('#receipt-number').val(res.receiptNumber);
            })
            .fail(function (xhr) {
                showFormError(getApiErrorMessage(xhr, 'Could not generate receipt number.'));
            });
    }

    function setSavingState(saving) {
        isSaving = saving;
        var $btn = $('#btn-save-receipt');
        $btn.prop('disabled', saving);
        $btn.text(saving ? 'Saving...' : 'Save Receipt');
    }

    function ensureCompanySelected() {
        return $.getJSON('/api/company/current');
    }

    var DRAWN_ON_PREFIX = 'Drawn on: ';

    function parseNotesFields(notes) {
        if (!notes) {
            return { drawnOnBank: '', userNotes: '' };
        }
        var lines = notes.split('\n');
        if (lines[0].indexOf(DRAWN_ON_PREFIX) === 0) {
            return {
                drawnOnBank: lines[0].substring(DRAWN_ON_PREFIX.length).trim(),
                userNotes: lines.slice(1).join('\n').trim()
            };
        }
        return { drawnOnBank: '', userNotes: notes.trim() };
    }

    function buildNotesPayload(drawnOnBank, userNotes) {
        var parts = [];
        if (drawnOnBank && drawnOnBank.trim()) {
            parts.push(DRAWN_ON_PREFIX + drawnOnBank.trim());
        }
        if (userNotes && userNotes.trim()) {
            parts.push(userNotes.trim());
        }
        return parts.length ? parts.join('\n') : null;
    }

    function getChequeBankType() {
        if ($('#cheque-type-same-bank').is(':checked')) {
            return 1;
        }
        if ($('#cheque-type-other-bank').is(':checked')) {
            return 2;
        }
        return null;
    }

    // API returns enums as strings (JsonStringEnumConverter); selects use numeric values.
    function normalizePaymentMethodValue(value) {
        if (value === null || value === undefined || value === '') {
            return 1;
        }

        var asNumber = parseInt(value, 10);
        if (!isNaN(asNumber) && asNumber > 0) {
            return asNumber;
        }

        var name = String(value).replace(/\s+/g, '').toLowerCase();
        if (name === 'cheque') {
            return 2;
        }
        if (name === 'banktransfer') {
            return 3;
        }

        return 1;
    }

    function normalizeChequeBankTypeValue(value) {
        if (value === null || value === undefined || value === '') {
            return null;
        }

        var asNumber = parseInt(value, 10);
        if (!isNaN(asNumber) && asNumber > 0) {
            return asNumber;
        }

        var name = String(value).replace(/\s+/g, '').toLowerCase();
        if (name === 'samebank') {
            return 1;
        }
        if (name === 'otherbank') {
            return 2;
        }

        return null;
    }

    function isReceiptReturned(receipt) {
        var status = receipt && (receipt.status || receipt.Status);
        if (status === 3 || status === 'Returned') {
            return true;
        }
        return String(status || '').toLowerCase() === 'returned';
    }

    function isReceiptLockedFromEdit(receipt) {
        if (!receipt) {
            return false;
        }
        if (isReceiptReturned(receipt)) {
            return true;
        }

        var chequeType = normalizeChequeBankTypeValue(receipt.chequeBankType || receipt.ChequeBankType);
        if (chequeType === 1) {
            return false;
        }

        if (receipt.isDeposited === true || receipt.IsDeposited === true) {
            return true;
        }

        return !!(receipt.clearedAt || receipt.ClearedAt);
    }

    function setChequeBankType(value) {
        $('#cheque-type-same-bank').prop('checked', value === 1);
        $('#cheque-type-other-bank').prop('checked', value === 2);
        toggleChequeTypeFields();
    }

    function toggleChequeTypeFields() {
        var chequeType = getChequeBankType();
        var isSameBank = chequeType === 1;
        var isOtherBank = chequeType === 2;

        $('.same-bank-cheque-fields').toggleClass('d-none', !isSameBank);
        $('.other-bank-cheque-fields').toggleClass('d-none', !isOtherBank);

        $('#same-bank-id, #same-bank-cheque-number, #same-bank-cheque-date').prop('required', isSameBank);
        $('#cheque-number, #cheque-date').prop('required', isOtherBank);

        if (!isSameBank) {
            clearSelect2($('#same-bank-id'));
            $('#same-bank-cheque-number, #same-bank-cheque-date').val('');
        }
        if (!isOtherBank) {
            $('#cheque-number, #cheque-date, #cheque-drawn-bank').val('');
        }

        if (isSameBank) {
            syncSelect2Width($('#same-bank-id'));
        }
    }

    function togglePaymentFields() {
        var method = parseInt($('#payment-method').val(), 10) || 1;
        var isCash = method === 1;
        var isCheque = method === 2;
        var isBankTransfer = method === 3;
        var showDepositBank = isCash || isBankTransfer;

        $('.cheque-panel').toggleClass('d-none', !isCheque);
        $('.bank-transfer-fields').toggleClass('d-none', !showDepositBank);

        $('#receipt-bank-id').prop('required', showDepositBank);

        if (!isCheque) {
            setChequeBankType(null);
        } else if (!getChequeBankType()) {
            setChequeBankType(2);
        } else {
            toggleChequeTypeFields();
        }

        if (isCheque) {
            clearSelect2($('#receipt-bank-id'));
        }

        syncSelect2Width($('#payment-method, #receipt-bank-id, #same-bank-id'));

        var $notesLabel = $('label[for="receipt-notes"]');
        var $notesHint = $('#receipt-notes-hint');
        var $bankHint = $('#receipt-bank-hint');
        if (isBankTransfer) {
            $notesLabel.text('Ref No / Notes');
            if ($notesHint.length) {
                $notesHint.removeClass('d-none').text('Shown as Check/Ref No on the payment receipt.');
            }
            if ($bankHint.length) {
                $bankHint.text('Direct bank transfer posts immediately to this bank account.');
            }
        } else if (isCash) {
            $notesLabel.text('Notes');
            if ($notesHint.length) {
                $notesHint.addClass('d-none').text('');
            }
            if ($bankHint.length) {
                $bankHint.text('Select the bank where the customer deposited this cash. Posts immediately to that bank account.');
            }
        } else {
            $notesLabel.text('Notes');
            if ($notesHint.length) {
                $notesHint.addClass('d-none').text('');
            }
        }
    }

    function setFormReadOnly(isReadOnly) {
        $('#receipt-form')
            .find('input, select, textarea, button[type="submit"]')
            .not('[data-bs-dismiss="modal"]')
            .not('#receipt-attachment-upload')
            .prop('disabled', isReadOnly);
        $('#btn-generate-receipt-number').prop('disabled', isReadOnly);
        updateAttachmentUploadState(getListedAttachmentCount());
        if (isReadOnly) {
            $('#receipt-deposited-warning').removeClass('d-none');
        } else {
            $('#receipt-deposited-warning').addClass('d-none');
        }
    }

    function clearAttachmentUi() {
        $('#receipt-attachment-upload').val('');
        $('#receipt-attachments-list').empty();
        updateAttachmentUploadState(0);
    }

    function updateAttachmentHint() {
        var $hint = $('#receipt-attachments-hint');
        if (!$hint.length) {
            return;
        }

        var base = 'Upload cheque copy or bank transfer screenshot/picture (JPG, PNG, or PDF). '
            + 'You can attach files when creating or editing a receipt.';
        if (currentCompanyId === TRADE_INVOICE_COMPANY_ID) {
            $hint.text(base + ' Maximum ' + maxReceiptAttachments + ' files per receipt.');
        } else {
            $hint.text(base);
        }
    }

    function updateAttachmentUploadState(existingCount) {
        var remaining = Math.max(0, maxReceiptAttachments - (existingCount || 0));
        var $input = $('#receipt-attachment-upload');
        $input.prop('disabled', remaining <= 0);
        if (remaining <= 0) {
            $input.attr('title', 'Maximum ' + maxReceiptAttachments + ' attachments allowed per receipt.');
        } else {
            $input.removeAttr('title');
        }
    }

    function getSelectedAttachmentCount() {
        var input = $('#receipt-attachment-upload')[0];
        return input && input.files ? input.files.length : 0;
    }

    function getListedAttachmentCount() {
        return $('#receipt-attachments-list li').length;
    }

    function validateAttachmentSelection(selectedCount, existingCount) {
        var total = (existingCount || 0) + (selectedCount || 0);
        if (total > maxReceiptAttachments) {
            return 'Maximum ' + maxReceiptAttachments + ' attachments allowed per receipt.';
        }
        return null;
    }

    function renderAttachments(attachments) {
        var $list = $('#receipt-attachments-list');
        $list.empty();
        var items = attachments || [];
        updateAttachmentUploadState(items.length);
        if (!items.length) {
            return;
        }

        items.forEach(function (item) {
            var id = item.id || item.Id;
            var name = item.fileName || item.FileName || 'file';
            var size = item.fileSizeBytes || item.FileSizeBytes || 0;
            var sizeKb = size ? (size / 1024).toFixed(1) + ' KB' : '';
            var $row = $('<li class="list-group-item d-flex justify-content-between align-items-center px-0"></li>');
            $row.append(
                $('<a></a>')
                    .attr('href', '/api/customer-receipts/attachments/' + id + '/download')
                    .attr('target', '_blank')
                    .text(name + (sizeKb ? ' (' + sizeKb + ')' : ''))
            );
            if (canEdit) {
                $row.append(
                    $('<button type="button" class="btn btn-sm btn-outline-danger btn-delete-receipt-attachment"></button>')
                        .attr('data-id', id)
                        .attr('title', 'Delete attachment')
                        .html('<i class="fa-solid fa-trash"></i>')
                );
            }
            $list.append($row);
        });
    }

    function uploadReceiptFiles(receiptId, files) {
        if (!receiptId || !files || !files.length) {
            return $.Deferred().resolve().promise();
        }

        var deferred = $.Deferred();
        var index = 0;
        var fileList = Array.prototype.slice.call(files);

        function uploadNext() {
            if (index >= fileList.length) {
                deferred.resolve();
                return;
            }

            var formData = new FormData();
            formData.append('file', fileList[index]);
            index += 1;

            $.ajax({
                url: '/api/customer-receipts/' + receiptId + '/attachments',
                method: 'POST',
                data: formData,
                processData: false,
                contentType: false
            })
                .done(uploadNext)
                .fail(function (xhr) {
                    deferred.reject(xhr);
                });
        }

        uploadNext();
        return deferred.promise();
    }

    function reloadAttachments(receiptId) {
        if (!receiptId) {
            clearAttachmentUi();
            return;
        }

        $.getJSON('/api/customer-receipts/' + receiptId + '/attachments')
            .done(function (items) {
                renderAttachments(items);
            })
            .fail(function () {
                // keep existing list on failure
            });
    }

    function cacheCustomer(item) {
        if (!item || item.id == null || item.id === '') {
            return;
        }

        var id = parseInt(item.id, 10);
        if (!id) {
            return;
        }

        var mapped = {
            id: id,
            buyerId: item.buyerId,
            buyerName: item.buyerName,
            balance: item.balance
        };
        var index = customers.findIndex(function (c) { return c.id === id; });
        if (index >= 0) {
            customers[index] = mapped;
        } else {
            customers.push(mapped);
        }
    }

    function applySavedReceiptToCustomerCache(payload) {
        if (!payload || !payload.customerId) {
            return;
        }

        var customer = customers.find(function (c) { return c.id === payload.customerId; });
        if (!customer) {
            return;
        }

        var postsImmediately = payload.paymentMethod !== 2 || payload.chequeBankType === 1;
        if (postsImmediately) {
            customer.balance = (parseFloat(customer.balance) || 0) - (parseFloat(payload.amount) || 0);
        }
    }

    var allocationTimer = null;
    var allocationRequest = 0;

    function showsInvoiceAllocation() {
        return currentCompanyId === TRADE_INVOICE_COMPANY_ID;
    }

    function clearAllocationPanel() {
        $('#receipt-remaining-balance').text('PKR 0.00');
        $('#receipt-allocation-invoices').html(
            '<tr><td colspan="3" class="text-center text-muted">Enter amount to see invoices.</td></tr>'
        );
    }

    function hideAllocationPanel() {
        allocationRequest += 1;
        if (allocationTimer) {
            clearTimeout(allocationTimer);
            allocationTimer = null;
        }
        $('#receipt-allocation-panel').addClass('d-none');
        clearAllocationPanel();
    }

    function renderAllocation(allocation) {
        var remaining = Math.max(0, parseFloat(allocation.remainingBalance) || 0);
        $('#receipt-remaining-balance').text('PKR ' + formatMoney(remaining));

        var invoices = allocation.invoices || [];
        var unallocated = parseFloat(allocation.unallocatedAmount) || 0;
        var rows = invoices.map(function (invoice) {
            var date = invoice.invoiceDate ? formatDate(invoice.invoiceDate) : '—';
            return '<tr>' +
                '<td>' + escapeHtml(invoice.invoiceNumber || '') + '</td>' +
                '<td>' + escapeHtml(date) + '</td>' +
                '<td class="text-end">PKR ' + formatMoney(invoice.appliedAmount) + '</td>' +
                '</tr>';
        });

        if (unallocated > 0.004) {
            rows.push(
                '<tr>' +
                '<td>Advance (unallocated)</td>' +
                '<td>—</td>' +
                '<td class="text-end">PKR ' + formatMoney(unallocated) + '</td>' +
                '</tr>'
            );
        }

        if (!rows.length) {
            $('#receipt-allocation-invoices').html(
                '<tr><td colspan="3" class="text-center text-muted">No open invoices to adjust.</td></tr>'
            );
            return;
        }

        $('#receipt-allocation-invoices').html(rows.join(''));
    }

    function refreshInvoiceAllocation() {
        if (!showsInvoiceAllocation()) {
            hideAllocationPanel();
            return;
        }

        var customerId = parseInt($('#receipt-customer-id').val(), 10) || 0;
        var receiptDate = $('#receipt-date').val();
        var amount = parseFloat($('#receipt-amount').val()) || 0;
        var receiptId = parseInt($('#receipt-id').val(), 10) || 0;

        if (!customerId) {
            $('#receipt-allocation-panel').addClass('d-none');
            clearAllocationPanel();
            return;
        }

        $('#receipt-allocation-panel').removeClass('d-none');
        if (!receiptDate || amount <= 0) {
            $('#receipt-remaining-balance').text('PKR ' + formatMoney(0));
            $('#receipt-allocation-invoices').html(
                '<tr><td colspan="3" class="text-center text-muted">Enter amount to see invoices.</td></tr>'
            );
            return;
        }

        var requestId = ++allocationRequest;
        var query = {
            customerId: customerId,
            receiptDate: receiptDate,
            amount: amount
        };
        if (receiptId) {
            query.receiptId = receiptId;
        }

        $.getJSON('/api/customer-receipts/invoice-allocation', query)
            .done(function (allocation) {
                if (requestId !== allocationRequest) {
                    return;
                }
                renderAllocation(allocation);
            })
            .fail(function () {
                if (requestId !== allocationRequest) {
                    return;
                }
                $('#receipt-allocation-invoices').html(
                    '<tr><td colspan="3" class="text-center text-muted">Could not load invoice allocation.</td></tr>'
                );
            });
    }

    function scheduleInvoiceAllocation() {
        if (allocationTimer) {
            clearTimeout(allocationTimer);
        }
        allocationTimer = setTimeout(refreshInvoiceAllocation, 250);
    }

    function updateCustomerBalanceHint() {
        var customerId = parseInt($('#receipt-customer-id').val(), 10) || 0;
        var customer = customers.find(function (c) { return c.id === customerId; });
        if (customer) {
            $('#receipt-customer-balance')
                .text('Outstanding balance: PKR ' + formatMoney(customer.balance));
        } else {
            $('#receipt-customer-balance').text('');
        }
        scheduleInvoiceAllocation();
    }

    function resetReceiptForm() {
        amountWordsRequest += 1;
        if (amountWordsTimer) {
            clearTimeout(amountWordsTimer);
            amountWordsTimer = null;
        }

        $('#receipt-id').val('');
        $('#receipt-number').val('');
        $('#receipt-date').val(toInputDate(new Date()));
        $('#receipt-amount').val('');
        $('#receipt-amount-words').text('');
        clearSelect2($('#receipt-customer-id'));
        $('#payment-method').val('1').trigger('change');
        clearSelect2($('#receipt-bank-id'));
        clearSelect2($('#same-bank-id'));
        setChequeBankType(null);
        $('#same-bank-cheque-number, #same-bank-cheque-date, #cheque-number, #cheque-date, #cheque-drawn-bank, #receipt-notes').val('');
        clearAttachmentUi();
        setFormReadOnly(false);
        togglePaymentFields();
        hideAllocationPanel();
        updateCustomerBalanceHint();
        syncSelect2Width($('#receipt-customer-id, #receipt-bank-id, #same-bank-id, #payment-method'));
    }

    function prepareFormForNextReceipt() {
        resetReceiptForm();
        clearFormMessages();
        $('#receiptModalLabel').text('New Customer Receipt');
        fetchNextReceiptNumber();
    }

    function initSelect2($element) {
        if ($element.data('select2')) {
            $element.select2('destroy');
        }

        $element.select2({
            theme: 'bootstrap-5',
            width: '100%',
            dropdownParent: $('#receiptModal'),
            minimumResultsForSearch: 0
        });
    }

    var lookupsReady = false;

    function loadLookups() {
        if (lookupsReady) {
            return $.Deferred().resolve().promise();
        }

        if (window.initPaAjaxSelect2) {
            window.initPaAjaxSelect2($('#receipt-customer-id'), {
                entity: 'customer',
                dropdownParent: '#receiptModal',
                placeholder: 'Type to search customer',
                onSelect: function (item) {
                    cacheCustomer(item);
                    updateCustomerBalanceHint();
                }
            });
            window.initPaAjaxSelect2($('#receipt-bank-id, #same-bank-id'), {
                entity: 'bank',
                dropdownParent: '#receiptModal',
                placeholder: 'Type to search bank or cash',
                limit: 100
            });
        }

        lookupsReady = true;
        return $.Deferred().resolve().promise();
    }

    function initDefaultDateFilters() {
        var today = new Date();
        var todayStr = toInputDate(today);
        $('#filter-from').val(todayStr);
        $('#filter-to').val(todayStr);
    }

    function reloadDataTable() {
        if (dataTable) {
            dataTable.ajax.reload();
        }
    }

    function initDataTable() {
        if (dataTable) {
            dataTable.ajax.reload();
            return;
        }

        dataTable = $('#customer-receipts-table').DataTable({
            processing: true,
            serverSide: true,
            ajax: {
                url: '/api/customer-receipts/datatable',
                data: function (d) {
                    d.fromDate = $('#filter-from').val();
                    d.toDate = $('#filter-to').val();
                },
                error: function (xhr) {
                    if (xhr.status === 400) {
                        showCompanyWarning(getApiErrorMessage(xhr, 'Select a company first.'));
                    }
                }
            },
            order: [[2, 'asc']],
            columns: [
                { data: 'receiptNumber' },
                { data: 'customerName' },
                {
                    data: 'receiptDate',
                    render: function (data) { return formatDate(data); }
                },
                {
                    data: 'amount',
                    className: 'text-end text-currency',
                    render: function (data) { return formatMoney(data); }
                },
                { data: 'paymentMethod', render: function (d, type, row) {
                    var label = escapeHtml(d);
                    if (row.bankName) {
                        label += ' <span class="text-muted">(' + escapeHtml(row.bankName) + ')</span>';
                    }
                    return label;
                } },
                {
                    data: 'chequeNumber',
                    render: function (data) { return data ? escapeHtml(data) : '—'; }
                },
                {
                    data: 'chequeDate',
                    render: function (data) { return data ? formatDate(data) : '—'; }
                },
                {
                    data: 'depositStatus',
                    render: function (data) {
                        if (!data || data === '—') return '—';
                        if (data.indexOf('Awaiting Approval') >= 0) {
                            return '<span class="badge bg-primary">' + escapeHtml(data) + '</span>';
                        }
                        if (data.indexOf('In Clearing') >= 0 || data.indexOf('Post-dated') >= 0) {
                            return '<span class="badge bg-warning text-dark">' + escapeHtml(data) + '</span>';
                        }
                        if (data === 'Cleared') {
                            return '<span class="badge bg-success">' + escapeHtml(data) + '</span>';
                        }
                        if (data.indexOf('Returned') >= 0) {
                            return '<span class="badge bg-danger">' + escapeHtml(data) + '</span>';
                        }
                        return escapeHtml(data);
                    }
                },
                {
                    data: null,
                    orderable: false,
                    className: 'text-end text-nowrap',
                    width: '1%',
                    render: function (data, type, row) {
                        var buttons = [
                            '<button type="button" class="btn btn-link btn-sm p-0 me-1 btn-print-receipt" data-id="' + row.id + '" title="Print / PDF">' +
                            '<i class="fa-solid fa-print"></i></button>',
                            '<button type="button" class="btn btn-link btn-sm p-0 me-1 text-success btn-share-receipt" data-id="' + row.id + '" title="Share on WhatsApp">' +
                            '<i class="fa-brands fa-whatsapp"></i></button>'
                        ];
                        if (canEdit && row.depositStatus === 'Deposited (Awaiting Approval)') {
                            buttons.push(
                                '<button type="button" class="btn btn-link btn-sm p-0 me-1 text-success btn-approve-clearance" data-id="' + row.id + '" title="Approve clearance">' +
                                '<i class="fa-solid fa-check"></i></button>'
                            );
                        }
                        if (canEdit && row.canMarkReturned) {
                            buttons.push(
                                '<button type="button" class="btn btn-link btn-sm p-0 me-1 text-danger btn-mark-returned" data-id="' + row.id + '" title="Mark cheque returned / not cleared">' +
                                '<i class="fa-solid fa-rotate-left"></i></button>'
                            );
                        }
                        if (row.depositStatus === 'Returned (Not Cleared)') {
                            return buttons.join('') || '<span class="text-muted small">Returned</span>';
                        }
                        if (canEdit && row.canModify) {
                            buttons.push(
                                '<button type="button" class="btn btn-link btn-sm p-0 me-1 btn-edit-receipt" data-id="' + row.id + '" title="Edit">' +
                                '<i class="fa-solid fa-pen"></i></button>'
                            );
                        }
                        if (canDelete && row.canModify) {
                            buttons.push(
                                '<button type="button" class="btn btn-link btn-sm p-0 text-danger btn-delete-receipt" data-id="' + row.id + '" title="Delete">' +
                                '<i class="fa-solid fa-trash"></i></button>'
                            );
                        }
                        return buttons.join('') || '—';
                    }
                }
            ]
        });
    }

    function applyReceiptPrefill(prefill) {
        if (!prefill || !prefill.customerId) {
            return;
        }

        var label = prefill.customerName || String(prefill.customerId);
        if (window.setPaSelect2Value) {
            window.setPaSelect2Value($('#receipt-customer-id'), prefill.customerId, label, { trigger: false });
        } else {
            $('#receipt-customer-id').val(prefill.customerId);
        }

        if (prefill.amount && Number(prefill.amount) > 0) {
            $('#receipt-amount').val(Number(prefill.amount).toFixed(2));
            updateAmountInWords();
        }

        if (prefill.invoiceNumber) {
            $('#receipt-notes').val('Against ' + prefill.invoiceNumber);
        }

        $.getJSON('/api/lookup/search', { entity: 'customer', id: prefill.customerId })
            .done(function (data) {
                if (data.results && data.results[0]) {
                    cacheCustomer(data.results[0]);
                }
                updateCustomerBalanceHint();
            });
        updateCustomerBalanceHint();
    }

    function openCreateModal(prefill) {
        clearFormMessages();
        $('#receiptModalLabel').text('New Customer Receipt');
        resetReceiptForm();

        loadLookups()
            .done(function () {
                fetchNextReceiptNumber();
                applyReceiptPrefill(prefill);
                receiptModal.show();
            })
            .fail(function (xhr) {
                showFormError(getApiErrorMessage(xhr, 'Could not load customers and bank accounts for the selected company.'));
            });
    }

    function openCreateFromQuery() {
        if (!canCreate) {
            return;
        }

        var params = new URLSearchParams(window.location.search);
        if ((parseInt(params.get('edit') || '', 10) || 0) > 0) {
            return;
        }

        var customerId = parseInt(params.get('customerId') || '', 10);
        if (!customerId) {
            return;
        }

        var returnUrl = params.get('returnUrl') || '';
        if (returnUrl && isSafeReturnUrl(returnUrl)) {
            returnAfterEditUrl = returnUrl;
            openedFromReturnUrl = true;
        }

        var amount = parseFloat(params.get('amount') || '');
        openCreateModal({
            customerId: customerId,
            customerName: params.get('customerName') || '',
            amount: Number.isFinite(amount) ? amount : 0,
            invoiceNumber: params.get('invoiceNumber') || ''
        });

        if (window.history && window.history.replaceState) {
            window.history.replaceState({}, document.title, window.location.pathname);
        }
    }

    function openEditModal(id) {
        clearFormError();
        clearFormMessages();
        $('#receiptModalLabel').text('Edit Customer Receipt');

        $.when(loadLookups(), $.getJSON('/api/customer-receipts/' + id))
            .done(function (_, receiptRes) {
                var receipt = receiptRes[0];
                var noteFields = parseNotesFields(receipt.notes || '');

                $('#receipt-id').val(receipt.id);
                $('#receipt-number').val(receipt.receiptNumber);
                $('#receipt-date').val(toInputDate(receipt.receiptDate));
                $('#receipt-amount').val(receipt.amount);
                var customerLabel = [receipt.customerCode, receipt.customerName].filter(Boolean).join(' — ');
                if (window.setPaSelect2Value) {
                    window.setPaSelect2Value($('#receipt-customer-id'), receipt.customerId, customerLabel, { trigger: false });
                } else {
                    $('#receipt-customer-id').val(receipt.customerId);
                }
                $.getJSON('/api/lookup/search', { entity: 'customer', id: receipt.customerId }).done(function (data) {
                    if (data.results && data.results[0]) {
                        cacheCustomer(data.results[0]);
                    }
                    updateCustomerBalanceHint();
                });
                var paymentMethod = normalizePaymentMethodValue(receipt.paymentMethod);
                var chequeBankType = normalizeChequeBankTypeValue(receipt.chequeBankType);
                $('#payment-method').val(String(paymentMethod)).trigger('change');
                setChequeBankType(paymentMethod === 2 ? (chequeBankType || 2) : null);
                if (window.setPaSelect2Value) {
                    window.setPaSelect2Value($('#receipt-bank-id'), receipt.bankId || '', receipt.bankName || '');
                    window.setPaSelect2Value(
                        $('#same-bank-id'),
                        chequeBankType === 1 ? (receipt.bankId || '') : '',
                        receipt.bankName || ''
                    );
                } else {
                    $('#receipt-bank-id').val(receipt.bankId || '').trigger('change');
                    $('#same-bank-id').val(chequeBankType === 1 ? (receipt.bankId || '') : '').trigger('change');
                }
                if (chequeBankType === 1) {
                    $('#same-bank-cheque-number').val(receipt.chequeNumber || '');
                    $('#same-bank-cheque-date').val(toInputDate(receipt.chequeDate));
                } else {
                    $('#cheque-number').val(receipt.chequeNumber || '');
                    $('#cheque-date').val(toInputDate(receipt.chequeDate));
                    $('#cheque-drawn-bank').val(noteFields.drawnOnBank);
                }
                $('#receipt-notes').val(noteFields.userNotes);
                togglePaymentFields();
                setFormReadOnly(isReceiptLockedFromEdit(receipt));
                updateCustomerBalanceHint();
                updateAmountInWords();
                renderAttachments(receipt.attachments || receipt.Attachments || []);
                receiptModal.show();
            })
            .fail(function (xhr) {
                alert(getApiErrorMessage(xhr, 'Could not load receipt.'));
            });
    }

    function validateReceiptForm() {
        var method = parseInt($('#payment-method').val(), 10) || 1;

        if (method === 2) {
            var chequeType = getChequeBankType();
            if (!chequeType) {
                showFormError('Select Same Bank or Other Bank for cheque payments.');
                return false;
            }

            if (chequeType === 1) {
                if (!$('#same-bank-id').val()) {
                    showFormError('Select the bank account for same-bank cheques.');
                    return false;
                }
                if (!$('#same-bank-cheque-number').val().trim()) {
                    showFormError('Enter the cheque number.');
                    return false;
                }
                if (!$('#same-bank-cheque-date').val()) {
                    showFormError('Enter the cheque date.');
                    return false;
                }
            }

            if (chequeType === 2) {
                if (!$('#cheque-number').val().trim()) {
                    showFormError('Enter the cheque number in the other bank cheque details.');
                    return false;
                }
                if (!$('#cheque-date').val()) {
                    showFormError('Enter the cheque date in the other bank cheque details.');
                    return false;
                }
            }
        }

        if ((method === 1 || method === 3) && !$('#receipt-bank-id').val()) {
            showFormError(method === 1
                ? 'Select the bank where the customer deposited this cash.'
                : 'Select the bank account for bank transfer.');
            return false;
        }

        return true;
    }

    function buildPayload() {
        var method = parseInt($('#payment-method').val(), 10) || 1;
        var bankId = parseInt($('#receipt-bank-id').val(), 10) || 0;
        var sameBankId = parseInt($('#same-bank-id').val(), 10) || 0;
        var chequeType = getChequeBankType();
        var chequeNumber = null;
        var chequeDate = null;
        var notes = $('#receipt-notes').val().trim() || null;

        if (method === 2 && chequeType === 1) {
            chequeNumber = $('#same-bank-cheque-number').val().trim();
            chequeDate = $('#same-bank-cheque-date').val() || null;
        } else if (method === 2 && chequeType === 2) {
            chequeNumber = $('#cheque-number').val().trim();
            chequeDate = $('#cheque-date').val() || null;
            notes = buildNotesPayload($('#cheque-drawn-bank').val(), $('#receipt-notes').val());
        } else if (method === 3 && notes) {
            // Bank transfer: notes (ref.no) also go into Check/Ref No.
            chequeNumber = notes.length > 50 ? notes.substring(0, 50) : notes;
        }

        return {
            id: parseInt($('#receipt-id').val(), 10) || null,
            receiptNumber: $('#receipt-number').val().trim(),
            customerId: parseInt($('#receipt-customer-id').val(), 10) || 0,
            receiptDate: $('#receipt-date').val(),
            amount: parseFloat($('#receipt-amount').val()) || 0,
            paymentMethod: method,
            chequeBankType: method === 2 ? chequeType : null,
            bankId: ((method === 1 || method === 3) && bankId > 0)
                ? bankId
                : (method === 2 && chequeType === 1 && sameBankId > 0 ? sameBankId : null),
            chequeNumber: (method === 2 || method === 3) ? chequeNumber : null,
            chequeDate: method === 2 && chequeDate ? chequeDate : null,
            notes: notes
        };
    }

    function saveReceipt(e) {
        e.preventDefault();
        clearFormMessages();

        if (isSaving) {
            return;
        }

        if (!validateReceiptForm()) {
            return;
        }

        var pendingCount = getSelectedAttachmentCount();
        if (pendingCount) {
            var attachmentError = validateAttachmentSelection(pendingCount, getListedAttachmentCount());
            if (attachmentError) {
                showFormError(attachmentError);
                return;
            }
        }

        var payload = buildPayload();
        var id = payload.id;
        var method = id ? 'PUT' : 'POST';
        var url = id ? '/api/customer-receipts/' + id : '/api/customer-receipts';

        setSavingState(true);
        $.ajax({
            url: url,
            method: method,
            contentType: 'application/json',
            data: JSON.stringify(payload)
        })
            .done(function (res) {
                dataTable.ajax.reload(null, false);
                if (!id) {
                    applySavedReceiptToCustomerCache(payload);
                }
                var savedMsg = payload.paymentMethod === 2
                    ? (payload.chequeBankType === 1
                        ? (id ? 'Same-bank cheque updated and cleared.' : 'Same-bank cheque saved and cleared. Enter another receipt or close when finished.')
                        : (id
                            ? 'Other-bank cheque updated. It remains on the undeposited list until deposited via Make Deposit.'
                            : 'Other-bank cheque saved. It will appear on Banking → Make Deposit. Enter another receipt or close when finished.'))
                    : (id ? 'Receipt updated. Close when finished.' : 'Receipt saved. Enter another receipt or close when finished.');

                var savedReceipt = res.receipt || res.Receipt;
                var savedId = (savedReceipt && (savedReceipt.id || savedReceipt.Id)) || id;
                var pendingFiles = $('#receipt-attachment-upload')[0].files;

                var afterAttachments = function () {
                    if (id && openedFromReturnUrl && goBackToReturnUrl()) {
                        setSavingState(false);
                        return;
                    }

                    loadLookups().always(function () {
                        if (id) {
                            showFormSuccess(savedMsg);
                            updateCustomerBalanceHint();
                            reloadAttachments(savedId);
                            $('#receipt-attachment-upload').val('');
                        } else {
                            prepareFormForNextReceipt();
                            showFormSuccess(savedMsg);
                        }
                        setSavingState(false);
                    });
                };

                if (savedId && pendingFiles && pendingFiles.length) {
                    uploadReceiptFiles(savedId, pendingFiles)
                        .done(afterAttachments)
                        .fail(function (xhr) {
                            showFormError(getApiErrorMessage(xhr, 'Receipt saved, but document upload failed.'));
                            if (id) {
                                reloadAttachments(savedId);
                            }
                            setSavingState(false);
                        });
                } else {
                    afterAttachments();
                }
            })
            .fail(function (xhr) {
                var body = xhr.responseJSON;
                var message = body && (body.message || body.Message)
                    ? (body.message || body.Message)
                    : getApiErrorMessage(xhr, 'Could not save receipt.');
                showFormError(message);
                setSavingState(false);
            });
    }

    function deleteReceipt(id) {
        if (!confirm('Delete this customer receipt?')) {
            return;
        }

        $.ajax({
            url: '/api/customer-receipts/' + id,
            method: 'DELETE'
        })
            .done(function () {
                dataTable.ajax.reload(null, false);
            })
            .fail(function (xhr) {
                alert(getApiErrorMessage(xhr, 'Could not delete receipt.'));
            });
    }

    $(function () {
        var $perms = $('#receipt-permissions');
        canCreate = $perms.data('can-create') === true;
        canEdit = $perms.data('can-edit') === true;
        canDelete = $perms.data('can-delete') === true;

        if (!canCreate) {
            $('#btn-add-receipt').remove();
        }

        receiptModal = new bootstrap.Modal(document.getElementById('receiptModal'));

        initDefaultDateFilters();
        $('#btn-apply-filter').on('click', reloadDataTable);
        $('#filter-from, #filter-to').on('change', reloadDataTable);

        if ($.fn.select2) {
            $('#payment-method').select2({
                theme: 'bootstrap-5',
                width: '100%',
                dropdownParent: $('#receiptModal'),
                minimumResultsForSearch: 0
            });
        }

        document.getElementById('receiptModal').addEventListener('shown.bs.modal', function () {
            syncSelect2Width($('#receipt-customer-id, #receipt-bank-id, #same-bank-id, #payment-method'));
        });

        document.getElementById('receiptModal').addEventListener('hidden.bs.modal', function () {
            if (openedFromReturnUrl && goBackToReturnUrl()) {
                return;
            }
            resetReceiptForm();
            clearFormMessages();
            $('#receiptModalLabel').text('New Customer Receipt');
        });

        ensureCompanySelected()
            .done(function (company) {
                currentCompanyId = parseInt(company && (company.id || company.Id), 10) || 0;
                maxReceiptAttachments = currentCompanyId === TRADE_INVOICE_COMPANY_ID ? 2 : 10;
                updateAttachmentHint();
                hideCompanyWarning();
                if (!showsInvoiceAllocation()) {
                    hideAllocationPanel();
                }
                loadLookups().always(function () {
                    initDataTable();
                    openCreateFromQuery();
                });
            })
            .fail(function () {
                showCompanyWarning();
            });

        $('#btn-add-receipt').on('click', openCreateModal);
        $('#btn-generate-receipt-number').on('click', function () {
            fetchNextReceiptNumber();
        });

        $('#payment-method').on('change', togglePaymentFields);
        $('#receipt-amount').on('input change', function () {
            updateAmountInWords();
            scheduleInvoiceAllocation();
        });
        $('#receipt-date').on('change', scheduleInvoiceAllocation);
        $('.cheque-type-option').on('change', function () {
            var $target = $(this);
            if ($target.is(':checked')) {
                $('.cheque-type-option').not($target).prop('checked', false);
            }
            toggleChequeTypeFields();
        });
        $('#receipt-customer-id').on('change', updateCustomerBalanceHint);
        $('#receipt-form').on('submit', saveReceipt);

        $('#customer-receipts-table').on('click', '.btn-print-receipt', function () {
            var id = $(this).data('id');
            var pdfUrl = '/api/customer-receipts/' + id + '/pdf';
            if (window.PrintChoice) {
                window.PrintChoice.open({
                    title: 'Print customer receipt',
                    summary: 'Choose Print for the printer dialog, or Save as PDF to download the receipt PDF.',
                    pdfUrl: pdfUrl
                });
                return;
            }
            if (window.ReceiptShare && window.ReceiptShare.print) {
                window.ReceiptShare.print(id);
            } else {
                window.open(pdfUrl, '_blank');
            }
        });

        $('#receipt-attachment-upload').on('change', function () {
            var receiptId = parseInt($('#receipt-id').val(), 10) || 0;
            var input = this;
            if (!input.files || !input.files.length) {
                return;
            }

            var existingCount = getListedAttachmentCount();
            var selectionError = validateAttachmentSelection(input.files.length, existingCount);
            if (selectionError) {
                showFormError(selectionError);
                input.value = '';
                return;
            }

            // Create mode: files stay pending until the receipt is saved.
            if (!receiptId) {
                return;
            }

            uploadReceiptFiles(receiptId, input.files)
                .done(function () {
                    showFormSuccess('Document uploaded.');
                    reloadAttachments(receiptId);
                })
                .fail(function (xhr) {
                    showFormError(getApiErrorMessage(xhr, 'Failed to upload document.'));
                })
                .always(function () {
                    input.value = '';
                });
        });

        $('#receipt-attachments-list').on('click', '.btn-delete-receipt-attachment', function () {
            var attachmentId = $(this).data('id');
            var receiptId = parseInt($('#receipt-id').val(), 10) || 0;
            if (!confirm('Delete this document?')) {
                return;
            }

            $.ajax({
                url: '/api/customer-receipts/attachments/' + attachmentId,
                method: 'DELETE'
            })
                .done(function () {
                    showFormSuccess('Document deleted.');
                    reloadAttachments(receiptId);
                })
                .fail(function (xhr) {
                    showFormError(getApiErrorMessage(xhr, 'Failed to delete document.'));
                });
        });

        $('#customer-receipts-table').on('click', '.btn-share-receipt', function () {
            if (window.ReceiptShare) {
                window.ReceiptShare.open($(this).data('id'));
            }
        });

        $('#customer-receipts-table').on('click', '.btn-edit-receipt', function () {
            openEditModal($(this).data('id'));
        });

        $('#customer-receipts-table').on('click', '.btn-delete-receipt', function () {
            deleteReceipt($(this).data('id'));
        });

        $('#customer-receipts-table').on('click', '.btn-approve-clearance', function () {
            approveClearance($(this).data('id'));
        });

        $('#customer-receipts-table').on('click', '.btn-mark-returned', function () {
            markChequeReturned($(this).data('id'));
        });

        var params = new URLSearchParams(window.location.search);
        var editId = parseInt(params.get('edit') || '', 10);
        var returnUrl = params.get('returnUrl') || '';
        if (returnUrl && isSafeReturnUrl(returnUrl)) {
            returnAfterEditUrl = returnUrl;
        }
        if (editId > 0) {
            if (returnAfterEditUrl) {
                openedFromReturnUrl = true;
            }
            openEditModal(editId);
            if (window.history && window.history.replaceState) {
                var cleanUrl = window.location.pathname + window.location.hash;
                window.history.replaceState({}, document.title, cleanUrl);
            }
        }
    });

    function markChequeReturned(id) {
        var reason = prompt('Reason for return / market not clear (optional):');
        if (reason === null) {
            return;
        }

        if (!confirm('Mark this cheque as returned? A reverse GL entry will be posted and customer balance restored.')) {
            return;
        }

        $.ajax({
            url: '/api/customer-receipts/' + id + '/mark-returned',
            method: 'POST',
            contentType: 'application/json',
            data: JSON.stringify({ reason: reason.trim() || null })
        })
            .done(function () {
                dataTable.ajax.reload(null, false);
            })
            .fail(function (xhr) {
                alert(getApiErrorMessage(xhr, 'Could not mark cheque as returned.'));
            });
    }

    function approveClearance(id) {
        if (!confirm('Bank has cleared this cheque? Customer balance and bank account will be updated.')) {
            return;
        }

        $.ajax({
            url: '/api/customer-receipts/' + id + '/approve-clearance',
            method: 'POST',
            contentType: 'application/json',
            data: JSON.stringify({})
        })
            .done(function () {
                dataTable.ajax.reload(null, false);
            })
            .fail(function (xhr) {
                alert(getApiErrorMessage(xhr, 'Could not approve cheque clearance.'));
            });
    }
})();
