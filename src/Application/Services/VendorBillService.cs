using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PakistanAccountingERP.Application.Common;
using PakistanAccountingERP.Application.Common.Constants;
using static PakistanAccountingERP.Application.Common.Constants.GlAccountNumbers;
using PakistanAccountingERP.Application.DTOs;
using PakistanAccountingERP.Application.Interfaces;
using PakistanAccountingERP.Application.Interfaces.Services;
using PakistanAccountingERP.Domain.Entities;
using PakistanAccountingERP.Domain.Enums;
using System.Text.RegularExpressions;

namespace PakistanAccountingERP.Application.Services;

public partial class VendorBillService : IVendorBillService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentCompanyService _currentCompany;
    private readonly ICurrentUserService _currentUser;
    private readonly IAuditService _auditService;
    private readonly IItemCartonSyncService _itemCartonSyncService;
    private readonly ILogger<VendorBillService> _logger;

    public VendorBillService(
        IUnitOfWork unitOfWork,
        ICurrentCompanyService currentCompany,
        ICurrentUserService currentUser,
        IAuditService auditService,
        IItemCartonSyncService itemCartonSyncService,
        ILogger<VendorBillService> logger)
    {
        _unitOfWork = unitOfWork;
        _currentCompany = currentCompany;
        _currentUser = currentUser;
        _auditService = auditService;
        _itemCartonSyncService = itemCartonSyncService;
        _logger = logger;
    }

    public async Task<DataTableResponse<VendorBillListItemDto>> GetDataTableAsync(
        DataTableRequest request,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        string? vendorName = null,
        string? refNo = null,
        CancellationToken cancellationToken = default)
    {
        var companyId = _currentCompany.GetRequiredCompanyId();

        var query = _unitOfWork.Repository<VendorBill>()
            .Query()
            .Where(b => b.CompanyId == companyId);

        var recordsTotal = await query.CountAsync(cancellationToken);

        var searchByVendorOrRef =
            !string.IsNullOrWhiteSpace(vendorName) || !string.IsNullOrWhiteSpace(refNo);

        if (!searchByVendorOrRef)
        {
            if (fromDate.HasValue)
            {
                var from = fromDate.Value.Date;
                query = query.Where(b => b.BillDate >= from);
            }

            if (toDate.HasValue)
            {
                var to = toDate.Value.Date.AddDays(1);
                query = query.Where(b => b.BillDate < to);
            }
        }

        if (!string.IsNullOrWhiteSpace(vendorName))
        {
            var vendorTerm = vendorName.Trim();
            query = query.Where(b => b.Vendor.VendorName.Contains(vendorTerm));
        }

        if (!string.IsNullOrWhiteSpace(refNo))
        {
            var refTerm = refNo.Trim();
            query = query.Where(b => b.RefNo != null && b.RefNo.Contains(refTerm));
        }

        if (!string.IsNullOrWhiteSpace(request.SearchValue))
        {
            var term = request.SearchValue.Trim();
            query = query.Where(b =>
                b.BillNumber.Contains(term)
                || b.Vendor.VendorName.Contains(term)
                || b.Vendor.VendorCode.Contains(term)
                || (b.RefNo != null && b.RefNo.Contains(term)));
        }

        var recordsFiltered = await query.CountAsync(cancellationToken);
        query = ApplyOrdering(query, request);

        if (request.Length > 0)
        {
            query = query.Skip(request.Start).Take(request.Length);
        }

        var rows = await query
            .Select(b => new VendorBillListItemDto(
                b.Id,
                b.BillNumber,
                b.RefNo,
                b.Vendor.VendorName,
                b.BillDate,
                b.NetAmount,
                b.Status.ToString(),
                b.Status == BillStatus.Draft,
                b.Status == BillStatus.Draft,
                b.Status == BillStatus.Draft,
                b.Status != BillStatus.Cancelled,
                b.VendorId,
                null))
            .ToListAsync(cancellationToken);

        if (TradeInvoiceLayout.ShowsVendorBillListVendorBalance(companyId) && rows.Count > 0)
        {
            rows = await AttachVendorRemainingBalancesAsync(rows, cancellationToken);
        }

        return new DataTableResponse<VendorBillListItemDto>(
            request.Draw,
            recordsTotal,
            recordsFiltered,
            rows);
    }

    private async Task<List<VendorBillListItemDto>> AttachVendorRemainingBalancesAsync(
        List<VendorBillListItemDto> rows,
        CancellationToken cancellationToken)
    {
        var vendorIds = rows
            .Select(r => r.VendorId)
            .Where(id => id > 0)
            .Distinct()
            .ToList();

        if (vendorIds.Count == 0)
        {
            return rows;
        }

        var balances = await _unitOfWork.Repository<Vendor>()
            .Query()
            .Where(v => vendorIds.Contains(v.Id))
            .Select(v => new
            {
                v.Id,
                Balance = v.OpeningBalance
                    + v.VendorBills
                        .Where(b => b.Status == BillStatus.Approved)
                        .Sum(b => b.NetAmount)
                    - v.VendorPayments.Sum(p => p.Amount)
                    - v.WriteChequePayments
                        .Where(bt =>
                            bt.TransactionType == BankTransactionType.Withdrawal
                            && !bt.IsDeleted
                            && bt.JournalEntryId != null)
                        .Sum(bt => bt.Amount)
                    + v.JournalEntryLines
                        .Where(l => l.JournalEntry.Status == JournalStatus.Posted
                                    && l.JournalEntry.ReferenceType == ReferenceTypes.Manual)
                        .Sum(l => l.Credit - l.Debit)
            })
            .ToDictionaryAsync(v => v.Id, v => v.Balance, cancellationToken);

        return rows.Select(row =>
            balances.TryGetValue(row.VendorId, out var balance)
                ? row with { VendorRemainingBalance = Math.Round(balance, 2) }
                : row)
            .ToList();
    }

    public async Task<VendorBillDetailDto?> GetDetailAsync(int id, CancellationToken cancellationToken = default)
    {
        var companyId = _currentCompany.GetRequiredCompanyId();

        var bill = await _unitOfWork.Repository<VendorBill>()
            .Query()
            .Where(b => b.Id == id && b.CompanyId == companyId)
            .Select(b => new
            {
                b.Id,
                b.BillNumber,
                b.RefNo,
                b.VendorId,
                b.Vendor.VendorCode,
                b.Vendor.VendorName,
                b.BillDate,
                b.WarehouseId,
                WarehouseCode = b.Warehouse != null ? b.Warehouse.Code : null,
                WarehouseName = b.Warehouse != null ? b.Warehouse.Name : null,
                b.TaxAmount,
                b.WithholdingTaxRate,
                b.WithholdingTaxAmount,
                b.IncomeTax236GRate,
                b.IncomeTax236GAmount,
                b.NetAmount,
                SubTotal = b.Lines.Sum(l => l.Amount),
                b.TotalQuantity,
                b.TotalCartons,
                b.Status,
                b.JournalEntryId,
                JournalEntryNumber = b.JournalEntry != null ? b.JournalEntry.EntryNumber : null,
                Lines = b.Lines.Select(l => new
                {
                    l.Id,
                    l.ItemId,
                    ItemCode = l.Item != null ? l.Item.ItemCode : null,
                    ItemName = l.Item != null ? l.Item.ItemName : null,
                    l.Description,
                    l.StackNo,
                    l.LotNo,
                    l.Quantity,
                    l.Cartons,
                    l.Rate,
                    l.Amount
                }).ToList(),
                Attachments = b.Attachments.Select(a => new DocumentAttachmentDto(
                    a.Id,
                    a.FileName,
                    a.ContentType,
                    a.FileSizeBytes,
                    a.CreatedAt,
                    a.CreatedBy)).ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (bill is null)
        {
            return null;
        }

        var subTotal = Math.Round(bill.SubTotal, 2);
        var grossAmount = Math.Round(subTotal + bill.TaxAmount, 2);

        var lineEntities = bill.Lines
            .Select(l => new VendorBillLine
            {
                Id = l.Id,
                ItemId = l.ItemId,
                Description = l.Description,
                StackNo = l.StackNo,
                LotNo = l.LotNo,
                Quantity = l.Quantity,
                Cartons = l.Cartons,
                Rate = l.Rate,
                Amount = l.Amount
            })
            .ToList();

        var hasBillInventoryHistory = bill.Status == BillStatus.Approved
            || await _unitOfWork.Repository<InventoryTransaction>()
                .Query()
                .AnyAsync(
                    t => t.CompanyId == companyId && t.ReferenceNo == bill.BillNumber,
                    cancellationToken);

        var inventoryContext = hasBillInventoryHistory
            ? await GetBillInventoryContextAsync(
                companyId,
                bill.Id,
                bill.BillDate,
                lineEntities,
                cancellationToken)
            : null;

        var lineDtos = bill.Lines
            .Select(l =>
            {
                var lineEntity = lineEntities.First(x => x.Id == l.Id);
                var soldQuantity = inventoryContext?.GetSoldQuantity(lineEntity) ?? 0m;
                var isLocked = bill.Status == BillStatus.Draft && IsLineSold(lineEntity, inventoryContext);

                return new VendorBillLineDto(
                    l.Id,
                    l.ItemId,
                    l.ItemCode,
                    l.ItemName,
                    l.Description,
                    l.StackNo,
                    l.LotNo,
                    l.Quantity,
                    l.Cartons,
                    l.Rate,
                    l.Amount,
                    isLocked,
                    soldQuantity);
            })
            .ToList();

        var canRevertToDraft = bill.Status == BillStatus.Approved
            && (inventoryContext is null || lineEntities.Any(l => IsLineEditable(l, inventoryContext)));

        return new VendorBillDetailDto(
            bill.Id,
            bill.BillNumber,
            bill.RefNo,
            bill.VendorId,
            bill.VendorCode,
            bill.VendorName,
            bill.BillDate,
            bill.WarehouseId,
            bill.WarehouseCode,
            bill.WarehouseName,
            subTotal,
            bill.TaxAmount,
            bill.WithholdingTaxRate,
            bill.WithholdingTaxAmount,
            bill.IncomeTax236GRate,
            bill.IncomeTax236GAmount,
            grossAmount,
            bill.NetAmount,
            bill.TotalQuantity,
            bill.TotalCartons,
            bill.Status,
            bill.JournalEntryId,
            bill.JournalEntryNumber,
            canRevertToDraft,
            lineDtos,
            bill.Attachments);
    }

    public async Task<NextVendorBillNumberDto> GenerateNextBillNumberAsync(
        CancellationToken cancellationToken = default)
    {
        var companyId = _currentCompany.GetRequiredCompanyId();
        var prefix = AppConstants.VendorBillNumberPrefix;

        var numbers = await _unitOfWork.Repository<VendorBill>()
            .Query()
            .Where(b => b.CompanyId == companyId && b.BillNumber.StartsWith(prefix))
            .Select(b => b.BillNumber)
            .ToListAsync(cancellationToken);

        var max = 0;
        foreach (var number in numbers)
        {
            var match = BillNumberRegex().Match(number);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var seq))
            {
                max = Math.Max(max, seq);
            }
        }

        return new NextVendorBillNumberDto($"{prefix}{(max + 1):D4}");
    }

    public async Task<IReadOnlyList<VendorBillVendorLookupDto>> GetVendorLookupsAsync(
        CancellationToken cancellationToken = default)
    {
        var companyId = _currentCompany.GetRequiredCompanyId();

        return await _unitOfWork.Repository<Vendor>()
            .Query()
            .Where(v => v.CompanyId == companyId && v.IsActive)
            .OrderBy(v => v.VendorName)
            .Select(v => new VendorBillVendorLookupDto(
                v.Id,
                v.VendorCode,
                v.VendorName,
                v.DefaultSalesTaxRate))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<VendorBillItemLookupDto>> GetItemLookupsAsync(
        CancellationToken cancellationToken = default)
    {
        var companyId = _currentCompany.GetRequiredCompanyId();

        return await _unitOfWork.Repository<Item>()
            .Query()
            .Where(i => i.CompanyId == companyId && i.IsActive)
            .OrderBy(i => i.ItemName)
            .Select(i => new VendorBillItemLookupDto(
                i.Id,
                i.ItemCode,
                i.ItemName,
                i.Description,
                i.StackNo,
                i.LotNo,
                i.PurchaseRate))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<VendorBillWarehouseLookupDto>> GetWarehouseLookupsAsync(
        CancellationToken cancellationToken = default)
    {
        var companyId = _currentCompany.GetRequiredCompanyId();

        return await _unitOfWork.Repository<Warehouse>()
            .Query()
            .Where(w => w.CompanyId == companyId && w.IsActive)
            .OrderBy(w => w.Name)
            .Select(w => new VendorBillWarehouseLookupDto(w.Id, w.Code, w.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<VendorBillPurchaseTaxSettingsDto> GetPurchaseTaxSettingsAsync(
        CancellationToken cancellationToken = default)
    {
        var companyId = _currentCompany.GetRequiredCompanyId();
        var supports = PurchaseWithholdingTaxLayout.SupportsPurchaseWithholdingTax(companyId);
        var taxRates = await _unitOfWork.Repository<TaxSetting>()
            .Query()
            .Where(t => t.CompanyId == companyId)
            .Select(t => new { t.SalesTaxRate })
            .FirstOrDefaultAsync(cancellationToken);
        var defaultSalesTaxRate = taxRates?.SalesTaxRate > 0m ? taxRates.SalesTaxRate : 18m;

        return new VendorBillPurchaseTaxSettingsDto(
            supports,
            supports ? PurchaseWithholdingTaxLayout.DefaultWithholdingTaxRate : 0m,
            PurchaseWithholdingTaxLayout.SectionCode,
            PurchaseWithholdingTaxLayout.SectionLabel,
            PurchaseWithholdingTaxLayout.NatureOfPayment,
            supports ? PurchaseWithholdingTaxLayout.DefaultIncomeTax236GRate : 0m,
            PurchaseWithholdingTaxLayout.IncomeTax236GSectionCode,
            PurchaseWithholdingTaxLayout.IncomeTax236GSectionLabel,
            defaultSalesTaxRate);
    }

    public async Task<VendorBillSaveResult> CreateAsync(
        VendorBillSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetCompanyId(out var companyId, out var companyError))
        {
            return companyError!;
        }

        if (request.VendorId <= 0)
        {
            return new VendorBillSaveResult(false, "Vendor is required.", null);
        }

        if (request.Lines.Count == 0)
        {
            return new VendorBillSaveResult(false, "Add at least one bill line.", null);
        }

        var vendor = await _unitOfWork.Repository<Vendor>()
            .Query()
            .FirstOrDefaultAsync(v => v.Id == request.VendorId && v.CompanyId == companyId, cancellationToken);

        if (vendor is null)
        {
            return new VendorBillSaveResult(false, "Vendor not found.", null);
        }

        var billNumber = string.IsNullOrWhiteSpace(request.BillNumber)
            ? (await GenerateNextBillNumberAsync(cancellationToken)).BillNumber
            : request.BillNumber.Trim();

        var numberExists = await _unitOfWork.Repository<VendorBill>()
            .Query()
            .AnyAsync(b => b.CompanyId == companyId && b.BillNumber == billNumber, cancellationToken);

        if (numberExists)
        {
            return new VendorBillSaveResult(false, "Bill number already exists.", null);
        }

        var refNoValidation = await ValidateQuickBooksRefNoAsync(
            companyId,
            request.RefNo,
            null,
            cancellationToken);
        if (refNoValidation is not null)
        {
            return refNoValidation;
        }

        var lineBuild = await BuildLineEntitiesAsync(request.Lines, companyId, cancellationToken);
        if (!lineBuild.Success)
        {
            return new VendorBillSaveResult(false, lineBuild.Message, null);
        }

        var warehouseValidation = await ValidateWarehouseAsync(
            request.WarehouseId,
            HasInventoryItemLines(request.Lines),
            companyId,
            cancellationToken);
        if (!warehouseValidation.Success)
        {
            return new VendorBillSaveResult(false, warehouseValidation.Message, null);
        }

        var subTotal = Math.Round(lineBuild.Lines.Sum(l => l.Amount), 2);
        var taxRate = ResolveBillTaxRate(request.TaxRate, vendor.DefaultSalesTaxRate);
        var billAmounts = CalculateBillAmounts(companyId, subTotal, lineBuild.TaxableSubTotal, taxRate, request);
        var now = DateTime.UtcNow;

        var entity = new VendorBill
        {
            CompanyId = companyId,
            VendorId = vendor.Id,
            WarehouseId = request.WarehouseId,
            BillNumber = billNumber,
            RefNo = request.RefNo?.Trim(),
            BillDate = request.BillDate.Date,
            TotalQuantity = lineBuild.Lines.Sum(l => l.Quantity),
            TotalCartons = lineBuild.Lines.Sum(l => l.Cartons),
            TaxAmount = billAmounts.TaxAmount,
            WithholdingTaxRate = billAmounts.WithholdingTaxRate,
            WithholdingTaxAmount = billAmounts.WithholdingTaxAmount,
            IncomeTax236GRate = billAmounts.IncomeTax236GRate,
            IncomeTax236GAmount = billAmounts.IncomeTax236GAmount,
            NetAmount = billAmounts.NetAmount,
            Status = BillStatus.Draft,
            CreatedAt = now,
            CreatedBy = _currentUser.UserName ?? "system"
        };

        try
        {
            await _unitOfWork.Repository<VendorBill>().AddAsync(entity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            foreach (var line in lineBuild.Lines)
            {
                line.VendorBillId = entity.Id;
            }

            await _unitOfWork.Repository<VendorBillLine>().AddRangeAsync(lineBuild.Lines, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to create vendor bill {BillNumber}", billNumber);
            return new VendorBillSaveResult(false, "Could not save vendor bill.", null);
        }

        try
        {
            await _auditService.LogAsync("Create", "VendorBills", entity.Id.ToString(), null, billNumber, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Audit log failed for vendor bill {BillId}", entity.Id);
        }

        return new VendorBillSaveResult(true, null, entity.Id);
    }

    public async Task<VendorBillSaveResult> UpdateAsync(
        VendorBillSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!request.Id.HasValue || request.Id.Value <= 0)
        {
            return new VendorBillSaveResult(false, "Bill id is required.", null);
        }

        if (!TryGetCompanyId(out var companyId, out var companyError))
        {
            return companyError!;
        }

        if (request.VendorId <= 0)
        {
            return new VendorBillSaveResult(false, "Vendor is required.", null);
        }

        if (request.Lines.Count == 0)
        {
            return new VendorBillSaveResult(false, "Add at least one bill line.", null);
        }

        var entity = await _unitOfWork.Repository<VendorBill>()
            .Query(asNoTracking: false)
            .FirstOrDefaultAsync(b => b.Id == request.Id.Value && b.CompanyId == companyId, cancellationToken);

        if (entity is null)
        {
            return new VendorBillSaveResult(false, "Vendor bill not found.", null);
        }

        if (entity.Status != BillStatus.Draft)
        {
            return new VendorBillSaveResult(false, "Only draft bills can be edited.", null);
        }

        var vendor = await _unitOfWork.Repository<Vendor>()
            .Query()
            .FirstOrDefaultAsync(v => v.Id == request.VendorId && v.CompanyId == companyId, cancellationToken);

        if (vendor is null)
        {
            return new VendorBillSaveResult(false, "Vendor not found.", null);
        }

        var billNumber = string.IsNullOrWhiteSpace(request.BillNumber)
            ? entity.BillNumber
            : request.BillNumber.Trim();

        var numberExists = await _unitOfWork.Repository<VendorBill>()
            .Query()
            .AnyAsync(b => b.CompanyId == companyId
                           && b.BillNumber == billNumber
                           && b.Id != entity.Id, cancellationToken);

        if (numberExists)
        {
            return new VendorBillSaveResult(false, "Bill number already exists.", null);
        }

        var refNoValidation = await ValidateQuickBooksRefNoAsync(
            companyId,
            request.RefNo,
            entity.Id,
            cancellationToken);
        if (refNoValidation is not null)
        {
            return refNoValidation;
        }

        var lineBuild = await BuildLineEntitiesAsync(request.Lines, companyId, cancellationToken);
        if (!lineBuild.Success)
        {
            return new VendorBillSaveResult(false, lineBuild.Message, null);
        }

        var warehouseValidation = await ValidateWarehouseAsync(
            request.WarehouseId,
            HasInventoryItemLines(request.Lines),
            companyId,
            cancellationToken);
        if (!warehouseValidation.Success)
        {
            return new VendorBillSaveResult(false, warehouseValidation.Message, null);
        }

        var existingLines = await _unitOfWork.Repository<VendorBillLine>()
            .Query(asNoTracking: false)
            .Where(l => l.VendorBillId == entity.Id)
            .ToListAsync(cancellationToken);

        var hasBillInventoryHistory = await _unitOfWork.Repository<InventoryTransaction>()
            .Query()
            .AnyAsync(
                t => t.CompanyId == companyId && t.ReferenceNo == entity.BillNumber,
                cancellationToken);

        var inventoryContext = hasBillInventoryHistory
            ? await GetBillInventoryContextAsync(
                companyId,
                entity.Id,
                entity.BillDate,
                existingLines,
                cancellationToken)
            : null;

        var lockedLines = existingLines.Where(l => IsLineSold(l, inventoryContext)).ToList();
        foreach (var lockedLine in lockedLines)
        {
            var matchingRequests = request.Lines.Where(r => LinesEqual(r, lockedLine)).ToList();
            if (matchingRequests.Count != 1)
            {
                var label = lockedLine.Description
                    ?? (lockedLine.ItemId.HasValue ? $"item #{lockedLine.ItemId}" : "bill line");
                return new VendorBillSaveResult(
                    false,
                    $"\"{label}\" has already been sold and cannot be changed or removed.",
                    null);
            }
        }

        foreach (var existingLine in existingLines)
        {
            _unitOfWork.Repository<VendorBillLine>().Remove(existingLine);
        }

        var subTotal = Math.Round(lineBuild.Lines.Sum(l => l.Amount), 2);
        var taxRate = ResolveBillTaxRate(request.TaxRate, vendor.DefaultSalesTaxRate);
        var billAmounts = CalculateBillAmounts(companyId, subTotal, lineBuild.TaxableSubTotal, taxRate, request);
        var now = DateTime.UtcNow;

        entity.VendorId = vendor.Id;
        entity.WarehouseId = request.WarehouseId;
        entity.BillNumber = billNumber;
        entity.RefNo = request.RefNo?.Trim();
        entity.BillDate = request.BillDate.Date;
        entity.TotalQuantity = lineBuild.Lines.Sum(l => l.Quantity);
        entity.TotalCartons = lineBuild.Lines.Sum(l => l.Cartons);
        entity.TaxAmount = billAmounts.TaxAmount;
        entity.WithholdingTaxRate = billAmounts.WithholdingTaxRate;
        entity.WithholdingTaxAmount = billAmounts.WithholdingTaxAmount;
        entity.IncomeTax236GRate = billAmounts.IncomeTax236GRate;
        entity.IncomeTax236GAmount = billAmounts.IncomeTax236GAmount;
        entity.NetAmount = billAmounts.NetAmount;
        entity.UpdatedAt = now;
        entity.UpdatedBy = _currentUser.UserName ?? "system";

        try
        {
            _unitOfWork.Repository<VendorBill>().Update(entity);

            foreach (var line in lineBuild.Lines)
            {
                line.VendorBillId = entity.Id;
            }

            await _unitOfWork.Repository<VendorBillLine>().AddRangeAsync(lineBuild.Lines, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to update vendor bill {BillId}", entity.Id);
            return new VendorBillSaveResult(false, "Could not update vendor bill.", null);
        }

        try
        {
            await _auditService.LogAsync("Update", "VendorBills", entity.Id.ToString(), null, billNumber, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Audit log failed for vendor bill {BillId}", entity.Id);
        }

        return new VendorBillSaveResult(true, null, entity.Id);
    }

    public async Task<VendorBillActionResult> ApproveAsync(int id, CancellationToken cancellationToken = default)
    {
        if (!TryGetCompanyId(out var companyId, out var companyError))
        {
            return ToActionError(companyError!);
        }

        var bill = await _unitOfWork.Repository<VendorBill>()
            .Query(asNoTracking: false)
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.Id == id && b.CompanyId == companyId, cancellationToken);

        if (bill is null)
        {
            return new VendorBillActionResult(false, "Vendor bill not found.", null);
        }

        if (bill.Status != BillStatus.Draft)
        {
            return new VendorBillActionResult(false, "Only draft bills can be approved.", null);
        }

        if (bill.Lines.Count == 0)
        {
            return new VendorBillActionResult(false, "Bill has no line items.", null);
        }

        // Opening stock: inventory value already sits in COA opening — never post inventory/AP/tax GL.
        if (AppConstants.IsOpeningStockBill(bill.BillNumber, bill.RefNo))
        {
            var nowQtyOnly = DateTime.UtcNow;
            var userQtyOnly = _currentUser.UserName ?? "system";

            foreach (var line in bill.Lines)
            {
                if (line.Amount != 0m)
                {
                    line.Amount = 0m;
                    _unitOfWork.Repository<VendorBillLine>().Update(line);
                }
            }

            bill.TaxAmount = 0m;
            bill.NetAmount = 0m;
            bill.Status = BillStatus.Approved;
            bill.JournalEntryId = null;
            bill.UpdatedAt = nowQtyOnly;
            bill.UpdatedBy = userQtyOnly;
            _unitOfWork.Repository<VendorBill>().Update(bill);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var qtyOnlyDetail = await GetDetailAsync(id, cancellationToken);
            return new VendorBillActionResult(
                true,
                "Opening stock approved (quantity only; inventory value remains in chart opening balance).",
                qtyOnlyDetail);
        }

        if (string.IsNullOrWhiteSpace(bill.RefNo))
        {
            return new VendorBillActionResult(
                false,
                "Enter the QuickBooks bill number in Ref No before approving.",
                null);
        }

        var duplicateRefNo = await _unitOfWork.Repository<VendorBill>()
            .Query()
            .AnyAsync(
                b => b.CompanyId == companyId
                     && b.RefNo == bill.RefNo.Trim()
                     && b.Id != bill.Id,
                cancellationToken);
        if (duplicateRefNo)
        {
            return new VendorBillActionResult(
                false,
                $"QuickBooks bill number {bill.RefNo.Trim()} is already used on another vendor bill.",
                null);
        }

        var accounts = await ResolvePostingAccountsAsync(
            companyId,
            bill.WithholdingTaxAmount,
            bill.IncomeTax236GAmount,
            cancellationToken);
        if (!accounts.Success)
        {
            return new VendorBillActionResult(false, accounts.Message, null);
        }

        var subTotal = Math.Round(bill.Lines.Sum(l => l.Amount), 2);
        var taxAmount = Math.Round(bill.TaxAmount, 2);
        var withholdingTaxAmount = Math.Round(bill.WithholdingTaxAmount, 2);
        var incomeTax236GAmount = Math.Round(bill.IncomeTax236GAmount, 2);
        var netAmount = Math.Round(bill.NetAmount, 2);

        if (subTotal + taxAmount != netAmount + withholdingTaxAmount + incomeTax236GAmount)
        {
            return new VendorBillActionResult(false, "Bill totals are inconsistent. Cannot approve.", null);
        }

        if (subTotal <= 0m)
        {
            return new VendorBillActionResult(false, "Bill subtotal must be greater than zero.", null);
        }

        var itemLineIds = bill.Lines
            .Where(l => l.ItemId.HasValue && l.ItemId > 0)
            .Select(l => l.ItemId!.Value)
            .Distinct()
            .ToList();

        int? warehouseId = null;
        Dictionary<int, Item> items = [];

        if (itemLineIds.Count > 0)
        {
            if (!bill.WarehouseId.HasValue)
            {
                return new VendorBillActionResult(
                    false,
                    "Warehouse is required before approving bills with inventory items.",
                    null);
            }

            warehouseId = bill.WarehouseId;
            var warehouseValid = await _unitOfWork.Repository<Warehouse>()
                .Query()
                .AnyAsync(
                    w => w.Id == warehouseId.Value && w.CompanyId == companyId && w.IsActive,
                    cancellationToken);
            if (!warehouseValid)
            {
                return new VendorBillActionResult(
                    false,
                    "Selected warehouse is invalid or inactive.",
                    null);
            }

            items = await _unitOfWork.Repository<Item>()
                .Query(asNoTracking: false)
                .Where(i => i.CompanyId == companyId && itemLineIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, cancellationToken);

            if (items.Count != itemLineIds.Count)
            {
                return new VendorBillActionResult(false, "One or more bill items are invalid.", null);
            }
        }

        var journalLines = new List<JournalEntryLine>();
        var usesPurchaseWithholdingTax = PurchaseWithholdingTaxLayout.SupportsPurchaseWithholdingTax(companyId);
        AddJournalLine(journalLines, accounts.InventoryAccountId, subTotal, 0m, "Inventory Asset");
        AddJournalLine(journalLines, accounts.InputTaxAccountId, taxAmount, 0m, "Pre Paid Sales Tax");
        if (withholdingTaxAmount > 0m)
        {
            if (usesPurchaseWithholdingTax)
            {
                AddJournalLine(
                    journalLines,
                    accounts.WithholdingTaxAccountId,
                    0m,
                    withholdingTaxAmount,
                    $"W/H Tax u/s {PurchaseWithholdingTaxLayout.SectionCode}");
            }
            else
            {
                AddJournalLine(
                    journalLines,
                    accounts.WithholdingTaxAccountId,
                    withholdingTaxAmount,
                    0m,
                    $"W/H Tax u/s {PurchaseWithholdingTaxLayout.SectionCode}");
            }
        }

        if (incomeTax236GAmount > 0m)
        {
            if (usesPurchaseWithholdingTax)
            {
                AddJournalLine(
                    journalLines,
                    accounts.IncomeTax236GAccountId,
                    0m,
                    incomeTax236GAmount,
                    $"Income Tax u/s {PurchaseWithholdingTaxLayout.IncomeTax236GSectionCode}");
            }
            else
            {
                AddJournalLine(
                    journalLines,
                    accounts.IncomeTax236GAccountId,
                    incomeTax236GAmount,
                    0m,
                    $"Income Tax u/s {PurchaseWithholdingTaxLayout.IncomeTax236GSectionCode}");
            }
        }

        AddJournalLine(journalLines, accounts.PayableAccountId, 0m, netAmount, "Account Payable");

        foreach (var line in journalLines)
        {
            line.Memo = JournalDocumentMemo.WithDocumentNumber(bill.BillNumber, line.Memo);
        }

        var entryNumber = await GenerateNextJournalEntryNumberAsync(companyId, cancellationToken);
        var now = DateTime.UtcNow;
        var userName = _currentUser.UserName ?? "system";

        var journalEntry = new JournalEntry
        {
            CompanyId = companyId,
            EntryNumber = entryNumber,
            EntryDate = bill.BillDate,
            Description = $"Vendor bill {bill.BillNumber}",
            ReferenceType = ReferenceTypes.VendorBill,
            ReferenceId = bill.Id,
            Status = JournalStatus.Posted,
            CreatedAt = now,
            CreatedBy = userName
        };

        try
        {
            await _unitOfWork.Repository<JournalEntry>().AddAsync(journalEntry, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            foreach (var line in journalLines)
            {
                line.JournalEntryId = journalEntry.Id;
            }

            await _unitOfWork.Repository<JournalEntryLine>().AddRangeAsync(journalLines, cancellationToken);

            if (warehouseId.HasValue)
            {
                var existingBillInventory = await _unitOfWork.Repository<InventoryTransaction>()
                    .Query(asNoTracking: false)
                    .Where(t => t.CompanyId == companyId && t.ReferenceNo == bill.BillNumber)
                    .ToListAsync(cancellationToken);

                var currentLineKeys = bill.Lines
                    .Where(l => l.ItemId.HasValue && l.ItemId > 0)
                    .Select(l => BillLineStockKey(l.ItemId!.Value, l.StackNo, l.LotNo))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                var inventoryContext = await GetBillInventoryContextAsync(
                    companyId,
                    bill.Id,
                    bill.BillDate,
                    bill.Lines.ToList(),
                    cancellationToken);

                var staleInventory = existingBillInventory
                    .Where(t =>
                        !currentLineKeys.Contains(BillLineStockKey(t.ItemId, t.StackNo, t.LotNo))
                        && (inventoryContext is null
                            || inventoryContext.GetSoldQuantity(t.ItemId, t.StackNo, t.LotNo) <= 0.01m))
                    .ToList();
                foreach (var stale in staleInventory)
                {
                    _unitOfWork.Repository<InventoryTransaction>().Remove(stale);
                }

                var remainingBillInventory = existingBillInventory
                    .Except(staleInventory)
                    .ToList();

                var inventoryTransactions = new List<InventoryTransaction>();
                foreach (var line in bill.Lines.Where(l => l.ItemId.HasValue && l.ItemId > 0))
                {
                    var item = items[line.ItemId!.Value];
                    var quantity = Math.Round(line.Quantity, 2);
                    if (quantity <= 0m)
                    {
                        continue;
                    }

                    var hasExistingTransaction = remainingBillInventory.Any(
                        t => t.ItemId == item.Id
                             && InventoryDimensionsMatch(t.StackNo, line.StackNo)
                             && InventoryDimensionsMatch(t.LotNo, line.LotNo));
                    if (hasExistingTransaction)
                    {
                        continue;
                    }

                    var unitCost = Math.Round(line.Rate, 2);
                    inventoryTransactions.Add(new InventoryTransaction
                    {
                        CompanyId = companyId,
                        ItemId = item.Id,
                        WarehouseId = warehouseId.Value,
                        TransactionType = InventoryTransactionType.StockIn,
                        StackNo = string.IsNullOrWhiteSpace(line.StackNo) ? null : line.StackNo.Trim(),
                        LotNo = string.IsNullOrWhiteSpace(line.LotNo) ? null : line.LotNo.Trim(),
                        Quantity = quantity,
                        UnitCost = unitCost,
                        TotalCost = Math.Round(quantity * unitCost, 2),
                        TransactionDate = bill.BillDate,
                        ReferenceNo = bill.BillNumber,
                        Notes = $"Vendor bill {bill.BillNumber}",
                        CreatedAt = now,
                        CreatedBy = userName
                    });
                }

                if (inventoryTransactions.Count > 0)
                {
                    await _unitOfWork.Repository<InventoryTransaction>().AddRangeAsync(
                        inventoryTransactions,
                        cancellationToken);
                }
            }

            bill.Status = BillStatus.Approved;
            bill.JournalEntryId = journalEntry.Id;
            bill.UpdatedAt = now;
            bill.UpdatedBy = userName;

            _unitOfWork.Repository<VendorBill>().Update(bill);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            if (itemLineIds.Count > 0)
            {
                await RecalculateItemStockFromTransactionsAsync(
                    companyId,
                    itemLineIds,
                    now,
                    userName,
                    cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await _itemCartonSyncService.SyncItemsAsync(companyId, itemLineIds, cancellationToken);
            }
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to approve vendor bill {BillId}", id);
            return new VendorBillActionResult(false, "Could not post bill to the general ledger.", null);
        }

        try
        {
            await _auditService.LogAsync(
                "Approve",
                "VendorBills",
                id.ToString(),
                BillStatus.Draft.ToString(),
                BillStatus.Approved.ToString(),
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Audit log failed for vendor bill {BillId}", id);
        }

        var detail = await GetDetailAsync(id, cancellationToken);
        return new VendorBillActionResult(true, "Vendor bill approved and posted to the general ledger.", detail);
    }

    public async Task<VendorBillActionResult> RevertToDraftAsync(int id, CancellationToken cancellationToken = default)
    {
        if (!TryGetCompanyId(out var companyId, out var companyError))
        {
            return ToActionError(companyError!);
        }

        var bill = await _unitOfWork.Repository<VendorBill>()
            .Query(asNoTracking: false)
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.Id == id && b.CompanyId == companyId, cancellationToken);

        if (bill is null)
        {
            return new VendorBillActionResult(false, "Vendor bill not found.", null);
        }

        if (bill.Status != BillStatus.Approved)
        {
            return new VendorBillActionResult(false, "Only approved bills can be reopened for editing.", null);
        }

        if (AppConstants.IsOpeningStockBill(bill.BillNumber, bill.RefNo))
        {
            return new VendorBillActionResult(
                false,
                "Opening stock cannot be reopened. Quantity stays on inventory transactions; value stays in the chart opening balance.",
                null);
        }

        var inventoryTransactions = await _unitOfWork.Repository<InventoryTransaction>()
            .Query(asNoTracking: false)
            .Where(t => t.CompanyId == companyId && t.ReferenceNo == bill.BillNumber)
            .ToListAsync(cancellationToken);

        var inventoryContext = await GetBillInventoryContextAsync(
            companyId,
            bill.Id,
            bill.BillDate,
            bill.Lines.ToList(),
            cancellationToken);

        var affectedItemIds = bill.Lines
            .Where(l => l.ItemId is > 0)
            .Select(l => l.ItemId!.Value)
            .Union(inventoryTransactions.Select(t => t.ItemId))
            .Distinct()
            .ToList();
        if (inventoryContext is not null
            && !bill.Lines.Any(l => IsLineEditable(l, inventoryContext)))
        {
            return new VendorBillActionResult(
                false,
                "All inventory items on this bill have been sold. Cannot reopen for editing.",
                null);
        }

        var now = DateTime.UtcNow;
        var userName = _currentUser.UserName ?? "system";

        if (bill.JournalEntryId.HasValue)
        {
            var journal = await _unitOfWork.Repository<JournalEntry>()
                .Query(asNoTracking: false)
                .FirstOrDefaultAsync(j => j.Id == bill.JournalEntryId.Value, cancellationToken);

            if (journal is not null && !journal.IsDeleted)
            {
                journal.IsDeleted = true;
                journal.DeletedAt = now;
                journal.DeletedBy = userName;
                _unitOfWork.Repository<JournalEntry>().Update(journal);
            }
        }

        foreach (var transaction in inventoryTransactions)
        {
            if (inventoryContext is not null
                && inventoryContext.GetSoldQuantity(transaction.ItemId, transaction.StackNo, transaction.LotNo) > 0.01m)
            {
                continue;
            }

            _unitOfWork.Repository<InventoryTransaction>().Remove(transaction);
        }

        bill.Status = BillStatus.Draft;
        bill.JournalEntryId = null;
        bill.UpdatedAt = now;
        bill.UpdatedBy = userName;
        _unitOfWork.Repository<VendorBill>().Update(bill);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            if (affectedItemIds.Count > 0)
            {
                await RecalculateItemStockFromTransactionsAsync(
                    companyId,
                    affectedItemIds,
                    now,
                    userName,
                    cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await _itemCartonSyncService.SyncItemsAsync(companyId, affectedItemIds, cancellationToken);
            }
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to reopen vendor bill {BillId}", id);
            return new VendorBillActionResult(false, "Could not reopen bill for editing.", null);
        }

        try
        {
            await _auditService.LogAsync(
                "RevertToDraft",
                "VendorBills",
                id.ToString(),
                BillStatus.Approved.ToString(),
                BillStatus.Draft.ToString(),
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Audit log failed for vendor bill {BillId}", id);
        }

        var detail = await GetDetailAsync(id, cancellationToken);
        var lockedCount = detail?.Lines.Count(l => l.IsLocked) ?? 0;
        var message = lockedCount > 0
            ? $"Bill reopened as draft. {lockedCount} sold line(s) are locked; other lines can be edited."
            : "Bill reopened as draft. You can edit it and approve again when ready.";

        return new VendorBillActionResult(true, message, detail);
    }

    public async Task<VendorBillActionResult> CancelAsync(int id, CancellationToken cancellationToken = default)
    {
        if (!TryGetCompanyId(out var companyId, out var companyError))
        {
            return ToActionError(companyError!);
        }

        var bill = await _unitOfWork.Repository<VendorBill>()
            .Query(asNoTracking: false)
            .FirstOrDefaultAsync(b => b.Id == id && b.CompanyId == companyId, cancellationToken);

        if (bill is null)
        {
            return new VendorBillActionResult(false, "Vendor bill not found.", null);
        }

        if (bill.Status != BillStatus.Draft)
        {
            return new VendorBillActionResult(false, "Only draft bills can be cancelled.", null);
        }

        bill.Status = BillStatus.Cancelled;
        bill.UpdatedAt = DateTime.UtcNow;
        bill.UpdatedBy = _currentUser.UserName;

        _unitOfWork.Repository<VendorBill>().Update(bill);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        try
        {
            await _auditService.LogAsync(
                "Cancel",
                "VendorBills",
                id.ToString(),
                BillStatus.Draft.ToString(),
                BillStatus.Cancelled.ToString(),
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Audit log failed for vendor bill {BillId}", id);
        }

        var detail = await GetDetailAsync(id, cancellationToken);
        return new VendorBillActionResult(true, "Vendor bill cancelled.", detail);
    }

    public async Task<VendorBillActionResult> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (!TryGetCompanyId(out var companyId, out var companyError))
        {
            return ToActionError(companyError!);
        }

        var bill = await _unitOfWork.Repository<VendorBill>()
            .Query(asNoTracking: false)
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.Id == id && b.CompanyId == companyId, cancellationToken);

        if (bill is null)
        {
            return new VendorBillActionResult(false, "Vendor bill not found.", null);
        }

        if (bill.Status != BillStatus.Draft)
        {
            return new VendorBillActionResult(false, "Only draft bills can be deleted.", null);
        }

        var now = DateTime.UtcNow;
        var userName = _currentUser.UserName ?? "system";

        bill.IsDeleted = true;
        bill.DeletedAt = now;
        bill.DeletedBy = userName;

        _unitOfWork.Repository<VendorBill>().Update(bill);

        var otherActiveSameNumber = await _unitOfWork.Repository<VendorBill>()
            .Query()
            .AnyAsync(
                b => b.CompanyId == companyId
                     && b.BillNumber == bill.BillNumber
                     && b.Id != bill.Id,
                cancellationToken);

        var affectedItemIds = bill.Lines
            .Where(l => l.ItemId is > 0)
            .Select(l => l.ItemId!.Value)
            .Distinct()
            .ToList();

        if (!otherActiveSameNumber)
        {
            var inventoryTransactions = await _unitOfWork.Repository<InventoryTransaction>()
                .Query(asNoTracking: false)
                .Where(t => t.CompanyId == companyId && t.ReferenceNo == bill.BillNumber)
                .ToListAsync(cancellationToken);

            var inventoryContext = await GetBillInventoryContextAsync(
                companyId,
                bill.Id,
                bill.BillDate,
                bill.Lines.ToList(),
                cancellationToken);

            foreach (var transaction in inventoryTransactions)
            {
                if (inventoryContext is not null
                    && inventoryContext.GetSoldQuantity(
                        transaction.ItemId,
                        transaction.StackNo,
                        transaction.LotNo) > 0.01m)
                {
                    continue;
                }

                affectedItemIds.Add(transaction.ItemId);
                _unitOfWork.Repository<InventoryTransaction>().Remove(transaction);
            }

            affectedItemIds = affectedItemIds.Distinct().ToList();
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            if (affectedItemIds.Count > 0)
            {
                await RecalculateItemStockFromTransactionsAsync(
                    companyId,
                    affectedItemIds,
                    now,
                    userName,
                    cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await _itemCartonSyncService.SyncItemsAsync(companyId, affectedItemIds, cancellationToken);
            }
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to delete vendor bill {BillId}", id);
            return new VendorBillActionResult(false, "Could not delete vendor bill.", null);
        }

        try
        {
            await _auditService.LogAsync(
                "Delete",
                "VendorBills",
                id.ToString(),
                bill.BillNumber,
                null,
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Audit log failed for vendor bill {BillId}", id);
        }

        return new VendorBillActionResult(true, "Vendor bill deleted.", null);
    }

    private async Task<(bool Success, string? Message, List<VendorBillLine> Lines, decimal TaxableSubTotal)> BuildLineEntitiesAsync(
        IReadOnlyList<VendorBillLineSaveRequest> lines,
        int companyId,
        CancellationToken cancellationToken)
    {
        var itemIds = lines.Where(l => l.ItemId.HasValue && l.ItemId > 0)
            .Select(l => l.ItemId!.Value)
            .Distinct()
            .ToList();

        var items = itemIds.Count == 0
            ? new Dictionary<int, (string Code, string Name, string? Description, string StackNo, string LotNo, ItemType ItemType)>()
            : await _unitOfWork.Repository<Item>()
                .Query()
                .Where(i => i.CompanyId == companyId && itemIds.Contains(i.Id))
                .Select(i => new { i.Id, i.ItemCode, i.ItemName, i.Description, i.StackNo, i.LotNo, i.ItemType })
                .ToDictionaryAsync(
                    i => i.Id,
                    i => (Code: i.ItemCode, Name: i.ItemName, Description: i.Description, StackNo: i.StackNo, LotNo: i.LotNo, ItemType: i.ItemType),
                    cancellationToken);

        if (items.Count != itemIds.Count)
        {
            return (false, "One or more items are invalid.", [], 0m);
        }

        var entities = new List<VendorBillLine>();
        decimal taxableSubTotal = 0m;

        foreach (var line in lines)
        {
            if (line.Quantity <= 0 || line.Rate < 0)
            {
                return (false, "Each line needs a positive quantity and non-negative rate.", [], 0m);
            }

            string? description = line.Description?.Trim();
            int? itemId = line.ItemId > 0 ? line.ItemId : null;

            if (itemId.HasValue)
            {
                var item = items[itemId.Value];
                description = string.IsNullOrWhiteSpace(description)
                    ? (!string.IsNullOrWhiteSpace(item.Description) ? item.Description.Trim() : item.Name)
                    : description;
            }
            else if (string.IsNullOrWhiteSpace(description))
            {
                return (false, "Each line needs an item or a description.", [], 0m);
            }

            var amount = Math.Round(line.Quantity * line.Rate, 2);
            var isTaxable = !itemId.HasValue || items[itemId.Value].ItemType != ItemType.Service;
            if (isTaxable)
            {
                taxableSubTotal += amount;
            }

            string? stackNo = line.StackNo?.Trim();
            string? lotNo = line.LotNo?.Trim();
            if (itemId.HasValue)
            {
                var item = items[itemId.Value];
                if (string.IsNullOrWhiteSpace(stackNo))
                {
                    stackNo = item.StackNo;
                }

                if (string.IsNullOrWhiteSpace(lotNo))
                {
                    lotNo = item.LotNo;
                }
            }

            entities.Add(new VendorBillLine
            {
                ItemId = itemId,
                Description = description,
                StackNo = string.IsNullOrWhiteSpace(stackNo) ? null : stackNo,
                LotNo = string.IsNullOrWhiteSpace(lotNo) ? null : lotNo,
                Quantity = line.Quantity,
                Cartons = Math.Max(0m, line.Cartons),
                Rate = line.Rate,
                Amount = amount
            });
        }

        return (true, null, entities, Math.Round(taxableSubTotal, 2));
    }

    private static bool HasInventoryItemLines(IReadOnlyList<VendorBillLineSaveRequest> lines) =>
        lines.Any(l => l.ItemId.HasValue && l.ItemId > 0);

    private async Task<(bool Success, string? Message)> ValidateWarehouseAsync(
        int? warehouseId,
        bool hasInventoryItemLines,
        int companyId,
        CancellationToken cancellationToken)
    {
        if (!hasInventoryItemLines)
        {
            return (true, null);
        }

        if (!warehouseId.HasValue || warehouseId.Value <= 0)
        {
            return (false, "Warehouse is required for bills with inventory items.");
        }

        var exists = await _unitOfWork.Repository<Warehouse>()
            .Query()
            .AnyAsync(
                w => w.Id == warehouseId.Value && w.CompanyId == companyId && w.IsActive,
                cancellationToken);

        return exists
            ? (true, null)
            : (false, "Selected warehouse is invalid or inactive.");
    }

    private async Task<(
        bool Success,
        string? Message,
        int PayableAccountId,
        int InputTaxAccountId,
        int InventoryAccountId,
        int WithholdingTaxAccountId,
        int IncomeTax236GAccountId)> ResolvePostingAccountsAsync(
        int companyId,
        decimal withholdingTaxAmount,
        decimal incomeTax236GAmount,
        CancellationToken cancellationToken)
    {
        var payable = await GetAccountIdAsync(companyId, AccountsPayable, cancellationToken);
        var inputTax = await GetAccountIdAsync(companyId, PrepaidSalesTax, cancellationToken);
        var inventory = await GetAccountIdAsync(companyId, InventoryAsset, cancellationToken);
        int? withholdingTax = null;
        int? incomeTax236G = null;

        if (withholdingTaxAmount > 0m)
        {
            withholdingTax = await GetAccountIdAsync(companyId, IncomeTaxVendorWithholding, cancellationToken);

            if (withholdingTax is null)
            {
                return (
                    false,
                    $"Chart of account {IncomeTaxVendorWithholding} (Income Tax - Vendor W/H Tax) not found.",
                    0,
                    0,
                    0,
                    0,
                    0);
            }
        }

        if (incomeTax236GAmount > 0m)
        {
            incomeTax236G = await GetAccountIdAsync(companyId, IncomeTax236G, cancellationToken);

            if (incomeTax236G is null)
            {
                return (
                    false,
                    $"Chart of account {IncomeTax236G} (Income Tax u/s 236G) not found.",
                    0,
                    0,
                    0,
                    0,
                    0);
            }
        }

        if (payable is null)
        {
            return (false, $"Chart of account {AccountsPayable} (Account Payable) not found.", 0, 0, 0, 0, 0);
        }

        if (inputTax is null)
        {
            return (false, $"Chart of account {PrepaidSalesTax} (Pre Paid Sales Tax) not found.", 0, 0, 0, 0, 0);
        }

        if (inventory is null)
        {
            return (false, $"Chart of account {InventoryAsset} (Inventory Asset) not found.", 0, 0, 0, 0, 0);
        }

        return (
            true,
            null,
            payable.Value,
            inputTax.Value,
            inventory.Value,
            withholdingTax ?? 0,
            incomeTax236G ?? 0);
    }

    private static void AddJournalLine(
        ICollection<JournalEntryLine> lines,
        int accountId,
        decimal debit,
        decimal credit,
        string memo)
    {
        debit = Math.Round(debit, 2);
        credit = Math.Round(credit, 2);

        if (debit == 0m && credit == 0m)
        {
            return;
        }

        lines.Add(new JournalEntryLine
        {
            ChartOfAccountId = accountId,
            Debit = debit,
            Credit = credit,
            Memo = memo
        });
    }

    private async Task<int?> GetAccountIdAsync(
        int companyId,
        string accountNumber,
        CancellationToken cancellationToken)
    {
        return await _unitOfWork.Repository<ChartOfAccount>()
            .Query()
            .Where(a => a.CompanyId == companyId && a.AccountNumber == accountNumber && a.IsActive)
            .Select(a => (int?)a.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<string> GenerateNextJournalEntryNumberAsync(
        int companyId,
        CancellationToken cancellationToken)
    {
        var prefix = AppConstants.JournalEntryNumberPrefix;

        var numbers = await _unitOfWork.Repository<JournalEntry>()
            .Query()
            .Where(j => j.CompanyId == companyId && j.EntryNumber.StartsWith(prefix))
            .Select(j => j.EntryNumber)
            .ToListAsync(cancellationToken);

        var max = 0;
        foreach (var number in numbers)
        {
            var match = JournalEntryNumberRegex().Match(number);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var seq))
            {
                max = Math.Max(max, seq);
            }
        }

        return $"{prefix}{(max + 1):D4}";
    }

    private static VendorBillActionResult ToActionError(VendorBillSaveResult error) =>
        new(error.Success, error.Message, null);

    private bool TryGetCompanyId(out int companyId, out VendorBillSaveResult? error)
    {
        if (!_currentCompany.CompanyId.HasValue)
        {
            companyId = 0;
            error = new VendorBillSaveResult(
                false,
                "No company is selected. Please choose a company from the top navbar.",
                null);
            return false;
        }

        companyId = _currentCompany.CompanyId.Value;
        error = null;
        return true;
    }

    private static IQueryable<VendorBill> ApplyOrdering(IQueryable<VendorBill> query, DataTableRequest request)
    {
        var desc = string.Equals(request.OrderDirection, "desc", StringComparison.OrdinalIgnoreCase);

        return request.OrderColumn switch
        {
            0 => desc ? query.OrderByDescending(b => b.BillNumber) : query.OrderBy(b => b.BillNumber),
            1 => desc ? query.OrderByDescending(b => b.RefNo) : query.OrderBy(b => b.RefNo),
            2 => desc ? query.OrderByDescending(b => b.Vendor.VendorName) : query.OrderBy(b => b.Vendor.VendorName),
            3 => desc ? query.OrderByDescending(b => b.BillDate) : query.OrderBy(b => b.BillDate),
            4 => desc ? query.OrderByDescending(b => b.NetAmount) : query.OrderBy(b => b.NetAmount),
            5 => query.OrderBy(b => b.BillDate),
            6 => desc ? query.OrderByDescending(b => b.Status) : query.OrderBy(b => b.Status),
            _ => desc ? query.OrderByDescending(b => b.BillDate) : query.OrderBy(b => b.BillDate)
        };
    }

    private async Task<VendorBillSaveResult?> ValidateQuickBooksRefNoAsync(
        int companyId,
        string? refNo,
        int? excludeBillId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refNo))
        {
            return null;
        }

        var normalized = refNo.Trim();
        var duplicate = await _unitOfWork.Repository<VendorBill>()
            .Query()
            .AnyAsync(
                b => b.CompanyId == companyId
                     && b.RefNo == normalized
                     && (!excludeBillId.HasValue || b.Id != excludeBillId.Value),
                cancellationToken);

        if (duplicate)
        {
            return new VendorBillSaveResult(
                false,
                $"Reference / QuickBooks bill number '{normalized}' is already used on another vendor bill.",
                null);
        }

        return null;
    }

    private sealed record VendorBillAmounts(
        decimal TaxAmount,
        decimal WithholdingTaxRate,
        decimal WithholdingTaxAmount,
        decimal IncomeTax236GRate,
        decimal IncomeTax236GAmount,
        decimal NetAmount);

    private static VendorBillAmounts CalculateBillAmounts(
        int companyId,
        decimal subTotal,
        decimal taxableSubTotal,
        decimal taxRate,
        VendorBillSaveRequest request)
    {
        var taxAmount = Math.Round(taxableSubTotal * Math.Max(0m, taxRate) / 100m, 2);

        if (!PurchaseWithholdingTaxLayout.SupportsPurchaseWithholdingTax(companyId))
        {
            return new VendorBillAmounts(
                taxAmount,
                0m,
                0m,
                0m,
                0m,
                Math.Round(subTotal + taxAmount, 2));
        }

        var billGrossAmount = Math.Round(subTotal + taxAmount, 2);
        var withholdingTaxRate = Math.Max(0m, request.WithholdingTaxRate ?? 0m);
        var withholdingTaxAmount = withholdingTaxRate > 0m
            ? PurchaseWithholdingTaxLayout.SuggestWithholdingTaxAmount(billGrossAmount, withholdingTaxRate)
            : Math.Max(0m, Math.Round(request.WithholdingTaxAmount ?? 0m, 2));
        var incomeTax236GRate = Math.Max(0m, request.IncomeTax236GRate ?? 0m);
        var incomeTax236GAmount = Math.Max(0m, Math.Round(request.IncomeTax236GAmount ?? 0m, 2));
        var netAmount = Math.Round(billGrossAmount - withholdingTaxAmount - incomeTax236GAmount, 2);

        return new VendorBillAmounts(
            taxAmount,
            withholdingTaxRate,
            withholdingTaxAmount,
            incomeTax236GRate,
            incomeTax236GAmount,
            netAmount);
    }

    private static decimal ResolveBillTaxRate(decimal? requestTaxRate, decimal vendorDefaultTaxRate)
    {
        if (vendorDefaultTaxRate > 0m)
        {
            return vendorDefaultTaxRate;
        }

        if (requestTaxRate is > 0m)
        {
            return requestTaxRate.Value;
        }

        return 18m;
    }

    private async Task RecalculateItemStockFromTransactionsAsync(
        int companyId,
        IReadOnlyList<int> itemIds,
        DateTime now,
        string userName,
        CancellationToken cancellationToken)
    {
        if (itemIds.Count == 0)
        {
            return;
        }

        var items = await _unitOfWork.Repository<Item>()
            .Query(asNoTracking: false)
            .Where(i => i.CompanyId == companyId && itemIds.Contains(i.Id))
            .ToListAsync(cancellationToken);

        var stockByItemId = await BuildStockByItemIdAsync(companyId, itemIds, cancellationToken);

        foreach (var item in items)
        {
            item.CurrentStock = stockByItemId.GetValueOrDefault(item.Id);
            item.UpdatedAt = now;
            item.UpdatedBy = userName;
            _unitOfWork.Repository<Item>().Update(item);
        }
    }

    private sealed class BillInventoryContext
    {
        private readonly Dictionary<string, decimal> _soldByStackLot;

        public BillInventoryContext(Dictionary<string, decimal> soldByStackLot)
        {
            _soldByStackLot = soldByStackLot;
        }

        public decimal GetSoldQuantity(VendorBillLine line) =>
            line.ItemId is > 0
                ? Math.Min(
                    Math.Round(line.Quantity, 2),
                    GetSoldQuantity(line.ItemId.Value, line.StackNo, line.LotNo))
                : 0m;

        public decimal GetSoldQuantity(int itemId, string? stackNo, string? lotNo) =>
            _soldByStackLot.GetValueOrDefault(BillLineStockKey(itemId, stackNo, lotNo));
    }

    private async Task<BillInventoryContext?> GetBillInventoryContextAsync(
        int companyId,
        int billId,
        DateTime billDate,
        IReadOnlyList<VendorBillLine> lines,
        CancellationToken cancellationToken)
    {
        var itemIds = lines
            .Where(l => l.ItemId is > 0)
            .Select(l => l.ItemId!.Value)
            .Distinct()
            .ToList();

        if (itemIds.Count == 0)
        {
            return null;
        }

        var asOfDate = billDate.Date;

        // Sold qty is stack/lot specific so unsold opening stacks are not marked locked.
        var sales = await _unitOfWork.Repository<SalesInvoiceLine>()
            .Query()
            .Where(l => itemIds.Contains(l.ItemId)
                        && l.SalesInvoice.CompanyId == companyId
                        && l.SalesInvoice.Status == InvoiceStatus.Posted)
            .Select(l => new
            {
                l.ItemId,
                l.StackNo,
                l.LotNo,
                l.Quantity,
                l.SalesInvoice.InvoiceType
            })
            .ToListAsync(cancellationToken);

        var soldByStackLot = sales
            .GroupBy(l => BillLineStockKey(l.ItemId, l.StackNo, l.LotNo))
            .ToDictionary(
                g => g.Key,
                g => Math.Round(
                    g.Sum(x => x.InvoiceType == InvoiceType.CreditNote ? -x.Quantity : x.Quantity),
                    2),
                StringComparer.OrdinalIgnoreCase);

        // Earlier purchases on the same stack are sold first. Later bills (or a re-entered
        // bill after delete) must not inherit those sales or leftover stock-in cannot revert.
        var earlierPurchases = await _unitOfWork.Repository<VendorBillLine>()
            .Query()
            .Where(l => l.ItemId.HasValue
                        && itemIds.Contains(l.ItemId.Value)
                        && l.VendorBill.CompanyId == companyId
                        && l.VendorBill.Id != billId
                        && (l.VendorBill.BillDate < asOfDate
                            || (l.VendorBill.BillDate == asOfDate && l.VendorBill.Id < billId))
                        && (l.VendorBill.Status == BillStatus.Approved
                            || l.VendorBill.BillNumber == AppConstants.OpeningStockBillNumber))
            .Select(l => new
            {
                ItemId = l.ItemId!.Value,
                l.StackNo,
                l.LotNo,
                l.Quantity
            })
            .ToListAsync(cancellationToken);

        var purchasedBeforeByStackLot = earlierPurchases
            .GroupBy(l => BillLineStockKey(l.ItemId, l.StackNo, l.LotNo))
            .ToDictionary(
                g => g.Key,
                g => Math.Round(g.Sum(x => x.Quantity), 2),
                StringComparer.OrdinalIgnoreCase);

        var fifoSold = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in soldByStackLot.Keys
                     .Concat(purchasedBeforeByStackLot.Keys)
                     .Concat(lines
                         .Where(l => l.ItemId is > 0)
                         .Select(l => BillLineStockKey(l.ItemId!.Value, l.StackNo, l.LotNo)))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var sold = Math.Max(0m, soldByStackLot.GetValueOrDefault(key));
            var purchasedBefore = purchasedBeforeByStackLot.GetValueOrDefault(key);
            fifoSold[key] = Math.Max(0m, Math.Round(sold - purchasedBefore, 2));
        }

        return new BillInventoryContext(fifoSold);
    }

    private static bool IsLineSold(VendorBillLine line, BillInventoryContext? context) =>
        context is not null
        && line.ItemId is > 0
        && context.GetSoldQuantity(line) > 0.01m;

    private static bool IsLineEditable(VendorBillLine line, BillInventoryContext? context) =>
        !IsLineSold(line, context);

    private static string BillLineStockKey(int itemId, string? stackNo, string? lotNo) =>
        $"{itemId}|{NormalizeOptional(stackNo).ToUpperInvariant()}|{NormalizeOptional(lotNo).ToUpperInvariant()}";

    private static bool LinesEqual(VendorBillLineSaveRequest request, VendorBillLine existing) =>
        request.ItemId == existing.ItemId
        && Math.Round(request.Quantity, 2) == Math.Round(existing.Quantity, 2)
        && Math.Round(request.Rate, 2) == Math.Round(existing.Rate, 2)
        && Math.Round(request.Cartons, 2) == Math.Round(existing.Cartons, 2)
        && string.Equals(NormalizeOptional(request.Description), NormalizeOptional(existing.Description), StringComparison.Ordinal)
        && string.Equals(NormalizeOptional(request.StackNo), NormalizeOptional(existing.StackNo), StringComparison.Ordinal)
        && string.Equals(NormalizeOptional(request.LotNo), NormalizeOptional(existing.LotNo), StringComparison.Ordinal);

    private static string NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();

    private static bool InventoryDimensionsMatch(string? left, string? right) =>
        string.Equals(NormalizeOptional(left), NormalizeOptional(right), StringComparison.OrdinalIgnoreCase);

    private async Task<Dictionary<int, decimal>> BuildStockByItemIdAsync(
        int companyId,
        IReadOnlyList<int> itemIds,
        CancellationToken cancellationToken)
    {
        return await _unitOfWork.Repository<InventoryTransaction>()
            .Query()
            .Where(t => t.CompanyId == companyId && itemIds.Contains(t.ItemId))
            .GroupBy(t => t.ItemId)
            .Select(g => new
            {
                ItemId = g.Key,
                Stock = g.Sum(t =>
                    t.TransactionType == InventoryTransactionType.StockOut
                        ? -t.Quantity
                        : t.TransactionType == InventoryTransactionType.Adjustment
                            ? t.Quantity
                            : t.Quantity)
            })
            .ToDictionaryAsync(x => x.ItemId, x => Math.Round(x.Stock, 2), cancellationToken);
    }

    [GeneratedRegex(@"^BILL-(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex BillNumberRegex();

    [GeneratedRegex(@"^JE-(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex JournalEntryNumberRegex();
}
