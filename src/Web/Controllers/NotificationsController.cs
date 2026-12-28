using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PakistanAccountingERP.Application.Interfaces;
using PakistanAccountingERP.Application.Interfaces.Services;

namespace PakistanAccountingERP.Web.Controllers;

[Authorize]
[Route("api/notifications")]
[ApiController]
public class NotificationsController : ControllerBase
{
    private readonly INotificationService _notifications;

    public NotificationsController(INotificationService notifications)
    {
        _notifications = notifications;
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        return Ok(await _notifications.GetMineAsync(cancellationToken));
    }

    [HttpPost("{id:int}/read")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> MarkRead(int id, CancellationToken cancellationToken)
    {
        await _notifications.MarkReadAsync(id, cancellationToken);
        return Ok(new { success = true });
    }

    [HttpPost("read-all")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        await _notifications.MarkAllReadAsync(cancellationToken);
        return Ok(new { success = true });
    }
}

[Authorize]
public class NotificationOpenController : Controller
{
    private readonly INotificationService _notifications;
    private readonly ICompanyService _companies;
    private readonly ICurrentCompanyService _currentCompany;

    public NotificationOpenController(
        INotificationService notifications,
        ICompanyService companies,
        ICurrentCompanyService currentCompany)
    {
        _notifications = notifications;
        _companies = companies;
        _currentCompany = currentCompany;
    }

    [HttpGet("/Notifications/Open/{id:int}")]
    public async Task<IActionResult> Open(int id, CancellationToken cancellationToken)
    {
        var target = await _notifications.OpenAsync(id, cancellationToken);
        if (target is null)
        {
            return NotFound();
        }

        if (_currentCompany.CompanyId != target.CompanyId)
        {
            var allowed = await _companies.GetUserCompaniesAsync(cancellationToken);
            if (allowed.All(c => c.Id != target.CompanyId))
            {
                return Forbid();
            }

            await _currentCompany.SetCompanyAsync(target.CompanyId, cancellationToken);
            await _currentCompany.LockCompanyAsync(cancellationToken);
        }

        return Redirect(target.LinkUrl);
    }
}
