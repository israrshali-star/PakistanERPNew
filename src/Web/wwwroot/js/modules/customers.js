(function () {
    'use strict';

    var customerModal = null;
    var dataTable = null;
    var canCreate = false;
    var canEdit = false;
    var canDelete = false;
    var currentCompanyId = 0;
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
            columns: [
                { data: 'buyerId', render: function (d) { return '<code>' + escapeHtml(d) + '</code>'; } },
                { data: 'buyerName' },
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
            ],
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
                    if (wasWhatsAppSent(whatsAppDigits(mobile))) {
                        return;
                    }
                    listed++;
                    $people.append($('<option></option>').val(id).attr('data-mobile', mobile).text(name + ' — ' + mobile));
                });
                var text = sector + ' customers. Select people, click Add, then send through WhatsApp Web.';
                if (skipped) {
                    text += ' ' + skipped + ' active customer(s) have no usable mobile and are not listed.';
                }
                $('#sector-whatsapp-summary').text(text);
                if (!listed) {
                    text += ' People already sent a message are not listed.';
                }
                $('#btn-send-sector-whatsapp').prop('disabled', listed === 0);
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
        try {
            return JSON.parse(localStorage.getItem('paerp-whatsapp-sent') || '{}');
        } catch (e) {
            return {};
        }
    }

    function wasWhatsAppSent(digits) {
        return !!sentWhatsAppNumbers()[digits];
    }

    function markWhatsAppSent(digits) {
        var sent = sentWhatsAppNumbers();
        sent[digits] = true;
        localStorage.setItem('paerp-whatsapp-sent', JSON.stringify(sent));
    }

    function openWhatsAppPerson(people, personIndex, message) {
        var person = people[personIndex];
        if (wasWhatsAppSent(person.digits)) {
            hideSentPerson(person);
            showSectorWhatsAppAlert('success', 'A message has already been sent to ' + person.name + '.');
            renderWebLinks(people, personIndex, message);
            return;
        }

        markWhatsAppSent(person.digits);
        hideSentPerson(person);
        var url = 'https://web.whatsapp.com/send?phone=' + person.digits + '&text=' + encodeURIComponent(message);
        window.open(url, 'whatsapp-web-send');
        showSectorWhatsAppAlert('success', 'WhatsApp Web opened for ' + person.name + ' (' + (personIndex + 1) + ' of ' + people.length + ').');
        renderWebLinks(people, personIndex, message);
    }

    function hideSentPerson(person) {
        $('#sector-whatsapp-people option').filter(function () {
            return whatsAppDigits($(this).attr('data-mobile')) === person.digits;
        }).remove();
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
        var $selected = $('#sector-whatsapp-people option:selected');
        if (!$selected.length) {
            showSectorWhatsAppAlert('danger', 'Select the people, then click Add.');
            return;
        }
        $selected.each(function () {
            var id = $(this).val();
            var mobile = $(this).attr('data-mobile') || '';
            var name = ($(this).text() || '').split(' — ')[0];
            whatsappAdded[id] = { id: id, name: name, mobile: mobile, digits: whatsAppDigits(mobile) };
        });
        renderAddedPeople();
        showSectorWhatsAppAlert('success', Object.keys(whatsappAdded).length + ' people added. Write the message, then Send opens WhatsApp Web.');
    }

    function sendSectorWhatsApp() {
        var message = $('#sector-whatsapp-message').val().trim();
        var people = Object.keys(whatsappAdded).map(function (id) { return whatsappAdded[id]; })
            .filter(function (person) { return person.digits; });
        if (!people.length) {
            showSectorWhatsAppAlert('danger', 'Select people and click Add.');
            return;
        }
        if (!message) {
            showSectorWhatsAppAlert('danger', 'Enter the WhatsApp message.');
            return;
        }

        openWhatsAppPerson(people, 0, message);
    }

    function renderWebLinks(people, currentIndex, message) {
        var $box = $('#sector-whatsapp-links');
        $box.empty();
        if (people.length > 1) {
            var nextIndex = currentIndex + 1;
            if (nextIndex < people.length) {
                $box.append(
                    $('<button type="button" class="btn btn-sm btn-outline-success mb-2"></button>')
                        .text('Next person')
                        .on('click', function () {
                            openWhatsAppPerson(people, nextIndex, message);
                        })
                );
            }
            $box.append($('<div class="small text-muted"></div>').text('WhatsApp Web opens one chat at a time. Use Next person for the rest.'));
        }
        $box.removeClass('d-none');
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
                    initDataTable();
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
        $(document).on('click', '#btn-whatsapp-add-people', addSelectedPeople);
        $('#btn-whatsapp-people-all').on('click', function () {
            $('#sector-whatsapp-people option').prop('selected', true);
        });
        $('#btn-whatsapp-people-clear').on('click', function () {
            $('#sector-whatsapp-people option').prop('selected', false);
        });

        $('#customers-table').on('click', '.btn-edit-customer', function () {
            openEditModal($(this).data('id'));
        });

        $('#customers-table').on('click', '.btn-delete-customer', function () {
            deleteCustomer($(this).data('id'));
        });
    });
})();
