(function () {
    'use strict';

    var customerModal = null;
    var dataTable = null;
    var canCreate = false;
    var canEdit = false;
    var canDelete = false;
    var currentCompanyId = 0;
    var whatsappSentCache = {};
    var buyerNameUrduSuggest = null;
    var HYPHENATED_TAX_ID_COMPANY_IDS = [2, 4, 5, 6, 7];

    function escapeHtml(text) {
        return $('<div>').text(text ?? '').html();
    }

    function showFormError(message) {
        $('#customer-form-error').removeClass('d-none').text(message);
    }

    function clearFormError() {
        $('#customer-form-error').addClass('d-none').text('');
    }

    function getApiErrorMessage(xhr, fallback) {
        var body = xhr && xhr.responseJSON;
        if (!body) {
            return fallback;
        }

        return body.message || body.Message || body.title || body.detail || fallback;
    }

    // API returns enums as strings (JsonStringEnumConverter); selects use numeric values.
    function normalizeInvoiceTypeValue(value) {
        if (value === null || value === undefined || value === '') {
            return 1;
        }

        var asNumber = parseInt(value, 10);
        if (!isNaN(asNumber) && asNumber > 0) {
            return asNumber;
        }

        var name = String(value).replace(/\s+/g, '').toLowerCase();
        if (name === 'salesinvoice' || name === 'saleinvoice') {
            return 1;
        }
        if (name === 'debitnote') {
            return 2;
        }
        if (name === 'creditnote') {
            return 3;
        }

        return 1;
    }

    function normalizeCustomerTypeValue(value) {
        if (value === null || value === undefined || value === '') {
            return 1;
        }

        var asNumber = parseInt(value, 10);
        if (!isNaN(asNumber) && asNumber > 0) {
            return asNumber;
        }

        var name = String(value).replace(/\s+/g, '').toLowerCase();
        if (name === 'unregistered') {
            return 2;
        }

        return 1;
    }

    function usesHyphenatedTaxIds() {
        return HYPHENATED_TAX_ID_COMPANY_IDS.indexOf(currentCompanyId) !== -1;
    }

    function digitsOnly(value) {
        return String(value || '').replace(/\D/g, '');
    }

    function formatCnicValue(value) {
        var digits = digitsOnly(value).slice(0, 13);
        if (!digits) {
            return '';
        }
        if (digits.length <= 5) {
            return digits;
        }
        if (digits.length <= 12) {
            return digits.slice(0, 5) + '-' + digits.slice(5);
        }
        return digits.slice(0, 5) + '-' + digits.slice(5, 12) + '-' + digits.slice(12);
    }

    function formatNtnValue(value) {
        var raw = String(value || '').trim().toUpperCase().replace(/\s+/g, '').replace(/\.-/g, '-');
        if (!raw) {
            return '';
        }

        if (/^\d{7}-\d$/.test(raw) || /^[A-Z]\d{6,7}-\d$/.test(raw)) {
            return raw;
        }

        if (/^[A-Z]/.test(raw)) {
            var letter = raw.charAt(0);
            var letterDigits = raw.slice(1).replace(/\D/g, '').slice(0, 8);
            if (letterDigits.length <= 6) {
                return letter + letterDigits;
            }
            if (letterDigits.length === 7) {
                return letter + letterDigits.slice(0, 6) + '-' + letterDigits.slice(6);
            }
            return letter + letterDigits.slice(0, 7) + '-' + letterDigits.slice(7);
        }

        var digits = digitsOnly(raw).slice(0, 8);
        if (digits.length <= 7) {
            return digits;
        }
        return digits.slice(0, 7) + '-' + digits.slice(7);
    }

    function applyTaxIdFormatsToForm() {
        if (!usesHyphenatedTaxIds()) {
            return;
        }

        $('#ntn').val(formatNtnValue($('#ntn').val()));
        $('#cnic').val(formatCnicValue($('#cnic').val()));
    }

    function isTradeCustomerCompany() {
        return currentCompanyId === 3;
    }

    function applyCompanyCustomerFields() {
        var trade = isTradeCustomerCompany();
        $('#buyer-name-label').text(trade ? 'Business Name' : 'Buyer Name');
        $('#buyer-name-wrap')
            .toggleClass('col-md-5', trade)
            .toggleClass('col-md-4', !trade);
        $('#buyer-name-urdu-wrap').toggleClass('d-none', trade);
        $('#customer-sector-wrap').toggleClass('d-none', !trade);
        $('#customer-sector-tools').toggleClass('d-none', !trade);
        $('#mobile-required-mark, #mobile-format-hint').toggleClass('d-none', !trade);
        $('#mobile').attr('placeholder', trade ? '+92 000 0000000' : '');
        $('#mobile').prop('required', trade);
        $('#customers-table thead th').eq(1).text(trade ? 'Business Name' : 'Name');
        if (trade && !$('#customers-table thead th.whatsapp-tick-col').length) {
            $('#customers-table thead th').eq(1).after('<th class="whatsapp-tick-col text-center">WhatsApp</th>');
        }
    }

    function formatPakistanMobile(value) {
        var digits = String(value || '').replace(/\D/g, '');
        if (digits.indexOf('92') === 0 && digits.length > 10) {
            digits = digits.slice(2);
        }
        if (digits.indexOf('0') === 0) {
            digits = digits.slice(1);
        }
        digits = digits.slice(0, 10);
        if (!digits) {
            return '';
        }
        if (digits.length <= 3) {
            return '+92 ' + digits;
        }
        return '+92 ' + digits.slice(0, 3) + ' ' + digits.slice(3);
    }

    function isCompletePakistanMobile(value) {
        return /^\+92 \d{3} \d{7}$/.test(value || '');
    }

    function syncTaxIdFormatHints() {
        var enabled = usesHyphenatedTaxIds();
        $('#ntn-format-hint, #cnic-format-hint').toggleClass('d-none', !enabled);
        $('#ntn').attr('placeholder', enabled ? '#######-#' : '');
        $('#cnic').attr('placeholder', enabled ? '#####-#######-#' : '');
    }

    function getSelectIntValue(selector) {
        var raw = $(selector).val();
        if (Array.isArray(raw)) {
            raw = raw[0];
        }
        return parseInt(raw, 10) || 0;
    }

    function selectDefaultScenario() {
        var $scenario = $('#scenario-id');
        var firstValue = $scenario.find('option:not([value=""])').first().val();

        if (firstValue) {
            $scenario.val(firstValue).trigger('change');
        }
    }

    function resetCustomerForm() {
        $('#customer-id').val('');
        $('#buyer-id').val('');
        $('#buyer-name').val('');
        $('#buyer-name-urdu').val('');
        $('#customer-sector').val('');
        $('#customer-type').val('1');
        $('#invoice-type').val('1');
        $('#opening-balance').val('0');
        $('#further-tax-rate').val('');
        $('#ntn, #cnic, #strn, #phone, #mobile, #email, #address').val('');
        $('#customer-active').prop('checked', true);
        $('#mobile').prop('required', isTradeCustomerCompany());
        $('#mobile-required-mark').toggleClass('d-none', !isTradeCustomerCompany());
        $('#province-id').val('').trigger('change');
        selectDefaultScenario();
        if (buyerNameUrduSuggest) {
            buyerNameUrduSuggest.markPristine();
        }
    }

    function showCompanyWarning(message) {
        $('#customer-company-warning')
            .removeClass('d-none')
            .text(message || 'Select a company from the top navbar to manage customers.');
    }

    function hideCompanyWarning() {
        $('#customer-company-warning').addClass('d-none').text('');
    }

    function ensureCompanySelected() {
        return $.getJSON('/api/company/current');
    }

    function loadLookups() {
        return $.when(
            $.getJSON('/api/lookup/provinces'),
            $.getJSON('/api/lookup/scenario-types')
        ).then(function (provincesRes, scenariosRes) {
            var provinces = provincesRes[0];
            var scenarios = scenariosRes[0];

            var $province = $('#province-id');
            $province.find('option:not(:first)').remove();
            provinces.forEach(function (p) {
                $province.append($('<option></option>').val(p.id).text(p.name));
            });

            var $scenario = $('#scenario-id');
            $scenario.empty();
            scenarios.forEach(function (s) {
                $scenario.append(
                    $('<option></option>').val(s.id).text(s.code + ' — ' + (s.description || ''))
                );
            });

            if (scenarios.length === 0) {
                $scenario.append('<option value="">No scenarios found</option>');
            } else if (!$('#customer-id').val()) {
                selectDefaultScenario();
            }

            if ($.fn.select2) {
                $('#province-id, #scenario-id').select2({ theme: 'bootstrap-5', width: '100%', dropdownParent: $('#customerModal') });
            }
        })
            .fail(function () {
                showFormError('Failed to load provinces or FBR scenarios.');
            });
    }

    function customerTableColumns() {
        var columns = [
            { data: 'buyerId', render: function (d) { return '<code>' + escapeHtml(d) + '</code>'; } },
            {
                data: 'buyerName',
                render: function (d, type, row) {
                    var name = escapeHtml(d);
                    if (type !== 'display' || !isTradeCustomerCompany()) {
                        return type === 'display' ? name : d;
                    }
                    var digits = whatsAppDigits(row.mobile || row.phone);
                    if (digits && wasWhatsAppSent(digits)) {
                        return '<span class="whatsapp-sent-name"><i class="fa-solid fa-xmark me-1 whatsapp-sent-cross" aria-hidden="true"></i>' + name + '</span>';
                    }
                    return name;
                }
            }
        ];

        if (isTradeCustomerCompany()) {
            columns.push({
                data: null,
                orderable: false,
                className: 'text-center whatsapp-tick-col',
                render: function (d, type, row) {
                    var digits = whatsAppDigits(row.mobile || row.phone);
                    if (digits && wasWhatsAppSent(digits)) {
                        return '<span class="whatsapp-sent-cross" title="WhatsApp message already sent"><i class="fa-solid fa-xmark" aria-hidden="true"></i></span>';
                    }
                    return '<span class="text-muted">—</span>';
                }
            });
        }

        columns.push(
            { data: 'customerType' },
            { data: 'provinceName', defaultContent: '—' },
            { data: 'ntn', defaultContent: '—' },
            { data: 'phone', defaultContent: '—' },
            {
                data: 'openingBalance',
                className: 'text-end text-currency',
                render: function (d) { return formatCurrency(d); }
            },
            {
                data: 'balance',
                className: 'text-end text-currency fw-semibold',
                render: function (d) { return formatCurrency(d); }
            },
            {
                data: 'isActive',
                render: function (d) {
                    return d
                        ? '<span class="badge bg-success">Active</span>'
                        : '<span class="badge bg-secondary">Inactive</span>';
                }
            },
            {
                data: 'id',
                orderable: false,
                className: 'text-end',
                render: function (id) {
                    var actions =
                        '<a href="/Customers/Ledger/' + id + '" class="btn btn-link btn-sm p-0 me-1" title="Ledger"><i class="fa-solid fa-book"></i></a>' +
                        '<a href="/Customers/Statement/' + id + '" class="btn btn-link btn-sm p-0 me-1" title="Statement"><i class="fa-solid fa-file-lines"></i></a>';

                    if (canEdit) {
                        actions += '<button type="button" class="btn btn-link btn-sm p-0 me-1 btn-edit-customer" data-id="' + id + '" title="Edit"><i class="fa-solid fa-pen"></i></button>';
                    }
                    if (canDelete) {
                        actions += '<button type="button" class="btn btn-link btn-sm p-0 text-danger btn-delete-customer" data-id="' + id + '" title="Delete"><i class="fa-solid fa-trash"></i></button>';
                    }

                    return actions;
                }
            }
        );

        return columns;
    }

    function initDataTable() {
        if (dataTable) {
            return;
        }

        dataTable = $('#customers-table').DataTable({
            processing: true,
            serverSide: true,
            ajax: {
                url: '/api/customers/datatable',
                type: 'GET',
                data: function (d) {
                    if (isTradeCustomerCompany()) {
                        d.sector = $('#filter-sector').val() || '';
                    }
                },
                error: function (xhr) {
                    alert(getApiErrorMessage(xhr, 'Failed to load customers. Select a company from the top navbar and refresh.'));
                }
            },
            columns: customerTableColumns(),
            order: [[1, 'asc']],
            pageLength: 25,
            language: { emptyTable: 'No customers found.' }
        });
    }

    function openCreateModal() {
        clearFormError();
        $('#customerModalLabel').text('New Customer');
        resetCustomerForm();
        generateBuyerId();
        customerModal.show();
    }

    function openEditModal(id) {
        clearFormError();
        $.getJSON('/api/customers/' + id)
            .done(function (c) {
                $('#customerModalLabel').text('Edit Customer');
                $('#customer-id').val(c.id);
                $('#buyer-id').val(c.buyerId);
                $('#buyer-name').val(c.buyerName);
                $('#buyer-name-urdu').val(c.buyerNameUrdu || '');
                $('#customer-sector').val(c.sector || c.Sector || '');
                $('#customer-type').val(String(normalizeCustomerTypeValue(c.customerType)));
                $('#invoice-type').val(String(normalizeInvoiceTypeValue(c.invoiceType)));
                $('#scenario-id').val(c.scenarioId).trigger('change');
                $('#province-id').val(c.provinceId || '').trigger('change');
                $('#opening-balance').val(c.openingBalance);
                $('#further-tax-rate').val(c.furtherTaxRate != null ? c.furtherTaxRate : '');
                $('#ntn').val(c.ntn || '');
                $('#cnic').val(c.cnic || '');
                applyTaxIdFormatsToForm();
                $('#strn').val(c.strn || '');
                $('#phone').val(c.phone || '');
                $('#mobile').val(isTradeCustomerCompany()
                    ? (formatPakistanMobile(c.mobile || '') || c.mobile || '')
                    : (c.mobile || ''));
                $('#email').val(c.email || '');
                $('#address').val(c.address || '');
                $('#customer-active').prop('checked', c.isActive);
                $('#mobile').prop('required', false);
                $('#mobile-required-mark').addClass('d-none');
                if (buyerNameUrduSuggest) {
                    buyerNameUrduSuggest.markTouchedIfFilled();
                }
                customerModal.show();
            })
            .fail(function () {
                alert('Failed to load customer.');
            });
    }

    function generateBuyerId() {
        return $.getJSON('/api/customers/next-buyer-id')
            .done(function (result) {
                $('#buyer-id').val(result.buyerId);
            })
            .fail(function (xhr) {
                showFormError(getApiErrorMessage(xhr, 'Could not generate buyer ID. Select a company from the top navbar.'));
            });
    }

    function saveCustomer(e) {
        e.preventDefault();
        clearFormError();

        var id = $('#customer-id').val();
        var provinceVal = $('#province-id').val();
        var scenarioId = getSelectIntValue('#scenario-id');

        if (!scenarioId) {
            showFormError('Please select an FBR scenario.');
            return;
        }

        if (!$('#buyer-id').val().trim() || !$('#buyer-name').val().trim()) {
            showFormError(isTradeCustomerCompany()
                ? 'Buyer ID and business name are required.'
                : 'Buyer ID and name are required.');
            return;
        }

        if (isTradeCustomerCompany()) {
            var formattedMobile = formatPakistanMobile($('#mobile').val());
            var creating = !$('#customer-id').val();
            if ((creating || $('#mobile').val().trim()) && !isCompletePakistanMobile(formattedMobile)) {
                showFormError(creating
                    ? 'Mobile is required in the format +92 000 0000000.'
                    : 'Enter the mobile number as +92 000 0000000.');
                return;
            }
            $('#mobile').val(formattedMobile);
        }

        var payload = {
            id: id ? parseInt(id, 10) : null,
            buyerId: $('#buyer-id').val().trim(),
            buyerName: $('#buyer-name').val().trim(),
            buyerNameUrdu: isTradeCustomerCompany() ? null : ($('#buyer-name-urdu').val().trim() || null),
            sector: isTradeCustomerCompany() ? ($('#customer-sector').val() || null) : null,
            openingBalance: parseFloat($('#opening-balance').val()) || 0,
            address: $('#address').val().trim() || null,
            provinceId: provinceVal ? parseInt(provinceVal, 10) : null,
            scenarioId: scenarioId,
            phone: $('#phone').val().trim() || null,
            mobile: $('#mobile').val().trim() || null,
            email: $('#email').val().trim() || null,
            ntn: (usesHyphenatedTaxIds() ? formatNtnValue($('#ntn').val()) : $('#ntn').val().trim()) || null,
            cnic: (usesHyphenatedTaxIds() ? formatCnicValue($('#cnic').val()) : $('#cnic').val().trim()) || null,
            strn: $('#strn').val().trim() || null,
            customerType: normalizeCustomerTypeValue($('#customer-type').val()),
            invoiceType: normalizeInvoiceTypeValue($('#invoice-type').val()),
            furtherTaxRate: $('#further-tax-rate').val() === '' ? null : parseFloat($('#further-tax-rate').val()),
            isActive: $('#customer-active').is(':checked')
        };

        var request = id
            ? $.ajax({
                url: '/api/customers/' + id,
                method: 'PUT',
                contentType: 'application/json',
                data: JSON.stringify(payload)
            })
            : $.ajax({
                url: '/api/customers',
                method: 'POST',
                contentType: 'application/json',
                data: JSON.stringify(payload)
            });

        var $saveBtn = $('#btn-save-customer');
        $saveBtn.prop('disabled', true);

        request
            .done(function () {
                customerModal.hide();
                if (dataTable) {
                    dataTable.ajax.reload(null, false);
                } else {
                    window.location.reload();
                }
            })
            .fail(function (xhr) {
                showFormError(getApiErrorMessage(xhr, 'Failed to save customer.'));
            })
            .always(function () {
                $saveBtn.prop('disabled', false);
            });
    }

    var sectorWhatsAppModal = null;
    var whatsappAdded = {};

    function sectorWhatsAppModalInstance() {
        if (!sectorWhatsAppModal) {
            sectorWhatsAppModal = new bootstrap.Modal(document.getElementById('sectorWhatsAppModal'));
        }
        return sectorWhatsAppModal;
    }

    function showSectorWhatsAppAlert(type, message) {
        $('#sector-whatsapp-error, #sector-whatsapp-success').addClass('d-none').text('');
        if (!message) {
            return;
        }
        var $target = type === 'success' ? $('#sector-whatsapp-success') : $('#sector-whatsapp-error');
        $target.removeClass('d-none').text(message);
    }

    function ensureWhatsAppAddUi() {
        if (!$('#btn-whatsapp-add-people').length) {
            $('#btn-whatsapp-people-all').before(
                '<button type="button" class="btn btn-sm btn-outline-success me-2" id="btn-whatsapp-add-people">Add</button>'
            );
        }
        if (!$('#whatsapp-added-people').length) {
            $('#btn-whatsapp-people-clear').parent().after(
                '<div class="form-label">Sending to</div><div id="whatsapp-added-people" class="border rounded p-2 small mb-3" style="max-height:140px;overflow:auto;">No people added yet.</div>'
            );
        }
    }

    function openSectorWhatsApp() {
        var sector = $('#filter-sector').val() || '';
        if (!sector) {
            alert('Select one sector first. Each sector uses its own group, such as Elastic Customers.');
            return;
        }
        ensureWhatsAppAddUi();
        renderAddedPeople();

        showSectorWhatsAppAlert(null, null);
        $('#sector-whatsapp-links').addClass('d-none').empty();
        $.getJSON('/api/customers/whatsapp-audience', { sector: sector })
            .done(function (info) {
                var people = info.people || info.People || [];
                var skipped = info.skippedCount || info.SkippedCount || 0;
                var $people = $('#sector-whatsapp-people');
                var listed = 0;
                $people.empty();
                people.forEach(function (person) {
                    var id = person.id || person.Id;
                    var name = person.buyerName || person.BuyerName || 'Customer';
                    var mobile = person.mobile || person.Mobile || '';
                    var sent = wasWhatsAppSent(whatsAppDigits(mobile));
                    var $row = $('<label class="d-flex align-items-center gap-2 mb-1 whatsapp-person-row"></label>').attr('data-mobile', mobile);
                    var $check = $('<input type="checkbox" class="form-check-input whatsapp-person-check mt-0" />')
                        .val(id)
                        .attr('data-mobile', mobile)
                        .attr('data-name', name);
                    if (sent) {
                        $row.addClass('whatsapp-sent-name');
                        $row.append($('<span class="whatsapp-sent-cross" title="Already sent"></span>').html('<i class="fa-solid fa-xmark" aria-hidden="true"></i>'));
                    } else {
                        listed++;
                        $row.append($check);
                    }
                    $row.append($('<span></span>').text(name + ' — ' + mobile + (sent ? ' — Already sent' : '')));
                    $people.append($row);
                });
                var text = sector + ' customers. On this computer, run the WhatsApp helper, connect your phone, tick the remaining people, click Add, then Send. Messages go one by one from this computer in any browser. On another computer, download and run the helper there. A red cross means the message was already sent.';
                if (skipped) {
                    text += ' ' + skipped + ' active customer(s) have no usable mobile and are not listed.';
                }
                $('#sector-whatsapp-summary').text(text);
                $('#btn-send-sector-whatsapp').prop('disabled', listed === 0);
                refreshWhatsAppConnection();
                if (window.whatsAppConnectionTimer) {
                    window.clearInterval(window.whatsAppConnectionTimer);
                }
                window.whatsAppConnectionTimer = window.setInterval(refreshWhatsAppConnection, 5000);
                sectorWhatsAppModalInstance().show();
            })
            .fail(function (xhr) {
                alert(getApiErrorMessage(xhr, 'Could not load customers for WhatsApp.'));
            });
    }

    function whatsAppDigits(mobile) {
        var digits = String(mobile || '').replace(/\D/g, '');
        if (digits.charAt(0) === '0' && digits.length === 11) {
            digits = '92' + digits.substring(1);
        }
        return digits;
    }

    function sentWhatsAppNumbers() {
        var sent = {};
        Object.keys(whatsappSentCache).forEach(function (digits) {
            sent[digits] = true;
        });
        try {
            var local = JSON.parse(localStorage.getItem('paerp-whatsapp-sent') || '{}');
            Object.keys(local).forEach(function (digits) {
                if (local[digits]) {
                    sent[digits] = true;
                }
            });
        } catch (e) {
            return sent;
        }
        return sent;
    }

    function rememberWhatsAppSent(digits) {
        if (!digits) {
            return;
        }
        whatsappSentCache[digits] = true;
        var sent = sentWhatsAppNumbers();
        sent[digits] = true;
        localStorage.setItem('paerp-whatsapp-sent', JSON.stringify(sent));
    }

    function loadWhatsAppSentNumbers() {
        return $.getJSON('/api/customers/whatsapp-sent')
            .done(function (info) {
                var numbers = info.numbers || info.Numbers || [];
                numbers.forEach(function (digits) {
                    rememberWhatsAppSent(String(digits));
                });
                var localNumbers = Object.keys(sentWhatsAppNumbers());
                if (localNumbers.length) {
                    $.ajax({
                        url: '/api/customers/whatsapp-sent',
                        method: 'POST',
                        contentType: 'application/json',
                        data: JSON.stringify({ numbers: localNumbers })
                    });
                }
            });
    }

    function wasWhatsAppSent(digits) {
        return !!sentWhatsAppNumbers()[digits];
    }

    function markWhatsAppSent(digits) {
        rememberWhatsAppSent(digits);
        $.ajax({
            url: '/api/customers/whatsapp-sent',
            method: 'POST',
            contentType: 'application/json',
            data: JSON.stringify({ numbers: [digits] })
        });
        if (dataTable) {
            dataTable.ajax.reload(null, false);
        }
    }

    function hideSentPerson(person) {
        $('#sector-whatsapp-people .whatsapp-person-row').filter(function () {
            var mobile = $(this).find('.whatsapp-person-check').attr('data-mobile') || $(this).attr('data-mobile') || '';
            return whatsAppDigits(mobile) === person.digits;
        }).each(function () {
            var $row = $(this);
            var $label = $row.find('span').last();
            var label = $label.text() || '';
            if (label.indexOf(' — Already sent') < 0) {
                $label.text(label + ' — Already sent');
            }
            $row.find('.whatsapp-person-check').remove();
            if (!$row.find('.whatsapp-sent-cross').length) {
                $row.prepend($('<span class="whatsapp-sent-cross" title="Already sent"></span>').html('<i class="fa-solid fa-xmark" aria-hidden="true"></i>'));
            }
            $row.addClass('whatsapp-sent-name').attr('data-mobile', person.mobile || '');
        });
        Object.keys(whatsappAdded).forEach(function (id) {
            if (whatsappAdded[id].digits === person.digits) {
                delete whatsappAdded[id];
            }
        });
        renderAddedPeople();
    }

    function renderAddedPeople() {
        var $box = $('#whatsapp-added-people');
        var people = Object.keys(whatsappAdded).map(function (id) { return whatsappAdded[id]; });
        $box.empty();
        if (!people.length) {
            $box.text('No people added yet.');
            return;
        }
        people.forEach(function (person) {
            var $row = $('<div class="d-flex justify-content-between align-items-center gap-2"></div>');
            $row.append($('<span></span>').text(person.name + ' — ' + person.mobile));
            $row.append(
                $('<button type="button" class="btn btn-link btn-sm p-0"></button>')
                    .text('Remove')
                    .on('click', function () {
                        delete whatsappAdded[person.id];
                        renderAddedPeople();
                    })
            );
            $box.append($row);
        });
    }

    function addSelectedPeople() {
        var $selected = $('#sector-whatsapp-people .whatsapp-person-check:checked').filter(function () {
            return !$(this).prop('disabled');
        });
        if (!$selected.length) {
            showSectorWhatsAppAlert('danger', 'Tick the people, then click Add.');
            return;
        }
        $selected.each(function () {
            var mobile = $(this).attr('data-mobile') || '';
            var digits = whatsAppDigits(mobile);
            if ($(this).prop('disabled') || wasWhatsAppSent(digits)) {
                return;
            }
            var id = $(this).val();
            var name = $(this).attr('data-name') || 'Customer';
            whatsappAdded[id] = { id: id, name: name, mobile: mobile, digits: digits };
        });
        renderAddedPeople();
        showSectorWhatsAppAlert('success', Object.keys(whatsappAdded).length + ' people added. Write the message, then Send.');
    }

    function whatsAppHelperUrl(path) {
        return 'http://127.0.0.1:17865' + path;
    }

    function helperRequest(path, options) {
        options = options || {};
        var timeout = options.timeout || 12000;
        var controller = window.AbortController ? new AbortController() : null;
        var timer = window.setTimeout(function () {
            if (controller) {
                controller.abort();
            }
        }, timeout);
        var request = {
            method: options.method || 'GET',
            mode: 'cors',
            targetAddressSpace: 'loopback',
            signal: controller ? controller.signal : undefined
        };
        if (options.body) {
            request.headers = { 'Content-Type': 'application/json' };
            request.body = JSON.stringify(options.body);
        }
        return $.Deferred(function (deferred) {
            fetch(whatsAppHelperUrl(path), request)
                .then(function (response) {
                    return response.json().then(function (data) {
                        if (!response.ok) {
                            deferred.reject({ responseJSON: data });
                            return;
                        }
                        deferred.resolve(data);
                    });
                })
                .catch(function () {
                    deferred.reject({ responseJSON: { message: 'Start the WhatsApp helper on this computer, connect your phone, then send again.' } });
                })
                .then(function () {
                    window.clearTimeout(timer);
                });
        }).promise();
    }

    function showWhatsAppConnection(ready, message) {
        $('#sector-whatsapp-connection')
            .toggleClass('text-success', ready)
            .toggleClass('text-danger', !ready)
            .text(message);
    }

    var whatsAppHelperMode = 'local';

    function erpPageIsLocal() {
        var host = window.location.hostname;
        return host === 'localhost' || host === '127.0.0.1' || host === '[::1]';
    }

    function remoteHelperMessage() {
        return 'Run Start WhatsApp helper on this computer, connect your phone, then try again.';
    }

    function readLocalWhatsAppConnection(timeout) {
        return helperRequest('/connection', { timeout: timeout || 30000 });
    }

    function readRelayWhatsAppConnection() {
        return $.getJSON('/api/customers/whatsapp-relay-connection').then(function (info) {
            if (info && (info.helperSeen === true || info.HelperSeen === true)) {
                whatsAppHelperMode = 'relay';
                return info;
            }
            return $.Deferred().reject({
                message: (info && (info.message || info.Message)) || remoteHelperMessage()
            }).promise();
        }, function () {
            return $.Deferred().reject({ message: remoteHelperMessage() }).promise();
        });
    }

    function postWhatsAppJob(text, numbers) {
        if (whatsAppHelperMode === 'relay') {
            return $.ajax({
                url: '/api/customers/whatsapp-relay-send',
                method: 'POST',
                contentType: 'application/json',
                data: JSON.stringify({ message: text, numbers: numbers })
            });
        }
        return helperRequest('/send', {
            method: 'POST',
            timeout: 20000,
            body: { message: text, numbers: numbers }
        });
    }

    function readWhatsAppSendStatus() {
        if (whatsAppHelperMode === 'relay') {
            return $.getJSON('/api/customers/whatsapp-relay-status');
        }
        return helperRequest('/status', { timeout: 4000 });
    }

    function applyWhatsAppConnection(info) {
        var ready = info.ready === true || info.Ready === true;
        var message = info.message || info.Message || (ready ? 'WhatsApp is connected on this computer.' : 'Connect your phone to WhatsApp Web on this computer.');
        showWhatsAppConnection(ready, message);
        return info;
    }

    function ensureLocalWhatsAppHelper() {
        return readRelayWhatsAppConnection().then(null, function (relayError) {
            if (!erpPageIsLocal()) {
                return readLocalWhatsAppConnection(4000).then(function (info) {
                    whatsAppHelperMode = 'local';
                    return info;
                }, function () {
                    return $.Deferred().reject(relayError || { message: remoteHelperMessage() }).promise();
                });
            }
            return readLocalWhatsAppConnection().then(function (info) {
                whatsAppHelperMode = 'local';
                return info;
            }, function () {
                return $.post('/api/customers/whatsapp-helper-start').then(function (start) {
                    if (!(start.started || start.Started)) {
                        return $.Deferred().reject(start).promise();
                    }
                    return readLocalWhatsAppConnection();
                });
            });
        });
    }

    var whatsAppConnectionBusy = false;
    var whatsAppConnectionKnown = false;

    function refreshWhatsAppConnection() {
        if (whatsAppConnectionBusy) {
            return;
        }
        whatsAppConnectionBusy = true;
        if (!whatsAppConnectionKnown) {
            $('#sector-whatsapp-connection').text('Checking WhatsApp connection...');
        }
        ensureLocalWhatsAppHelper()
            .done(function (info) {
                whatsAppConnectionKnown = true;
                applyWhatsAppConnection(info);
            })
            .fail(function (start) {
                if (!whatsAppConnectionKnown) {
                    var message = (start && (start.message || start.Message)) || 'Start the WhatsApp helper on this computer, then connect your phone.';
                    showWhatsAppConnection(false, message);
                }
            })
            .always(function () {
                whatsAppConnectionBusy = false;
            });
    }

    function sendSectorWhatsApp() {
        var message = $('#sector-whatsapp-message').val().trim();
        var people = Object.keys(whatsappAdded).map(function (id) { return whatsappAdded[id]; })
            .filter(function (person) { return person.digits && !wasWhatsAppSent(person.digits); });
        if (!people.length) {
            showSectorWhatsAppAlert('danger', 'Tick the remaining people, then click Add.');
            return;
        }
        if (!message) {
            showSectorWhatsAppAlert('danger', 'Enter the WhatsApp message.');
            return;
        }

        var $send = $('#btn-send-sector-whatsapp');
        $send.prop('disabled', true);
        $('#sector-whatsapp-links').addClass('d-none').empty();
        ensureLocalWhatsAppHelper()
            .fail(function (start) {
                $send.prop('disabled', false);
                var helperMessage = (start && (start.message || start.Message)) || 'Start the WhatsApp helper on this computer, connect your phone, then send again.';
                showSectorWhatsAppAlert('danger', helperMessage);
            })
            .done(function (info) {
                if (!(info && (info.ready === true || info.Ready === true))) {
                    $send.prop('disabled', false);
                    applyWhatsAppConnection(info || {});
                    showSectorWhatsAppAlert('danger', (info && (info.message || info.Message)) || 'WhatsApp is not ready yet. Wait until the chat list opens, then send again.');
                    return;
                }
                $.ajax({
                    url: '/api/customers/whatsapp-send',
                    method: 'POST',
                    contentType: 'application/json',
                    data: JSON.stringify({
                        sector: $('#filter-sector').val() || '',
                        message: message,
                        customerIds: people.map(function (person) { return parseInt(person.id, 10); })
                    })
                })
                    .done(function (result) {
                        var numbers = result.numbers || result.Numbers || [];
                        var text = result.messageText || result.MessageText || message;
                        postWhatsAppJob(text, numbers)
                            .done(function (started) {
                                showSectorWhatsAppAlert('success', (started && (started.message || started.Message)) || 'Sending one by one through WhatsApp on this computer.');
                                pollWhatsAppSend(people);
                            })
                            .fail(function (xhr) {
                                $send.prop('disabled', false);
                                var helperMessage = xhr && xhr.responseJSON && (xhr.responseJSON.message || xhr.responseJSON.Message);
                                showSectorWhatsAppAlert('danger', helperMessage || 'Start the WhatsApp helper on this computer, connect your phone, then send again.');
                            });
                    })
                    .fail(function (xhr) {
                        $send.prop('disabled', false);
                        showSectorWhatsAppAlert('danger', getApiErrorMessage(xhr, 'Could not start WhatsApp sending.'));
                    });
            });
    }

    function pollWhatsAppSend(people) {
        readWhatsAppSendStatus()
            .done(function (status) {
                var state = status.state || status.State || '';
                var sentNumbers = status.sentNumbers || status.SentNumbers || [];
                sentNumbers.forEach(function (digits) {
                    var person = people.filter(function (item) { return item.digits === String(digits); })[0];
                    if (person && !wasWhatsAppSent(person.digits)) {
                        rememberWhatsAppSent(person.digits);
                        hideSentPerson(person);
                    }
                });
                if (sentNumbers.length && dataTable) {
                    dataTable.ajax.reload(null, false);
                }

                if (state === 'starting' || state === 'sending' || state === 'connected') {
                    var sent = status.sent || status.Sent || 0;
                    var total = status.total || status.Total || people.length;
                    var skipped = status.skipped || status.Skipped || 0;
                    var progress = 'Sending one by one. Sent ' + sent + ' of ' + total + '.';
                    if (skipped) {
                        progress += ' Skipped ' + skipped + ' not on WhatsApp.';
                    }
                    showSectorWhatsAppAlert('success', progress);
                    window.setTimeout(function () { pollWhatsAppSend(people); }, 1500);
                    return;
                }

                $('#btn-send-sector-whatsapp').prop('disabled', false);
                if (state === 'done') {
                    showSectorWhatsAppAlert('success', status.message || status.Message || 'Messages sent one by one.');
                    return;
                }
                showSectorWhatsAppAlert('danger', status.message || status.Message || 'WhatsApp sending stopped.');
            })
            .fail(function (xhr) {
                $('#btn-send-sector-whatsapp').prop('disabled', false);
                showSectorWhatsAppAlert('danger', getApiErrorMessage(xhr, 'Could not read WhatsApp send status.'));
            });
    }

    function deleteCustomer(id) {
        if (!confirm('Delete this customer?')) {
            return;
        }

        $.ajax({ url: '/api/customers/' + id, method: 'DELETE' })
            .done(function () {
                dataTable.ajax.reload(null, false);
            })
            .fail(function (xhr) {
                alert(getApiErrorMessage(xhr, 'Failed to delete customer.'));
            });
    }

    $(function () {
        var $perms = $('#customer-permissions');
        canCreate = $perms.attr('data-can-create') === 'true';
        canEdit = $perms.attr('data-can-edit') === 'true';
        canDelete = $perms.attr('data-can-delete') === 'true';

        customerModal = new bootstrap.Modal(document.getElementById('customerModal'));

        if (window.UrduSuggest) {
            buyerNameUrduSuggest = window.UrduSuggest.bindAutoFill({
                englishSelector: '#buyer-name',
                urduSelector: '#buyer-name-urdu',
                getCompanyId: function () { return currentCompanyId; }
            });
        }

        loadLookups().always(function () {
            ensureCompanySelected()
                .done(function (company) {
                    currentCompanyId = parseInt(company && (company.id || company.Id), 10) || 0;
                    applyCompanyCustomerFields();
                    syncTaxIdFormatHints();
                    hideCompanyWarning();
                    loadWhatsAppSentNumbers().always(function () {
                        initDataTable();
                    });
                })
                .fail(function () {
                    showCompanyWarning();
                });
        });

        $('#ntn, #cnic').on('blur', function () {
            applyTaxIdFormatsToForm();
        });

        var $addBtn = $('#btn-add-customer');
        if ($addBtn.length) {
            $addBtn.on('click', function () {
                ensureCompanySelected()
                    .done(openCreateModal)
                    .fail(function () {
                        showCompanyWarning('Select a company from the top navbar before adding a customer.');
                    });
            });
        }
        $('#btn-generate-buyer-id').on('click', generateBuyerId);
        $('#customer-form').on('submit', saveCustomer);
        $('#mobile').on('blur', function () {
            if (!isTradeCustomerCompany()) {
                return;
            }
            var formatted = formatPakistanMobile($(this).val());
            if (formatted) {
                $(this).val(formatted);
            }
        });
        $('#filter-sector').on('change', function () {
            if (dataTable) {
                dataTable.ajax.reload();
            }
        });
        $('#btn-whatsapp-sector').on('click', openSectorWhatsApp);
        $('#btn-send-sector-whatsapp').on('click', sendSectorWhatsApp);
        $('#btn-whatsapp-helper').attr('href', '/api/customers/whatsapp-helper');
        $('#btn-whatsapp-helper').on('click', function () {
            showSectorWhatsAppAlert('success', 'Run the downloaded helper on this computer, connect your phone to WhatsApp, then click Send. Keep that helper window running.');
            window.setTimeout(refreshWhatsAppConnection, 4000);
        });
        $('#btn-whatsapp-connect-web').on('click', function () {
            window.open('https://web.whatsapp.com/', 'whatsapp-web');
            showSectorWhatsAppAlert('success', 'Connect WhatsApp Web, then click Send.');
            window.setTimeout(refreshWhatsAppConnection, 1500);
        });
        $('#btn-whatsapp-connect-app').on('click', function () {
            window.location.href = 'whatsapp:';
            showSectorWhatsAppAlert('success', 'Open the WhatsApp app and keep it connected, then click Send.');
            window.setTimeout(refreshWhatsAppConnection, 1500);
        });
        $(document).on('click', '#btn-whatsapp-add-people', addSelectedPeople);
        $('#btn-whatsapp-people-all').on('click', function () {
            $('#sector-whatsapp-people .whatsapp-person-check').each(function () {
                if (!$(this).prop('disabled')) {
                    $(this).prop('checked', true);
                }
            });
        });
        $('#btn-whatsapp-people-clear').on('click', function () {
            $('#sector-whatsapp-people .whatsapp-person-check').each(function () {
                if (!$(this).prop('disabled')) {
                    $(this).prop('checked', false);
                }
            });
        });

        $('#customers-table').on('click', '.btn-edit-customer', function () {
            openEditModal($(this).data('id'));
        });

        $('#customers-table').on('click', '.btn-delete-customer', function () {
            deleteCustomer($(this).data('id'));
        });
    });
})();
