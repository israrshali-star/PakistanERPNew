using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PakistanAccountingERP.Application.Common;
using PakistanAccountingERP.Application.DTOs;
using PakistanAccountingERP.Application.Interfaces;
using PakistanAccountingERP.Application.Interfaces.Services;
using PakistanAccountingERP.Web.Authorization;

namespace PakistanAccountingERP.Web.Controllers;

[Authorize]
[RequirePermission("Sales.View")]
public class SalesInvoicesController : Controller
{
    private readonly ISalesInvoiceService _salesInvoiceService;
    private readonly ICurrentUserService _currentUser;

    public SalesInvoicesController(
        ISalesInvoiceService salesInvoiceService,
        ICurrentUserService currentUser)
    {
        _salesInvoiceService = salesInvoiceService;
        _currentUser = currentUser;
    }

    public IActionResult Index()
    {
        ViewData["BreadcrumbParent"] = "Sales";
        return View();
    }

    [RequirePermission("Sales.Create")]
    public IActionResult Create()
    {
        ViewData["BreadcrumbParent"] = "Sales";
        ViewData["BreadcrumbParentUrl"] = Url.Action(nameof(Index));
        return View();
    }

    [RequirePermission("Sales.Create")]
    public async Task<IActionResult> Copy(int id, CancellationToken cancellationToken)
    {
        try
        {
            var invoice = await _salesInvoiceService.GetDetailAsync(id, cancellationToken);
            if (invoice is null)
            {
                return NotFound();
            }

            if (invoice.Status == Domain.Enums.InvoiceStatus.Draft)
            {
                return RedirectToAction(nameof(Edit), new { id });
            }

            ViewData["BreadcrumbParent"] = "Sales";
            ViewData["BreadcrumbParentUrl"] = Url.Action(nameof(Index));
            ViewData["IsCopy"] = true;
            ViewData["CopyFromNumber"] = invoice.InvoiceNumber;
            return View("Create", invoice);
        }
        catch (InvalidOperationException)
        {
            return BadRequest("Select a company first.");
        }
    }

    [RequirePermission("Sales.Edit")]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        try
        {
            var invoice = await _salesInvoiceService.GetDetailAsync(id, cancellationToken);
            if (invoice is null)
            {
                return NotFound();
            }

            var isSuperAdmin = _currentUser.Roles.Any(r =>
                string.Equals(r, "SuperAdmin", StringComparison.OrdinalIgnoreCase));
            if (invoice.Status == Domain.Enums.InvoiceStatus.Cancelled
                || (invoice.Status != Domain.Enums.InvoiceStatus.Draft && !isSuperAdmin))
            {
                TempData["Error"] = invoice.Status == Domain.Enums.InvoiceStatus.Posted
                    ? "Only a SuperAdmin can edit a posted invoice."
                    : "Only draft invoices can be edited.";
                return RedirectToAction(nameof(Details), new { id });
            }

            ViewData["BreadcrumbParent"] = "Sales";
            ViewData["BreadcrumbParentUrl"] = Url.Action(nameof(Index));
            ViewData["EditInvoiceId"] = id;
            return View("Create", invoice);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        try
        {
            var invoice = await _salesInvoiceService.GetDetailAsync(id, cancellationToken);
            if (invoice is null)
            {
                return NotFound();
            }

            ViewData["BreadcrumbParent"] = "Sales";
            ViewData["BreadcrumbParentUrl"] = Url.Action(nameof(Index));
            Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
            return View(invoice);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }
}

[Authorize]
[ApiController]
[Route("api/sales-invoices")]
public class SalesInvoicesApiController : ControllerBase
{
    private const long MaxAttachmentUploadBytes = 15 * 1024 * 1024;

    private readonly ISalesInvoiceService _salesInvoiceService;
    private readonly ISalesInvoiceAttachmentService _attachmentService;
    private readonly IStackLotInventoryService _stackLotInventory;
    private readonly ISalesInvoicePdfService _salesInvoicePdfService;
    private readonly ITradeInvoicePdfService _tradeInvoicePdfService;
    private readonly IDeliveryChallanPdfService _deliveryChallanPdfService;
    private readonly ICurrentCompanyService _currentCompany;
    private readonly IInvoiceShareService _invoiceShareService;

    public SalesInvoicesApiController(
        ISalesInvoiceService salesInvoiceService,
        ISalesInvoiceAttachmentService attachmentService,
        IStackLotInventoryService stackLotInventory,
        ISalesInvoicePdfService salesInvoicePdfService,
        ITradeInvoicePdfService tradeInvoicePdfService,
        IDeliveryChallanPdfService deliveryChallanPdfService,
        ICurrentCompanyService currentCompany,
        IInvoiceShareService invoiceShareService)
    {
        _salesInvoiceService = salesInvoiceService;
        _attachmentService = attachmentService;
        _stackLotInventory = stackLotInventory;
        _salesInvoicePdfService = salesInvoicePdfService;
        _tradeInvoicePdfService = tradeInvoicePdfService;
        _deliveryChallanPdfService = deliveryChallanPdfService;
        _currentCompany = currentCompany;
        _invoiceShareService = invoiceShareService;
    }

    [HttpGet("submitted-for-print")]
    [RequirePermission("Sales.View")]
    public async Task<IActionResult> SubmittedForPrint(
        [FromQuery] string? buyerName,
        [FromQuery] string? invoiceNumber,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        CancellationToken cancellationToken)
    {
        try
        {
            var companyId = _currentCompany.GetRequiredCompanyId();
            if (!TradeInvoiceLayout.SupportsBulkInvoicePrint(companyId))
            {
                return Ok(Array.Empty<SubmittedInvoicePrintListItemDto>());
            }

            return Ok(await _salesInvoiceService.GetSubmittedInvoicesForPrintAsync(
                buyerName,
                invoiceNumber,
                fromDate,
                toDate,
                cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("bulk-pdf")]
    [RequirePermission("Sales.View")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> BulkPdf(
        [FromBody] SalesInvoiceBulkPdfRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null || request.InvoiceIds is null || request.InvoiceIds.Count == 0)
        {
            return BadRequest(new { message = "Select at least one invoice to print." });
        }

        try
        {
            var result = await _salesInvoiceService.GenerateBulkInvoicePdfAsync(
                request.InvoiceIds,
                cancellationToken);

            if (!result.Success || result.PdfBytes is null)
            {
                return BadRequest(new { message = result.Message ?? "Could not generate PDF." });
            }

            return File(result.PdfBytes, "application/pdf", result.FileName ?? "invoices.pdf");
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("datatable")]
    [RequirePermission("Sales.View")]
    public async Task<IActionResult> DataTable(CancellationToken cancellationToken)
    {
        try
        {
            var request = new DataTableRequest(
                Draw: int.TryParse(Request.Query["draw"], out var draw) ? draw : 0,
                Start: int.TryParse(Request.Query["start"], out var start) ? start : 0,
                Length: int.TryParse(Request.Query["length"], out var length) ? length : 10,
                SearchValue: Request.Query["search[value]"],
                OrderColumn: int.TryParse(Request.Query["order[0][column]"], out var col) ? col : 2,
                OrderDirection: Request.Query["order[0][dir]"].ToString());

            DateTime? fromDate = DateTime.TryParse(Request.Query["fromDate"], out var from) ? from.Date : null;
            DateTime? toDate = DateTime.TryParse(Request.Query["toDate"], out var to) ? to.Date : null;
            var customerName = Request.Query["customerName"].ToString();
            var invoiceNumber = Request.Query["invoiceNumber"].ToString();

            var result = await _salesInvoiceService.GetDataTableAsync(
                request,
                fromDate,
                toDate,
                customerName,
                invoiceNumber,
                cancellationToken);
            return Ok(new
            {
                draw = result.Draw,
                recordsTotal = result.RecordsTotal,
                recordsFiltered = result.RecordsFiltered,
                data = result.Data
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("next-invoice-number")]
    [RequirePermission("Sales.Create")]
    public async Task<IActionResult> NextInvoiceNumber(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _salesInvoiceService.GenerateNextInvoiceNumberAsync(cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("customers")]
    [RequirePermission("Sales.Create")]
    public async Task<IActionResult> Customers(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _salesInvoiceService.GetCustomerLookupsAsync(cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("stack-availability")]
    [RequirePermission("Sales.Create")]
    public async Task<IActionResult> StackAvailability(
        [FromQuery] int itemId,
        [FromQuery] string? stackNo,
        [FromQuery] string? lotNo,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (itemId <= 0)
            {
                return BadRequest(new { message = "Item is required." });
            }

            var availability = await _stackLotInventory.GetAvailabilityAsync(
                itemId,
                stackNo,
                lotNo,
                excludeInvoiceId: null,
                cancellationToken);

            return availability is null ? NotFound() : Ok(availability);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("items")]
    [RequirePermission("Sales.Create")]
    public async Task<IActionResult> Items(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _salesInvoiceService.GetItemLookupsAsync(cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("tax-rates")]
    [RequirePermission("Sales.Create")]
    public async Task<IActionResult> TaxRates(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _salesInvoiceService.GetTaxRatesAsync(cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Sales.View")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        try
        {
            var invoice = await _salesInvoiceService.GetDetailAsync(id, cancellationToken);
            return invoice is null ? NotFound() : Ok(invoice);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/post")]
    [RequirePermission("Sales.Edit")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Post(int id, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _salesInvoiceService.PostAsync(id, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new SalesInvoiceActionResult(false, ex.Message, null));
        }
    }

    [HttpPost("{id:int}/lines/{lineId:int}/stack")]
    [RequirePermission("Sales.View")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> CorrectLineStack(
        int id,
        int lineId,
        [FromBody] CorrectInvoiceLineStackRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.StackNo))
        {
            return BadRequest(new SalesInvoiceActionResult(false, "Enter the stack number.", null));
        }

        try
        {
            var result = await _salesInvoiceService.CorrectLineStackAsync(
                id,
                lineId,
                request.StackNo,
                cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new SalesInvoiceActionResult(false, ex.Message, null));
        }
    }

    [HttpPost("{id:int}/cancel")]
    [RequirePermission("Sales.Edit")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Cancel(int id, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _salesInvoiceService.CancelAsync(id, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new SalesInvoiceActionResult(false, ex.Message, null));
        }
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("Sales.Delete")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _salesInvoiceService.DeleteAsync(id, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new SalesInvoiceActionResult(false, ex.Message, null));
        }
    }

    [HttpGet("{id:int}/fbr-payload")]
    [RequirePermission("Sales.Edit")]
    public async Task<IActionResult> FbrPayload(int id, CancellationToken cancellationToken)
    {
        try
        {
            var preview = await _salesInvoiceService.GetFbrPayloadPreviewAsync(id, cancellationToken);
            if (preview is null)
            {
                return BadRequest(new { message = "FBR payload is not available for this invoice." });
            }

            return Ok(preview);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}/delivery-challan-pdf")]
    [RequirePermission("Sales.View")]
    public async Task<IActionResult> DeliveryChallanPdf(
        int id,
        [FromQuery] bool urdu = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var useUrdu = urdu && TradeInvoiceLayout.SupportsUrduLedger(_currentCompany.GetRequiredCompanyId());
            var printData = await _salesInvoiceService.GetDeliveryChallanDataAsync(
                id,
                cancellationToken,
                useUrdu);
            if (printData is null)
            {
                return NotFound();
            }

            var pdfBytes = _deliveryChallanPdfService.GeneratePdf(printData);
            var fileName = $"DC-{printData.InvoiceNumber}.pdf".Replace('/', '-');
            return File(pdfBytes, "application/pdf", fileName);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}/pdf")]
    [RequirePermission("Sales.View")]
    public async Task<IActionResult> Pdf(
        int id,
        [FromQuery] bool urdu = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var companyId = _currentCompany.GetRequiredCompanyId();
            var useUrdu = urdu && TradeInvoiceLayout.SupportsUrduLedger(companyId);
            if (companyId == TradeInvoiceLayout.TradeInvoiceCompanyId)
            {
                var tradeData = await _salesInvoiceService.GetTradeInvoicePrintDataAsync(
                    id,
                    cancellationToken,
                    useUrdu);
                if (tradeData is null)
                {
                    return BadRequest(new { message = "PDF is available only for posted invoices." });
                }

                var tradePdfBytes = _tradeInvoicePdfService.GeneratePdf(tradeData);
                var tradeFileName = $"{tradeData.InvoiceNumber}.pdf".Replace('/', '-');
                return File(tradePdfBytes, "application/pdf", tradeFileName);
            }

            var printData = await _salesInvoiceService.GetPrintDataAsync(id, cancellationToken);
            if (printData is null)
            {
                return BadRequest(new { message = "PDF is available only after FBR submission." });
            }

            var pdfBytes = _salesInvoicePdfService.GeneratePdf(printData);
            var fileName = $"{printData.InvoiceNumber}.pdf".Replace('/', '-');
            return File(pdfBytes, "application/pdf", fileName);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}/share-info")]
    [RequirePermission("Sales.View")]
    public async Task<IActionResult> ShareInfo(int id, CancellationToken cancellationToken)
    {
        try
        {
            var info = await _invoiceShareService.GetShareInfoAsync(id, cancellationToken);
            return info is null ? NotFound() : Ok(info);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/email")]
    [RequirePermission("Sales.View")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> EmailInvoice(
        int id,
        [FromBody] SalesInvoiceEmailShareRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid request body." });
        }

        try
        {
            var result = await _invoiceShareService.SendEmailAsync(id, request, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(new { message = result.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/email-challan")]
    [RequirePermission("Sales.View")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> EmailDeliveryChallan(
        int id,
        [FromBody] SalesInvoiceChallanEmailShareRequest? request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _invoiceShareService.SendDeliveryChallanEmailAsync(
                id,
                request ?? new SalesInvoiceChallanEmailShareRequest(null, null),
                cancellationToken);
            return result.Success ? Ok(result) : BadRequest(new { message = result.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("submit-all-fbr")]
    [RequirePermission("Sales.Edit")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> SubmitAllFbr(
        [FromBody] SalesInvoiceBulkFbrRequest? request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _salesInvoiceService.SubmitAllPendingToFbrAsync(
                request ?? new SalesInvoiceBulkFbrRequest(),
                cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new SalesInvoiceBulkFbrResult(
                false,
                ex.Message,
                0,
                0,
                0,
                Array.Empty<SalesInvoiceBulkFbrFailure>()));
        }
    }

    [HttpPost("{id:int}/submit-fbr")]
    [RequirePermission("Sales.Edit")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> SubmitFbr(int id, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _salesInvoiceService.SubmitToFbrAsync(id, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new SalesInvoiceActionResult(false, ex.Message, null));
        }
    }

    [HttpPost]
    [RequirePermission("Sales.Create")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Create(
        [FromBody] SalesInvoiceSaveRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new SalesInvoiceSaveResult(false, "Invalid request body.", null));
        }

        try
        {
            var result = await _salesInvoiceService.CreateAsync(request, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new SalesInvoiceSaveResult(false, ex.Message, null));
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("Sales.Edit")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Update(
        int id,
        [FromBody] SalesInvoiceSaveRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new SalesInvoiceSaveResult(false, "Invalid request body.", null));
        }

        request.Id = id;

        try
        {
            var result = await _salesInvoiceService.UpdateAsync(request, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new SalesInvoiceSaveResult(false, ex.Message, null));
        }
    }

    [HttpGet("{id:int}/attachments")]
    [RequirePermission("Sales.View")]
    public async Task<IActionResult> Attachments(int id, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _attachmentService.GetByInvoiceIdAsync(id, cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/attachments")]
    [RequirePermission("Sales.Create")]
    [IgnoreAntiforgeryToken]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxAttachmentUploadBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxAttachmentUploadBytes)]
    public async Task<IActionResult> UploadAttachment(
        int id,
        [FromForm] IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new SalesInvoiceAttachmentSaveResult(false, "Please select a file to upload.", null));
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await _attachmentService.UploadAsync(
                id,
                file.FileName,
                file.ContentType,
                stream,
                file.Length,
                cancellationToken);

            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new SalesInvoiceAttachmentSaveResult(false, ex.Message, null));
        }
    }

    [HttpGet("attachments/{attachmentId:int}/download")]
    [RequirePermission("Sales.View")]
    public async Task<IActionResult> DownloadAttachment(int attachmentId, CancellationToken cancellationToken)
    {
        try
        {
            var file = await _attachmentService.DownloadAsync(attachmentId, cancellationToken);
            if (file is null)
            {
                return NotFound();
            }

            return File(file.Content, file.ContentType, file.FileName);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("attachments/{attachmentId:int}")]
    [RequirePermission("Sales.Edit")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> DeleteAttachment(int attachmentId, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _attachmentService.DeleteAsync(attachmentId, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new SalesInvoiceAttachmentSaveResult(false, ex.Message, null));
        }
    }
}
