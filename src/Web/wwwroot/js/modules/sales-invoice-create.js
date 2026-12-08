(function () {
    'use strict';

    var customers = [];
    var items = [];
    var scenarios = [];
    var taxRates = { registered: 18, unregistered: 22, defaultFurther: 4 };
    var SN002_CODE = 'SN002';
    var TRADE_INVOICE_COMPANY_ID = 3;
    var supportsBillLevelTaxSplit = false;
    var currentCompanyId = 0;
    /** Pounds per kilogram — multiply a per-lb rate to get a per-kg rate. */
    var LB_TO_KG_FACTOR = 2.2046;
    var furtherTaxAmountManual = false;
    var suppressScenarioTaxReset = false;
    var lineCounter = 0;
    var pendingAttachments = [];
    var MAX_ATTACHMENT_BYTES = 10 * 1024 * 1024;
    var MAX_ATTACHMENT_COUNT = 10;
    var ALLOWED_ATTACHMENT_EXT = ['.jpg', '.jpeg', '.png', '.pdf'];
    var CREDIT_NOTE_TYPE = 3;
    var suppressCustomerDefaults = false;
    var lastAppliedCustomerId = null;
    var shippingAddressUrduSuggest = null;

    function lineOptions() {
        return {
            mode: 'sales',
            getTaxRate: getScenarioTaxRate,
            defaultTaxRate: getScenarioTaxRate(),
            validateQty: true,
            isStockCheckRequired: isStockCheckRequired,
            onRecalc: recalcTotals,
            onApplied: function ($row, detail) {
                var rate = detail && (parseInt(detail.itemType, 10) === 2
                    || String(detail.itemCode || '').toUpperCase() === 'ITEM-0002')
                    ? 0
                    : getScenarioTaxRate();
                $row.find('.line-tax').val(rate.toFixed(2));
            }
        };
    }

    function showError(message) {
        $('#invoice-form-error').removeClass('d-none').text(message);
    }

    function showStockAlert(message) {
        showError(message);
        if (message) {
            window.alert(message);
        }
    }

    function isStockCheckRequired() {
        return (parseInt($('#invoice-type').val(), 10) || 1) !== CREDIT_NOTE_TYPE;
    }

    function clearError() {
        $('#invoice-form-error').addClass('d-none').text('');
    }

    function getApiErrorMessage(xhr, fallback) {
        var body = xhr && xhr.responseJSON;
        if (!body) {
            return fallback;
        }
        var message = body.message || body.Message || body.title || body.detail || fallback;
        if (typeof message === 'string' && message.indexOf('DbSet<') >= 0) {
            return 'A database query failed. Restart the app and try again, or contact support.';
        }
        return message;
    }

    function ensureCompanySelected() {
        return $.getJSON('/api/company/current');
    }

    function showCompanyWarning(message) {
        $('#invoice-company-warning')
            .removeClass('d-none')
            .text(message || 'Select a company from the top navbar before creating an invoice.');
    }

    function getSelectedScenarioCode() {
        var scenarioId = parseInt($('#scenario-id').val(), 10);
        if (!scenarioId) {
            return '';
        }

        var scenario = scenarios.find(function (s) {
            return parseInt(s.id || s.Id, 10) === scenarioId;
        });
        return scenario ? String(scenario.code || scenario.Code || '').toUpperCase() : '';
    }

    function getScenarioTaxRate() {
        return getSelectedScenarioCode() === SN002_CODE
            ? taxRates.unregistered
            : taxRates.registered;
    }

    function isUnregisteredScenario() {
        return getSelectedScenarioCode() === SN002_CODE;
    }

    function usesBillLevelTaxSplit() {
        return supportsBillLevelTaxSplit && isUnregisteredScenario();
    }

    function getDefaultFurtherTaxRate() {
        return taxRates.defaultFurther != null
            ? taxRates.defaultFurther
            : Math.max(0, taxRates.unregistered - taxRates.registered);
    }

    function getFurtherTaxRateInput() {
        var rate = parseFloat($('#further-tax-rate').val());
        return isNaN(rate) ? getDefaultFurtherTaxRate() : Math.max(0, rate);
    }

    function initFurtherTaxFields(forceDefaultRate) {
        if (!$('#further-tax-rate').length) {
            return;
        }

        if (forceDefaultRate || !$('#further-tax-rate').val()) {
            $('#further-tax-rate').val(getDefaultFurtherTaxRate().toFixed(2));
        }
        if (!furtherTaxAmountManual && (!$('#further-tax-amount').val() || forceDefaultRate)) {
            $('#further-tax-amount').val('0.00');
        }
    }

    function resolveCompanyId(company) {
        var fromApi = parseInt(company && (company.id || company.Id), 10);
        if (fromApi > 0) {
            return fromApi;
        }

        var fromForm = parseInt($('#sales-invoice-form').data('company-id'), 10);
        return fromForm > 0 ? fromForm : 0;
    }

    function initPageCompanyContext(company) {
        var $form = $('#sales-invoice-form');
        TRADE_INVOICE_COMPANY_ID = parseInt($form.data('trade-invoice-company-id'), 10) || 3;
        currentCompanyId = resolveCompanyId(company);
        if (!supportsBillLevelTaxSplit && currentCompanyId === TRADE_INVOICE_COMPANY_ID) {
            supportsBillLevelTaxSplit = true;
        }
        updatePriceColumnForCompany();
        toggleShippingAddressUrdu();
    }

    function toggleShippingAddressUrdu() {
        $('#shipping-address-urdu-wrap').toggleClass('d-none', !isTradeInvoiceCompany());
    }

    function isTradeInvoiceCompany() {
        return currentCompanyId === TRADE_INVOICE_COMPANY_ID;
    }

    function updatePriceColumnForCompany() {
        if (isTradeInvoiceCompany()) {
            $('#invoice-price-header').html(
                'Price <span class="text-muted fw-normal small" title="Use lb→kg to convert a pound rate">(/kg)</span>'
            );
        } else {
            $('#invoice-price-header').text('Price');
        }
    }

    function buildPriceCellHtml(priceValue) {
        var value = priceValue != null ? priceValue : 0;
        var input =
            '<input type="number" class="form-control form-control-xs text-end line-price" min="0" step="0.01" value="' +
            value + '" required />';
        if (!isTradeInvoiceCompany()) {
            return '<td class="col-rate">' + input + '</td>';
        }

        return '<td class="col-rate">' +
            '<div class="input-group input-group-sm">' +
            input +
            '<button type="button" class="btn btn-outline-secondary btn-convert-lb-kg px-1" ' +
            'title="Convert pound rate to kg (× ' + LB_TO_KG_FACTOR + ')">lb→kg</button>' +
            '</div>' +
            '</td>';
    }

    function convertLinePriceLbToKg($row) {
        var $price = $row.find('.line-price');
        var price = parseFloat($price.val());
        if (!Number.isFinite(price) || price <= 0) {
            return;
        }

        var converted = Math.round(price * LB_TO_KG_FACTOR * 100) / 100;
        $price.val(converted.toFixed(2));
        recalcTotals();
    }

    function updateTaxSummaryVisibility() {
        var split = usesBillLevelTaxSplit();
        $('.tax-line-col').toggleClass('d-none', split);
        $('#total-tax-row').toggleClass('d-none', split);
        $('#total-st-tax-row, #total-ft-tax-row').toggleClass('d-none', !split);

        var registeredRate = taxRates.registered;
        $('#total-st-tax-label').text('Sales Tax (' + registeredRate.toFixed(0) + '%)');
        $('#total-ft-tax-label').text('Further Tax');
        if (split) {
            initFurtherTaxFields(false);
        }
    }

    function recalcTotals() {
        var subtotal = 0;
        var tax = 0;
        var taxableGoods = 0;
        var split = usesBillLevelTaxSplit();
        var registeredRate = taxRates.registered;
        var furtherRate = getFurtherTaxRateInput();

        $('#invoice-lines-body tr').each(function () {
            var $row = $(this);
            var qty = parseFloat($row.find('.line-qty').val()) || 0;
            var price = parseFloat($row.find('.line-price').val()) || 0;
            var isTaxable = $row.data('is-taxable') !== false;
            var taxRate = parseFloat($row.find('.line-tax').val());

            var lineSub = Math.round(qty * price * 100) / 100;
            var taxable = Math.max(0, lineSub);
            var lineTax = 0;

            if (!isTaxable) {
                taxRate = 0;
                $row.find('.line-tax').val('0.00');
            } else if (split) {
                taxRate = getScenarioTaxRate();
                $row.find('.line-tax').val(taxRate.toFixed(2));
                taxableGoods += taxable;
            } else {
                if (isNaN(taxRate)) {
                    taxRate = getScenarioTaxRate();
                    $row.find('.line-tax').val(taxRate.toFixed(2));
                }
                lineTax = Math.round(taxable * taxRate / 100 * 100) / 100;
                tax += lineTax;
            }

            var lineTotal = split && isTaxable
                ? taxable
                : Math.round((taxable + lineTax) * 100) / 100;

            $row.find('.line-total').text(formatCurrency(lineTotal));

            subtotal += lineSub;
        });

        var salesTax = 0;
        var furtherTax = 0;
        if (split) {
            salesTax = Math.round(taxableGoods * registeredRate / 100 * 100) / 100;
            furtherTax = Math.round((parseFloat($('#further-tax-amount').val()) || 0) * 100) / 100;
            tax = salesTax + furtherTax;
            $('#total-st-tax').text(formatCurrency(salesTax));
        } else {
            $('#total-tax').text(formatCurrency(tax));
        }

        $('#total-subtotal').text(formatCurrency(subtotal));
        $('#total-net').text(formatCurrency(subtotal + tax));
    }

    function addLine(prefill) {
        lineCounter += 1;
        var rowId = 'line-' + lineCounter;
        var lotOptions = window.LotStackLine.buildLotOptions(prefill && prefill.lotNo);
        var $row = $(
            '<tr data-line-id="' + rowId + '">' +
            '<td class="line-lot-cell"><select class="form-select form-select-sm line-lot" required>' + lotOptions + '</select></td>' +
            '<td><input type="hidden" class="line-item-id" />' +
            '<input type="text" class="form-control form-control-xs line-item-name" readonly placeholder="Lot" /></td>' +
            '<td class="col-desc"><input type="text" class="form-control form-control-xs line-desc" maxlength="500" /></td>' +
            '<td class="col-stack"><input type="text" class="form-control form-control-xs line-stack" maxlength="50" />' +
            '<div class="line-stock-hint small mt-1"></div></td>' +
            '<td class="col-ctn"><input type="number" class="form-control form-control-xs text-end line-cartons" min="0" step="0.01" value="' + ((prefill && prefill.cartons) || 0) + '" /></td>' +
            '<td class="col-carton-desc"><input type="text" class="form-control form-control-xs line-carton-desc" maxlength="50" placeholder="Carton desc" /></td>' +
            '<td class="col-qty"><input type="number" class="form-control form-control-xs text-end line-qty" min="0.01" step="0.01" value="' + ((prefill && prefill.qty) || 1) + '" required /></td>' +
            '<td class="text-muted line-unit">—</td>' +
            buildPriceCellHtml(0) +
            '<td class="tax-line-col col-tax"><input type="number" class="form-control form-control-xs text-end line-tax" min="0" step="0.01" value="' + getScenarioTaxRate().toFixed(2) + '" /></td>' +
            '<td class="text-end text-currency line-total">0.00</td>' +
            '<td class="text-end"><button type="button" class="btn btn-link btn-sm text-danger p-0 btn-remove-line" title="Remove"><i class="fa-solid fa-xmark"></i></button></td>' +
            '</tr>'
        );

        $('#invoice-lines-body').append($row);

        var $lotSelect = $row.find('.line-lot');
        window.LotStackLine.initLotSelect($lotSelect, $('#sales-invoice-form'));

        var lotSelectValue = prefill && (prefill.lotNo || prefill.lotValue);
        if (lotSelectValue) {
            $lotSelect.val(lotSelectValue);
            if (!prefill.skipLotTrigger) {
                $lotSelect.trigger('change');
            }
            if (prefill.price != null) {
                $row.find('.line-price').val(prefill.price);
            }
            if (prefill.tax != null) {
                $row.find('.line-tax').val(prefill.tax);
            }
        }

        updateTaxSummaryVisibility();
        recalcTotals();
    }

    function refreshAllStockHints() {
        $('#invoice-lines-body tr').each(function () {
            window.LotStackLine.updateStackHint($(this), lineOptions());
        });
    }

    function onScenarioChange() {
        var rate = getScenarioTaxRate();
        if (!suppressScenarioTaxReset) {
            furtherTaxAmountManual = false;
            initFurtherTaxFields(true);
        }
        $('#invoice-lines-body tr').each(function () {
            var $row = $(this);
            if ($row.data('is-taxable') !== false) {
                $row.find('.line-tax').val(rate.toFixed(2));
            }
        });
        updateTaxSummaryVisibility();
        recalcTotals();
    }

    function pickCustomerField(customer, camelKey, pascalKey) {
        if (!customer) {
            return '';
        }

        var camelValue = customer[camelKey];
        if (camelValue !== undefined && camelValue !== null && camelValue !== '') {
            return camelValue;
        }

        var pascalValue = customer[pascalKey];
        if (pascalValue !== undefined && pascalValue !== null && pascalValue !== '') {
            return pascalValue;
        }

        return '';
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

    function updateBuyerDetails(customer) {
        if (!customer) {
            $('#buyer-address').val('');
            if (!$('#shipping-address').data('userEdited')) {
                $('#shipping-address').val('');
                $('#shipping-address-urdu').val('');
                if (shippingAddressUrduSuggest) {
                    shippingAddressUrduSuggest.markPristine();
                }
            }
            $('#province-id').val('');
            $('#buyer-ntn').val('');
            $('#buyer-cnic').val('');
            return;
        }

        $('#buyer-address').val(pickCustomerField(customer, 'address', 'Address'));
        if (!$('#shipping-address').data('userEdited')) {
            $('#shipping-address').val(pickCustomerField(customer, 'address', 'Address'));
            if (shippingAddressUrduSuggest) {
                shippingAddressUrduSuggest.markPristine();
                shippingAddressUrduSuggest.suggest();
            }
        }
        $('#province-id').val(pickCustomerField(customer, 'provinceId', 'ProvinceId'));
        $('#buyer-ntn').val(pickCustomerField(customer, 'ntn', 'NTN'));
        $('#buyer-cnic').val(pickCustomerField(customer, 'cnic', 'CNIC'));
    }

    function cacheCustomer(item) {
        if (!item || item.id == null || item.id === '') {
            return;
        }

        var id = parseInt(item.id, 10);
        if (!id) {
            return;
        }

        var existing = customers.find(function (c) { return c.id === id; }) || {};
        var mapped = {
            id: id,
            buyerId: pickCustomerField(item, 'buyerId', 'BuyerId') || existing.buyerId,
            buyerName: pickCustomerField(item, 'buyerName', 'BuyerName') || existing.buyerName,
            scenarioId: pickCustomerField(item, 'scenarioId', 'ScenarioId') || existing.scenarioId,
            provinceId: pickCustomerField(item, 'provinceId', 'ProvinceId') || existing.provinceId,
            address: pickCustomerField(item, 'address', 'Address') || existing.address,
            ntn: pickCustomerField(item, 'ntn', 'NTN') || existing.ntn,
            cnic: pickCustomerField(item, 'cnic', 'CNIC') || existing.cnic,
            invoiceType: pickCustomerField(item, 'invoiceType', 'InvoiceType') || existing.invoiceType,
            furtherTaxRate: (function () {
                var rate = pickCustomerField(item, 'furtherTaxRate', 'FurtherTaxRate');
                return rate !== '' && rate != null ? rate : existing.furtherTaxRate;
            })()
        };
        var index = customers.findIndex(function (c) { return c.id === id; });
        if (index >= 0) {
            customers[index] = mapped;
        } else {
            customers.push(mapped);
        }
    }

    function customerHasSavedDetails(customer) {
        if (!customer) {
            return false;
        }

        return (customer.scenarioId != null && customer.scenarioId !== '')
            || !!customer.address
            || !!customer.ntn
            || !!customer.cnic
            || (customer.invoiceType != null && customer.invoiceType !== '')
            || customer.furtherTaxRate != null
            || (customer.provinceId != null && customer.provinceId !== '');
    }

    function resolveSelectedCustomerItem() {
        var $el = $('#customer-id');
        if (!$el.data('select2')) {
            return null;
        }

        var selected = $el.select2('data');
        return selected && selected[0] ? selected[0] : null;
    }

    function applyCustomerDefaults(customer) {
        if (!customer) {
            updateBuyerDetails(null);
            return;
        }

        var scenarioId = pickCustomerField(customer, 'scenarioId', 'ScenarioId');
        if (scenarioId !== '' && scenarioId != null) {
            $('#scenario-id').val(String(scenarioId)).trigger('change');
        }
        updateBuyerDetails(customer);
        if (usesBillLevelTaxSplit()) {
            var customerFurther = pickCustomerField(customer, 'furtherTaxRate', 'FurtherTaxRate');
            furtherTaxAmountManual = false;
            if (customerFurther !== '' && customerFurther != null) {
                $('#further-tax-rate').val(parseFloat(customerFurther).toFixed(2));
            } else {
                $('#further-tax-rate').val(getDefaultFurtherTaxRate().toFixed(2));
            }
            recalcTotals();
        }
        $('#invoice-type').val(String(normalizeInvoiceTypeValue(
            pickCustomerField(customer, 'invoiceType', 'InvoiceType')
        )));
    }

    function fetchAndApplyCustomer(customerId) {
        $.getJSON('/api/lookup/search', { entity: 'customer', id: customerId }).done(function (data) {
            if (parseInt($('#customer-id').val(), 10) !== customerId) {
                return;
            }
            if (data.results && data.results[0]) {
                cacheCustomer(data.results[0]);
                if (!suppressCustomerDefaults) {
                    applyCustomerDefaults(customers.find(function (c) { return c.id === customerId; }));
                }
            }
        });
    }

    function onCustomerChange() {
        var customerId = parseInt($('#customer-id').val(), 10);
        if (!customerId) {
            lastAppliedCustomerId = null;
            updateBuyerDetails(null);
            return;
        }

        if (suppressCustomerDefaults) {
            lastAppliedCustomerId = customerId;
            return;
        }

        if (customerId !== lastAppliedCustomerId) {
            $('#shipping-address').data('userEdited', false);
            if (shippingAddressUrduSuggest) {
                shippingAddressUrduSuggest.markPristine();
            }
            lastAppliedCustomerId = customerId;
        }

        var customer = customers.find(function (c) { return c.id === customerId; });
        if (!customerHasSavedDetails(customer)) {
            var selected = resolveSelectedCustomerItem();
            if (selected) {
                cacheCustomer(selected);
                customer = customers.find(function (c) { return c.id === customerId; });
            }
        }

        if (customerHasSavedDetails(customer)) {
            applyCustomerDefaults(customer);
            return;
        }

        fetchAndApplyCustomer(customerId);
    }

    function getEditId() {
        var raw = $('#sales-invoice-form').data('edit-id');
        var id = parseInt(raw, 10);
        return id > 0 ? id : null;
    }

    function formatIsoDateForPicker(isoDate) {
        var dt = new Date(isoDate);
        if (Number.isNaN(dt.getTime())) {
            return '';
        }
        return String(dt.getDate()).padStart(2, '0') + '/' +
            String(dt.getMonth() + 1).padStart(2, '0') + '/' +
            dt.getFullYear();
    }

    function isCopyMode() {
        return $('#sales-invoice-form').data('copy-mode') === true
            || $('#sales-invoice-form').data('copy-mode') === 'true';
    }

    function getCopyFromInvoiceId() {
        var raw = $('#sales-invoice-form').data('copy-from-id');
        var id = parseInt(raw, 10);
        return Number.isFinite(id) && id > 0 ? id : null;
    }

    function loadInvoiceData() {
        var $data = $('#invoice-edit-data');
        if (!$data.length) {
            return;
        }

        var invoice = JSON.parse($data.text());
        suppressScenarioTaxReset = true;
        suppressCustomerDefaults = true;
        if (!isCopyMode()) {
            $('#invoice-number').val(invoice.invoiceNumber || invoice.InvoiceNumber);
        }
        $('#invoice-date').val(formatIsoDateForPicker(invoice.invoiceDate || invoice.InvoiceDate));
        var customerId = invoice.customerId || invoice.CustomerId;
        var customerLabel = [invoice.customerCode || invoice.CustomerCode, invoice.customerName || invoice.CustomerName]
            .filter(Boolean).join(' — ');
        if (window.setPaSelect2Value) {
            window.setPaSelect2Value($('#customer-id'), customerId, customerLabel, { trigger: false });
        } else {
            $('#customer-id').val(String(customerId));
        }
        $.getJSON('/api/lookup/search', { entity: 'customer', id: customerId }).done(function (data) {
            if (data.results && data.results[0]) {
                cacheCustomer(data.results[0]);
            }
        });
        // Restore this invoice's type/scenario instead of applying customer defaults.
        $('#invoice-type').val(String(normalizeInvoiceTypeValue(
            invoice.invoiceType != null ? invoice.invoiceType : invoice.InvoiceType
        )));
        if (invoice.scenarioId || invoice.ScenarioId) {
            $('#scenario-id').val(String(invoice.scenarioId || invoice.ScenarioId)).trigger('change');
        }
        if (invoice.buyerAddress || invoice.BuyerAddress) {
            $('#buyer-address').val(invoice.buyerAddress || invoice.BuyerAddress);
        }
        if (invoice.shippingAddress || invoice.ShippingAddress) {
            $('#shipping-address').val(invoice.shippingAddress || invoice.ShippingAddress);
            $('#shipping-address').data('userEdited', true);
        }
        $('#shipping-address-urdu').val(invoice.shippingAddressUrdu || invoice.ShippingAddressUrdu || '');
        if (shippingAddressUrduSuggest) {
            shippingAddressUrduSuggest.markTouchedIfFilled();
        }
        if (invoice.buyerNTN || invoice.BuyerNTN) {
            $('#buyer-ntn').val(invoice.buyerNTN || invoice.BuyerNTN);
        }
        if (invoice.buyerCNIC || invoice.BuyerCNIC) {
            $('#buyer-cnic').val(invoice.buyerCNIC || invoice.BuyerCNIC);
        }
        if (invoice.furtherTax != null || invoice.FurtherTax != null) {
            var ftAmount = invoice.furtherTax != null ? invoice.furtherTax : invoice.FurtherTax;
            $('#further-tax-amount').val(Number(ftAmount).toFixed(2));
            furtherTaxAmountManual = Number(ftAmount) > 0;
        }

        $('#invoice-lines-body').empty();
        (invoice.lines || invoice.Lines || []).forEach(function (line) {
            var itemCode = line.itemCode || line.ItemCode || '';
            var lotNo = line.lotNo || line.LotNo || '';
            var lotValue = itemCode
                ? window.LotStackLine.buildLotSelectValue(itemCode, lotNo)
                : lotNo;
            addLine({
                lotNo: lotValue,
                qty: line.quantity != null ? line.quantity : line.Quantity,
                cartons: line.cartons != null ? line.cartons : line.Cartons,
                price: line.price != null ? line.price : line.Price,
                tax: line.taxRate != null ? line.taxRate : line.TaxRate,
                stackNo: line.stackNo || line.StackNo,
                description: line.productDescription || line.ProductDescription,
                cartonDescription: line.cartonDescription || line.CartonDescription,
                skipLotTrigger: true
            });
            var $row = $('#invoice-lines-body tr').last();
            if (line.stackNo || line.StackNo) {
                $row.find('.line-stack').val(line.stackNo || line.StackNo);
            }
            if (line.productDescription || line.ProductDescription) {
                $row.find('.line-desc').val(line.productDescription || line.ProductDescription);
            }
            if (line.cartonDescription || line.CartonDescription) {
                $row.find('.line-carton-desc').val(line.cartonDescription || line.CartonDescription);
            }
            if (line.price != null || line.Price != null) {
                $row.find('.line-price').val(line.price != null ? line.price : line.Price);
            }
            if (line.taxRate != null || line.TaxRate != null) {
                $row.find('.line-tax').val(line.taxRate != null ? line.taxRate : line.TaxRate);
            }
            if (line.quantity != null || line.Quantity != null) {
                $row.find('.line-qty').val(line.quantity != null ? line.quantity : line.Quantity);
            }
            if (line.cartons != null || line.Cartons != null) {
                $row.find('.line-cartons').val(line.cartons != null ? line.cartons : line.Cartons);
            }
            if (!lotNo && itemCode) {
                $row.data('requires-stock', false);
                $row.data('is-taxable', false);
            }
            window.LotStackLine.onLotChange($row, $.extend({}, lineOptions(), { preserveLineFields: true }));
        });
        suppressScenarioTaxReset = false;
        suppressCustomerDefaults = false;
        lastAppliedCustomerId = parseInt($('#customer-id').val(), 10) || null;
        updateTaxSummaryVisibility();
        recalcTotals();
    }

    function loadEditInvoice() {
        loadInvoiceData();
    }

    function loadLookups() {
        var editId = getEditId();
        var numberRequest = editId
            ? $.Deferred().resolve([{ invoiceNumber: '' }]).promise()
            : $.getJSON('/api/sales-invoices/next-invoice-number');

        return $.when(
            numberRequest,
            $.getJSON('/api/sales-invoices/tax-rates'),
            $.getJSON('/api/lookup/scenario-types')
        ).then(function (numberRes, taxRatesRes, scenariosRes) {
            if (!editId) {
                $('#invoice-number').val(numberRes[0].invoiceNumber || numberRes[0].InvoiceNumber);
            }
            scenarios = scenariosRes[0] || [];
            if (taxRatesRes[0]) {
                taxRates.registered = taxRatesRes[0].registeredSalesTaxRate != null
                    ? taxRatesRes[0].registeredSalesTaxRate
                    : (taxRatesRes[0].RegisteredSalesTaxRate || 18);
                taxRates.unregistered = taxRatesRes[0].unregisteredSalesTaxRate != null
                    ? taxRatesRes[0].unregisteredSalesTaxRate
                    : (taxRatesRes[0].UnregisteredSalesTaxRate || 22);
                taxRates.defaultFurther = taxRatesRes[0].defaultFurtherTaxRate != null
                    ? taxRatesRes[0].defaultFurtherTaxRate
                    : (taxRatesRes[0].DefaultFurtherTaxRate != null
                        ? taxRatesRes[0].DefaultFurtherTaxRate
                        : Math.max(0, taxRates.unregistered - taxRates.registered));
                supportsBillLevelTaxSplit = taxRatesRes[0].supportsBillLevelTaxSplit === true
                    || taxRatesRes[0].SupportsBillLevelTaxSplit === true;
            }

            var $scenario = $('#scenario-id');
            $scenario.empty();
            scenarios.forEach(function (s) {
                $scenario.append($('<option></option>')
                    .val(s.id || s.Id)
                    .text((s.code || s.Code) + ' — ' + (s.description || s.Description || '')));
            });

            if (window.initPaAjaxSelect2) {
                window.initPaAjaxSelect2($('#customer-id'), {
                    entity: 'customer',
                    placeholder: 'Type to search customer',
                    onSelect: function (item) {
                        cacheCustomer(item);
                        onCustomerChange();
                    }
                });
            }

            $.getJSON('/api/lookup/search', { entity: 'item', q: '', limit: 1 }).done(function (data) {
                if (!data.results || data.results.length === 0) {
                    $('#no-items-hint').removeClass('d-none');
                } else {
                    $('#no-items-hint').addClass('d-none');
                }
            });

            if ($.fn.select2) {
                $('#scenario-id').select2({
                    theme: 'bootstrap-5',
                    width: '100%',
                    minimumResultsForSearch: 0
                });
            }

            if (editId) {
                loadEditInvoice();
            } else if (isCopyMode()) {
                loadInvoiceData();
            } else if ($('#invoice-lines-body tr').length === 0) {
                addLine({
                    qty: 1,
                    cartons: 0,
                    tax: getScenarioTaxRate()
                });
            }

            updateTaxSummaryVisibility();
            recalcTotals();
        });
    }

    function formatFileSize(bytes) {
        if (bytes < 1024) {
            return bytes + ' B';
        }
        return (bytes / 1024).toFixed(1) + ' KB';
    }

    function getFileExtension(name) {
        var dot = name.lastIndexOf('.');
        return dot >= 0 ? name.substring(dot).toLowerCase() : '';
    }

    function isAllowedAttachment(file) {
        var ext = getFileExtension(file.name);
        return ALLOWED_ATTACHMENT_EXT.indexOf(ext) >= 0;
    }

    function renderAttachmentPreview() {
        var $list = $('#attachment-preview-list');
        $list.empty();

        pendingAttachments.forEach(function (file, index) {
            $list.append(
                '<li class="list-group-item d-flex justify-content-between align-items-center px-0">' +
                '<span><i class="fa-solid fa-file me-1"></i>' + $('<div>').text(file.name).html() +
                ' <span class="text-muted small">(' + formatFileSize(file.size) + ')</span></span>' +
                '<button type="button" class="btn btn-link btn-sm text-danger p-0 btn-remove-attachment" data-index="' + index + '">' +
                '<i class="fa-solid fa-xmark"></i></button></li>'
            );
        });
    }

    function onAttachmentsSelected() {
        clearError();
        var input = $('#invoice-attachments')[0];
        if (!input || !input.files) {
            return;
        }

        Array.prototype.forEach.call(input.files, function (file) {
            if (pendingAttachments.length >= MAX_ATTACHMENT_COUNT) {
                showError('Maximum ' + MAX_ATTACHMENT_COUNT + ' attachments allowed.');
                return;
            }

            if (!isAllowedAttachment(file)) {
                showError('Only JPG, PNG, and PDF files are allowed.');
                return;
            }

            if (file.size > MAX_ATTACHMENT_BYTES) {
                showError('Each attachment must be 10 MB or smaller.');
                return;
            }

            pendingAttachments.push(file);
        });

        input.value = '';
        renderAttachmentPreview();
    }

    function uploadAttachments(invoiceId) {
        if (!pendingAttachments.length) {
            return $.Deferred().resolve().promise();
        }

        var chain = $.Deferred().resolve().promise();
        pendingAttachments.forEach(function (file) {
            chain = chain.then(function () {
                var formData = new FormData();
                formData.append('file', file);
                return $.ajax({
                    url: '/api/sales-invoices/' + invoiceId + '/attachments',
                    method: 'POST',
                    data: formData,
                    processData: false,
                    contentType: false
                });
            });
        });

        return chain;
    }

    function saveInvoice(e) {
        e.preventDefault();
        clearError();

        var customerId = parseInt($('#customer-id').val(), 10);
        var scenarioId = parseInt($('#scenario-id').val(), 10);
        var provinceVal = $('#province-id').val();
        var dateParts = $('#invoice-date').val().split('/');

        if (!customerId) {
            showError('Please select a customer.');
            return;
        }

        if (!scenarioId) {
            showError('Please select an FBR scenario.');
            return;
        }

        var shippingAddress = $('#shipping-address').val().trim();
        if (!shippingAddress) {
            showError('Shipping address is required.');
            return;
        }

        if (dateParts.length !== 3) {
            showError('Please enter a valid invoice date.');
            return;
        }

        var lines = [];
        var lineValid = true;

        $('#invoice-lines-body tr').each(function () {
            var $row = $(this);
            var itemId = parseInt($row.find('.line-item-id').val(), 10);
            var lotSelection = window.LotStackLine.parseLotSelectValue($row.find('.line-lot').val());
            var lotNo = lotSelection.lotNo;
            var requiresStock = $row.data('requires-stock') !== false;

            if (requiresStock && (!lotNo || !String(lotNo).trim())) {
                lineValid = false;
                return false;
            }

            if (!itemId) {
                lineValid = false;
                return false;
            }

            lines.push({
                itemId: itemId,
                productDescription: $row.find('.line-desc').val().trim() || null,
                cartonDescription: $row.find('.line-carton-desc').val().trim() || null,
                stackNo: requiresStock ? ($row.find('.line-stack').val().trim() || null) : null,
                lotNo: lotNo && String(lotNo).trim() ? String(lotNo).trim() : null,
                cartons: parseFloat($row.find('.line-cartons').val()) || 0,
                quantity: parseFloat($row.find('.line-qty').val()) || 0,
                price: parseFloat($row.find('.line-price').val()) || 0,
                taxRate: usesBillLevelTaxSplit()
                    ? getScenarioTaxRate()
                    : (parseFloat($row.find('.line-tax').val()) || 0),
                discount: 0
            });
        });

        if (!lineValid) {
            showError('Each goods line needs an item and lot. Service/charge lines need only the service item selected.');
            return;
        }

        if (lines.length === 0) {
            showError('Add at least one line item.');
            return;
        }

        var payload = {
            invoiceNumber: $('#invoice-number').val().trim(),
            customerId: customerId,
            invoiceDate: dateParts[2] + '-' + dateParts[1] + '-' + dateParts[0],
            invoiceType: normalizeInvoiceTypeValue($('#invoice-type').val()),
            scenarioId: scenarioId,
            provinceId: provinceVal ? parseInt(provinceVal, 10) : null,
            buyerAddress: $('#buyer-address').val().trim() || null,
            shippingAddress: shippingAddress,
            shippingAddressUrdu: $('#shipping-address-urdu').val().trim() || null,
            buyerNTN: $('#buyer-ntn').val().trim() || null,
            buyerCNIC: $('#buyer-cnic').val().trim() || null,
            furtherTaxRate: usesBillLevelTaxSplit() ? getFurtherTaxRateInput() : null,
            furtherTaxAmount: usesBillLevelTaxSplit()
                ? (parseFloat($('#further-tax-amount').val()) || 0)
                : null,
            lines: lines
        };

        var copyFromId = getCopyFromInvoiceId();
        if (copyFromId && !getEditId()) {
            payload.copyFromInvoiceId = copyFromId;
        }

        var editId = getEditId();
        var $btn = $('#btn-save-invoice');
        $btn.prop('disabled', true);

        $.ajax({
            url: editId ? '/api/sales-invoices/' + editId : '/api/sales-invoices',
            method: editId ? 'PUT' : 'POST',
            contentType: 'application/json',
            data: JSON.stringify(payload)
        })
            .done(function (result) {
                if (result && result.success === false) {
                    var msg = result.message || 'Failed to save invoice.';
                    if (/stack|weight|carton|purchase/i.test(msg)) {
                        showStockAlert(msg);
                    } else {
                        showError(msg);
                    }
                    return;
                }

                var invoiceId = result && (result.invoiceId || result.InvoiceId);
                var savedNotice = result && (result.message || result.Message);
                if (savedNotice) {
                    window.alert(savedNotice);
                }
                if (!invoiceId) {
                    window.location.href = '/SalesInvoices';
                    return;
                }

                uploadAttachments(invoiceId)
                    .done(function () {
                        window.location.href = '/SalesInvoices/Details/' + invoiceId;
                    })
                    .fail(function (xhr) {
                        showError(getApiErrorMessage(xhr, 'Invoice saved but some attachments failed to upload.'));
                        setTimeout(function () {
                            window.location.href = '/SalesInvoices/Details/' + invoiceId;
                        }, 2000);
                    });
            })
            .fail(function (xhr) {
                var msg = getApiErrorMessage(xhr, 'Failed to save invoice.');
                if (/stack|weight|carton|purchase/i.test(msg)) {
                    showStockAlert(msg);
                } else {
                    showError(msg);
                }
            })
            .always(function () {
                $btn.prop('disabled', false);
            });
    }

    $(function () {
        if (typeof flatpickr !== 'undefined') {
            flatpickr('#invoice-date', {
                dateFormat: 'd/m/Y',
                defaultDate: new Date(),
                allowInput: true
            });
        }

        ensureCompanySelected()
            .done(function (company) {
                initPageCompanyContext(company);
                loadLookups().fail(function () {
                    showError('Failed to load invoice data.');
                });
            })
            .fail(function () {
                showCompanyWarning();
            });

        $('#customer-id').on('change', onCustomerChange);
        $('#scenario-id').on('change', onScenarioChange);
        $('#further-tax-rate').on('input change', function () {
            furtherTaxAmountManual = false;
            var taxableGoods = 0;
            $('#invoice-lines-body tr').each(function () {
                var $row = $(this);
                if ($row.data('is-taxable') === false) {
                    return;
                }
                var qty = parseFloat($row.find('.line-qty').val()) || 0;
                var price = parseFloat($row.find('.line-price').val()) || 0;
                var lineSub = Math.round(qty * price * 100) / 100;
                taxableGoods += Math.max(0, lineSub);
            });
            var rate = getFurtherTaxRateInput();
            var amount = Math.round(taxableGoods * rate / 100 * 100) / 100;
            $('#further-tax-amount').val(amount.toFixed(2));
            recalcTotals();
        });
        $('#further-tax-amount').on('input change', function () {
            furtherTaxAmountManual = true;
            recalcTotals();
        });
        $('#invoice-type').on('change', refreshAllStockHints);
        $('#invoice-lines-body').on('change', '.line-lot', function () {
            window.LotStackLine.onLotChange($(this).closest('tr'), lineOptions());
        });
        $('#invoice-lines-body').on('input', '.line-qty, .line-price, .line-tax', recalcTotals);
        $('#invoice-lines-body').on('click', '.btn-convert-lb-kg', function () {
            convertLinePriceLbToKg($(this).closest('tr'));
        });
        $('#invoice-lines-body').on('input', '.line-stack, .line-qty, .line-cartons', function () {
            window.LotStackLine.updateStackHint($(this).closest('tr'), lineOptions());
        });
        $('#invoice-lines-body').on('click', '.btn-remove-line', function () {
            var $row = $(this).closest('tr');
            var rowId = $row.data('line-id');
            if (rowId && window.LotStackLine.stockHintTimers[rowId]) {
                clearTimeout(window.LotStackLine.stockHintTimers[rowId]);
                delete window.LotStackLine.stockHintTimers[rowId];
            }
            window.LotStackLine.destroyLotSelect($row.find('.line-lot'));
            $row.remove();
            recalcTotals();
        });

        $('#btn-add-line').on('click', function () {
            addLine();
        });

        if (window.UrduSuggest) {
            shippingAddressUrduSuggest = window.UrduSuggest.bindAutoFill({
                englishSelector: '#shipping-address',
                urduSelector: '#shipping-address-urdu',
                getCompanyId: function () { return currentCompanyId; }
            });
        }

        $('#sales-invoice-form').on('submit', saveInvoice);
        $('#shipping-address').on('input', function () {
            $(this).data('userEdited', true);
        });
        $('#invoice-attachments').on('change', onAttachmentsSelected);
        $('#attachment-preview-list').on('click', '.btn-remove-attachment', function () {
            var index = parseInt($(this).data('index'), 10);
            pendingAttachments.splice(index, 1);
            renderAttachmentPreview();
        });
    });
})();
