using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PakistanAccountingERP.Application.Common;
using PakistanAccountingERP.Application.DTOs;
using PakistanAccountingERP.Application.Interfaces.Services;
using PakistanAccountingERP.Web.Authorization;
using PakistanAccountingERP.Web.Services;

namespace PakistanAccountingERP.Web.Controllers;

[Authorize]
[RequirePermission("Customers.View")]
public class CustomersController : Controller
{
    private readonly ICustomerService _customerService;

    public CustomersController(ICustomerService customerService)
    {
        _customerService = customerService;
    }

    public IActionResult Index()
    {
        ViewData["BreadcrumbParent"] = "Sales";
        return View();
    }

    public async Task<IActionResult> Ledger(int id, CancellationToken cancellationToken)
    {
        try
        {
            var ledger = await _customerService.GetLedgerAsync(id, cancellationToken);
            if (ledger is null)
            {
                return NotFound();
            }

            ViewData["BreadcrumbParent"] = "Customers";
            ViewData["BreadcrumbParentUrl"] = Url.Action(nameof(Index));
            return View(ledger);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    public async Task<IActionResult> Statement(int id, CancellationToken cancellationToken)
    {
        try
        {
            var customer = await _customerService.GetByIdAsync(id, cancellationToken);
            if (customer is null)
            {
                return NotFound();
            }

            ViewData["BreadcrumbParent"] = "Customers";
            ViewData["BreadcrumbParentUrl"] = Url.Action(nameof(Index));
            ViewBag.Customer = customer;
            return View();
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
[Route("api/customers")]
public class CustomersApiController : ControllerBase
{
    private readonly ICustomerService _customerService;
    private readonly ILedgerShareService _ledgerShareService;
    private readonly ICustomerReceiptAttachmentService _receiptAttachmentService;

    public CustomersApiController(
        ICustomerService customerService,
        ILedgerShareService ledgerShareService,
        ICustomerReceiptAttachmentService receiptAttachmentService)
    {
        _customerService = customerService;
        _ledgerShareService = ledgerShareService;
        _receiptAttachmentService = receiptAttachmentService;
    }

    [HttpGet("datatable")]
    [RequirePermission("Customers.View")]
    public async Task<IActionResult> DataTable(CancellationToken cancellationToken)
    {
        try
        {
            var request = new DataTableRequest(
                Draw: int.TryParse(Request.Query["draw"], out var draw) ? draw : 0,
                Start: int.TryParse(Request.Query["start"], out var start) ? start : 0,
                Length: int.TryParse(Request.Query["length"], out var length) ? length : 10,
                SearchValue: Request.Query["search[value]"],
                OrderColumn: int.TryParse(Request.Query["order[0][column]"], out var col) ? col : 1,
                OrderDirection: Request.Query["order[0][dir]"].ToString());

            var result = await _customerService.GetDataTableAsync(
                request,
                Request.Query["sector"],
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

    [HttpGet("whatsapp-sent")]
    [RequirePermission("Customers.View")]
    public IActionResult WhatsAppSent()
    {
        return Ok(new { numbers = WhatsAppSentStore.GetNumbers() });
    }

    [HttpPost("whatsapp-sent")]
    [RequirePermission("Customers.View")]
    public IActionResult MarkWhatsAppSent([FromBody] WhatsAppSentRequest? request)
    {
        if (request?.Numbers is null || request.Numbers.Count == 0)
        {
            return BadRequest(new { message = "No WhatsApp numbers to save." });
        }

        WhatsAppSentStore.AddNumbers(request.Numbers);
        return Ok(new { numbers = WhatsAppSentStore.GetNumbers() });
    }

    [HttpGet("whatsapp-audience")]
    [RequirePermission("Customers.View")]
    public async Task<IActionResult> WhatsAppAudience(
        [FromQuery] string? sector,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _customerService.GetWhatsAppAudienceAsync(sector, cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("whatsapp-broadcast")]
    [RequirePermission("Customers.View")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> WhatsAppBroadcast(
        [FromBody] CustomerWhatsAppBroadcastRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid request body." });
        }

        try
        {
            var result = await _customerService.BroadcastWhatsAppAsync(request, cancellationToken);
            if (result.Success && result.Mobiles is { Count: > 0 } && !string.IsNullOrWhiteSpace(result.GroupName))
            {
                WhatsAppGroupLauncher.Start(result.GroupName, request.Message, result.Mobiles);
            }

            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("whatsapp-status")]
    [RequirePermission("Customers.View")]
    public IActionResult WhatsAppStatus()
    {
        var status = WhatsAppGroupLauncher.ReadStatus();
        if (status is null)
        {
            return Ok(new { state = "idle" });
        }

        return Content(status, "application/json");
    }

    [HttpPost("whatsapp-send")]
    [RequirePermission("Customers.View")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> WhatsAppSend(
        [FromBody] CustomerWhatsAppBroadcastRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid request body." });
        }

        var message = request.Message?.Trim() ?? string.Empty;
        if (message.Length == 0)
        {
            return BadRequest(new { message = "Enter the WhatsApp message." });
        }

        if (message.Length > 1000)
        {
            return BadRequest(new { message = "Message cannot be longer than 1000 characters." });
        }

        try
        {
            var audience = await _customerService.GetWhatsAppAudienceAsync(request.Sector, cancellationToken);
            var selectedIds = request.CustomerIds?.Where(id => id > 0).ToHashSet() ?? [];
            var alreadySent = WhatsAppSentStore.GetNumbers().ToHashSet(StringComparer.Ordinal);
            var mobiles = audience.People
                .Where(person => selectedIds.Contains(person.Id))
                .Select(person => PakistanMobileNumber.ToWhatsAppDigits(person.Mobile))
                .Where(digits => digits.Length == 12 && digits.StartsWith("923", StringComparison.Ordinal))
                .Where(digits => !alreadySent.Contains(digits))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (mobiles.Count == 0)
            {
                return BadRequest(new { message = "Tick the remaining customers, then click Add." });
            }

            return Ok(new
            {
                success = true,
                total = mobiles.Count,
                messageText = message,
                numbers = mobiles,
                message = "Sending one by one through WhatsApp on this computer."
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("whatsapp-send-status")]
    [RequirePermission("Customers.View")]
    public IActionResult WhatsAppSendStatus()
    {
        var status = WhatsAppSendLauncher.ReadStatus();
        if (status is null)
        {
            return Ok(new { state = "idle" });
        }

        return Content(status, "application/json");
    }

    [HttpGet("whatsapp-connection")]
    [RequirePermission("Customers.View")]
    public IActionResult WhatsAppConnection()
    {
        if (IsSameMachineRequest())
        {
            WhatsAppSendLauncher.EnsureListener();
            return Ok(WhatsAppSendLauncher.ReadConnection());
        }

        return Ok(new
        {
            channel = "client",
            ready = false,
            localHelper = false,
            localRequest = false,
            message = "Connect your phone to WhatsApp Web on this computer, then start the WhatsApp helper on this computer."
        });
    }

    [HttpPost("whatsapp-helper-start")]
    [RequirePermission("Customers.View")]
    [IgnoreAntiforgeryToken]
    public IActionResult WhatsAppHelperStart()
    {
        if (!IsSameMachineRequest())
        {
            return Ok(new
            {
                started = false,
                localRequest = false,
                message = "Start the WhatsApp helper on this computer, then connect your phone to WhatsApp Web."
            });
        }

        var started = WhatsAppSendLauncher.EnsureListener();
        return Ok(new
        {
            started,
            localRequest = true,
            message = started
                ? "WhatsApp helper is ready on this computer."
                : "Could not start the WhatsApp helper on this computer."
        });
    }

    [HttpGet("whatsapp-relay-connection")]
    [RequirePermission("Customers.View")]
    public IActionResult WhatsAppRelayConnection()
    {
        return Ok(WhatsAppHelperRelay.ReadConnection(CurrentUserId()));
    }

    [HttpPost("whatsapp-relay-send")]
    [RequirePermission("Customers.View")]
    [IgnoreAntiforgeryToken]
    public IActionResult WhatsAppRelaySend([FromBody] WhatsAppRelaySendRequest? request)
    {
        var message = request?.Message?.Trim() ?? string.Empty;
        var numbers = request?.Numbers?
            .Select(number => new string((number ?? string.Empty).Where(char.IsDigit).ToArray()))
            .Where(number => number.Length == 12 && number.StartsWith("923", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList() ?? [];

        if (message.Length == 0 || numbers.Count == 0)
        {
            return BadRequest(new { message = "No message or customers to send." });
        }

        if (!WhatsAppHelperRelay.QueueJob(CurrentUserId(), message, numbers, out var error))
        {
            return BadRequest(new { message = error });
        }

        return Ok(new { success = true, message = "Sending one by one through WhatsApp on this computer." });
    }

    [HttpGet("whatsapp-relay-status")]
    [RequirePermission("Customers.View")]
    public IActionResult WhatsAppRelayStatus()
    {
        return Content(WhatsAppHelperRelay.ReadStatus(CurrentUserId()), "application/json");
    }

    [HttpGet("whatsapp-helper")]
    [RequirePermission("Customers.View")]
    public IActionResult WhatsAppHelperDownload()
    {
        var proto = Request.Headers["X-Forwarded-Proto"].FirstOrDefault() ?? Request.Scheme;
        var host = Request.Headers["X-Forwarded-Host"].FirstOrDefault() ?? Request.Host.Value;
        var origin = $"{proto}://{host}";
        var token = WhatsAppHelperRelay.IssueToken(CurrentUserId());
        var bat = "@echo off\r\n" +
                  "setlocal\r\n" +
                  "set \"ERP=" + origin + "\"\r\n" +
                  "set \"TOKEN=" + token + "\"\r\n" +
                  "set \"DIR=%LOCALAPPDATA%\\PakistanAccountingERP\\whatsapp-group\"\r\n" +
                  "if not exist \"%DIR%\" mkdir \"%DIR%\"\r\n" +
                  "powershell -NoProfile -ExecutionPolicy Bypass -Command \"Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*send-one-by-one.ps1*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }\"\r\n" +
                  "powershell -NoProfile -ExecutionPolicy Bypass -Command \"Invoke-WebRequest -Uri '%ERP%/whatsapp/send-one-by-one.ps1' -Headers @{ 'ngrok-skip-browser-warning' = '1' } -OutFile '%DIR%\\send-one-by-one.ps1'\"\r\n" +
                  "if errorlevel 1 (\r\n" +
                  "  echo Could not download the WhatsApp helper from %ERP%.\r\n" +
                  "  pause\r\n" +
                  "  exit /b 1\r\n" +
                  ")\r\n" +
                  "> \"%DIR%\\helper-erp.txt\" echo %ERP%\r\n" +
                  "> \"%DIR%\\helper-token.txt\" echo %TOKEN%\r\n" +
                  "start \"\" powershell -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File \"%DIR%\\send-one-by-one.ps1\" -Listen\r\n" +
                  "echo WhatsApp helper started on this computer.\r\n" +
                  "echo Connect your phone to WhatsApp Web, then return to the ERP and click Send.\r\n" +
                  "timeout /t 4 >nul\r\n";
        return File(System.Text.Encoding.ASCII.GetBytes(bat), "application/octet-stream", "start-whatsapp-helper.bat");
    }

    private string CurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.Identity?.Name ?? "unknown";

    [HttpGet("{id:int}")]
    [RequirePermission("Customers.View")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        try
        {
            var customer = await _customerService.GetByIdAsync(id, cancellationToken);
            return customer is null ? NotFound() : Ok(customer);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("next-buyer-id")]
    [RequirePermission("Customers.Create")]
    public async Task<IActionResult> NextBuyerId(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _customerService.GenerateNextBuyerIdAsync(cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost]
    [RequirePermission("Customers.Create")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Create(
        [FromBody] CustomerSaveRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new CustomerSaveResult(false, "Invalid request body.", null));
        }

        try
        {
            var result = await _customerService.CreateAsync(request, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (Exception ex)
        {
            return BadRequest(new CustomerSaveResult(false, ex.Message, null));
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("Customers.Edit")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Update(
        int id,
        [FromBody] CustomerSaveRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new CustomerSaveResult(false, "Invalid request body.", null));
        }

        request.Id = id;

        try
        {
            var result = await _customerService.UpdateAsync(request, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (Exception ex)
        {
            return BadRequest(new CustomerSaveResult(false, ex.Message, null));
        }
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("Customers.Delete")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _customerService.DeleteAsync(id, cancellationToken);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new CustomerSaveResult(false, ex.Message, null));
        }
    }

    [HttpGet("{id:int}/ledger")]
    [RequirePermission("Customers.View")]
    public async Task<IActionResult> Ledger(int id, CancellationToken cancellationToken)
    {
        try
        {
            var ledger = await _customerService.GetLedgerAsync(id, cancellationToken);
            return ledger is null ? NotFound() : Ok(ledger);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}/statement")]
    [RequirePermission("Customers.View")]
    public async Task<IActionResult> Statement(
        int id,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        CancellationToken cancellationToken)
    {
        var fromDate = from ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var toDate = to ?? DateTime.Today;

        if (toDate < fromDate)
        {
            return BadRequest(new { message = "End date must be on or after start date." });
        }

        try
        {
            var statement = await _customerService.GetStatementAsync(id, fromDate, toDate, cancellationToken);
            return statement is null ? NotFound() : Ok(statement);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}/ledger-share-info")]
    [RequirePermission("Customers.View")]
    public async Task<IActionResult> LedgerShareInfo(
        int id,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        CancellationToken cancellationToken)
    {
        try
        {
            var info = await _ledgerShareService.GetCustomerShareInfoAsync(id, from, to, cancellationToken);
            return info is null ? NotFound() : Ok(info);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}/ledger-pdf")]
    [RequirePermission("Customers.View")]
    public async Task<IActionResult> LedgerPdf(
        int id,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] bool urdu = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var pdf = await _ledgerShareService.GetCustomerLedgerPdfAsync(id, from, to, urdu, cancellationToken);
            if (pdf is null)
            {
                return NotFound();
            }

            var fileName = urdu ? $"customer-ledger-{id}-ur.pdf" : $"customer-ledger-{id}.pdf";
            return File(pdf, "application/pdf", fileName);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/ledger-email")]
    [RequirePermission("Customers.View")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> LedgerEmail(
        int id,
        [FromBody] LedgerEmailShareRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid request body." });
        }

        try
        {
            var result = await _ledgerShareService.SendCustomerLedgerEmailAsync(id, request, cancellationToken);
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

    /// <summary>View/download receipt cheque or bank-transfer documents while reconciling customer ledger.</summary>
    [HttpGet("receipt-attachments/{attachmentId:int}/download")]
    [RequirePermission("Customers.View")]
    public async Task<IActionResult> DownloadReceiptAttachment(
        int attachmentId,
        [FromQuery] bool download = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var file = await _receiptAttachmentService.DownloadAsync(attachmentId, cancellationToken);
            if (file is null)
            {
                return NotFound();
            }

            if (download)
            {
                return File(file.Content, file.ContentType, file.FileName);
            }

            Response.Headers.ContentDisposition = $"inline; filename=\"{file.FileName}\"";
            return File(file.Content, file.ContentType);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private bool IsSameMachineRequest()
    {
        var forwarded = HttpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            var first = forwarded.Split(',')[0].Trim();
            if (System.Net.IPAddress.TryParse(first, out var forwardedIp) && !System.Net.IPAddress.IsLoopback(forwardedIp))
            {
                return false;
            }
        }

        var remote = HttpContext.Connection.RemoteIpAddress;
        if (remote is null || System.Net.IPAddress.IsLoopback(remote))
        {
            return true;
        }

        if (remote.IsIPv4MappedToIPv6)
        {
            remote = remote.MapToIPv4();
        }

        foreach (var address in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
        {
            var local = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
            if (local.Equals(remote))
            {
                return true;
            }
        }

        return false;
    }
}
