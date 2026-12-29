using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PakistanAccountingERP.Web.Services;

namespace PakistanAccountingERP.Web.Controllers;

[AllowAnonymous]
[ApiController]
[Route("api/whatsapp-helper")]
public class WhatsAppHelperController : ControllerBase
{
    [HttpPost("heartbeat")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Heartbeat()
    {
        var body = await ReadBodyAsync();
        if (!WhatsAppHelperRelay.TryHeartbeat(ReadToken(), body))
        {
            return Unauthorized(new { message = "WhatsApp helper is not linked. Download and run the helper again." });
        }

        return Ok(new { ok = true });
    }

    [HttpGet("job")]
    public IActionResult Job()
    {
        var job = WhatsAppHelperRelay.TakeJob(ReadToken());
        if (job is null)
        {
            return Unauthorized(new { message = "WhatsApp helper is not linked. Download and run the helper again." });
        }

        return Ok(job);
    }

    [HttpPost("status")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Status()
    {
        var body = await ReadBodyAsync();
        if (!WhatsAppHelperRelay.TrySaveStatus(ReadToken(), body))
        {
            return Unauthorized(new { message = "WhatsApp helper is not linked. Download and run the helper again." });
        }

        return Ok(new { ok = true });
    }

    private string? ReadToken() => Request.Headers["X-WhatsApp-Helper-Token"].FirstOrDefault();

    private async Task<string> ReadBodyAsync()
    {
        using var reader = new StreamReader(Request.Body);
        return await reader.ReadToEndAsync();
    }
}
