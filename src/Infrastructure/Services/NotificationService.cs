using Microsoft.EntityFrameworkCore;
using PakistanAccountingERP.Application.DTOs;
using PakistanAccountingERP.Application.Interfaces;
using PakistanAccountingERP.Application.Interfaces.Services;
using PakistanAccountingERP.Domain.Entities;
using PakistanAccountingERP.Domain.Enums;
using PakistanAccountingERP.Infrastructure.Data;

namespace PakistanAccountingERP.Infrastructure.Services;

public class NotificationService : INotificationService
{
    private static readonly string[] ApproverRoles = ["Admin", "SuperAdmin"];

    private readonly AppDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public NotificationService(AppDbContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task NotifyInvoiceAwaitingApprovalAsync(
        int companyId,
        int invoiceId,
        string invoiceNumber,
        string createdBy,
        CancellationToken cancellationToken = default)
    {
        var recipients = await GetApproverUserIdsAsync(companyId, cancellationToken);
        if (recipients.Count == 0)
        {
            return;
        }

        var existing = await _db.UserNotifications
            .AsNoTracking()
            .Where(n => n.SalesInvoiceId == invoiceId)
            .Select(n => n.UserId)
            .ToListAsync(cancellationToken);

        var companyName = await _db.Companies
            .AsNoTracking()
            .Where(c => c.Id == companyId)
            .Select(c => c.CompanyName)
            .FirstOrDefaultAsync(cancellationToken) ?? "Company";

        var creator = string.IsNullOrWhiteSpace(createdBy) ? "A user" : createdBy.Trim();
        var creatorIds = await _db.Users
            .AsNoTracking()
            .Where(u => u.UserName == creator || u.Email == creator)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        foreach (var userId in recipients)
        {
            if (existing.Contains(userId) || creatorIds.Contains(userId))
            {
                continue;
            }

            _db.UserNotifications.Add(new UserNotification
            {
                UserId = userId,
                CompanyId = companyId,
                SalesInvoiceId = invoiceId,
                Title = "Invoice waiting for approval",
                Message = $"{creator} created {invoiceNumber} in {companyName}. Open it to approve.",
                LinkUrl = "/SalesInvoices/Details/" + invoiceId,
                IsRead = false,
                CreatedAt = now
            });
        }

        await _db.SaveChangesAsync(cancellationToken);

        var created = await _db.UserNotifications
            .Where(n => n.SalesInvoiceId == invoiceId && n.LinkUrl != null && n.LinkUrl.StartsWith("/SalesInvoices/"))
            .ToListAsync(cancellationToken);
        foreach (var notification in created)
        {
            notification.LinkUrl = "/Notifications/Open/" + notification.Id;
        }

        if (created.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<NotificationOpenDto?> OpenAsync(int id, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var notification = await _db.UserNotifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId, cancellationToken);
        if (notification is null)
        {
            return null;
        }

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            await _db.SaveChangesAsync(cancellationToken);
        }

        var link = notification.SalesInvoiceId.HasValue
            ? "/SalesInvoices/Details/" + notification.SalesInvoiceId.Value
            : "/";
        return new NotificationOpenDto(notification.CompanyId, link);
    }

    public async Task<NotificationListDto> GetMineAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return new NotificationListDto(0, []);
        }

        if (IsApprover())
        {
            await BackfillPendingInvoiceNotificationsAsync(userId, cancellationToken);
        }

        await ClearSettledInvoiceNotificationsAsync(cancellationToken);

        var pendingInvoiceIds = _db.SalesInvoices
            .AsNoTracking()
            .Where(i => i.Status == InvoiceStatus.Draft)
            .Select(i => i.Id);

        var items = await _db.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == userId
                && (n.SalesInvoiceId == null || pendingInvoiceIds.Contains(n.SalesInvoiceId.Value)))
            .OrderByDescending(n => n.CreatedAt)
            .Take(30)
            .Select(n => new NotificationItemDto(
                n.Id,
                n.Title,
                n.Message,
                "/Notifications/Open/" + n.Id,
                n.IsRead,
                n.CreatedAt,
                n.CompanyId,
                n.SalesInvoiceId))
            .ToListAsync(cancellationToken);

        var unread = await _db.UserNotifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == userId
                && !n.IsRead
                && (n.SalesInvoiceId == null || pendingInvoiceIds.Contains(n.SalesInvoiceId.Value)),
                cancellationToken);

        return new NotificationListDto(unread, items);
    }

    public async Task MarkReadAsync(int id, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        var notification = await _db.UserNotifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId, cancellationToken);
        if (notification is null || notification.IsRead)
        {
            return;
        }

        notification.IsRead = true;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkAllReadAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        var unread = await _db.UserNotifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ToListAsync(cancellationToken);
        foreach (var notification in unread)
        {
            notification.IsRead = true;
        }

        if (unread.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task ClearInvoiceNotificationsAsync(int invoiceId, CancellationToken cancellationToken = default)
    {
        var notifications = await _db.UserNotifications
            .Where(n => n.SalesInvoiceId == invoiceId)
            .ToListAsync(cancellationToken);
        if (notifications.Count == 0)
        {
            return;
        }

        _db.UserNotifications.RemoveRange(notifications);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task ClearSettledInvoiceNotificationsAsync(CancellationToken cancellationToken)
    {
        var settled = await _db.UserNotifications
            .Where(n => n.SalesInvoiceId != null
                && !_db.SalesInvoices.Any(i => i.Id == n.SalesInvoiceId && i.Status == InvoiceStatus.Draft))
            .ToListAsync(cancellationToken);
        if (settled.Count == 0)
        {
            return;
        }

        _db.UserNotifications.RemoveRange(settled);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task BackfillPendingInvoiceNotificationsAsync(string userId, CancellationToken cancellationToken)
    {
        var approverNames = await GetApproverNamesAsync(cancellationToken);
        var companyIds = await GetApproverCompanyIdsAsync(userId, cancellationToken);
        if (companyIds.Count == 0)
        {
            return;
        }

        var pending = await _db.SalesInvoices
            .AsNoTracking()
            .Where(i => companyIds.Contains(i.CompanyId)
                && i.Status == InvoiceStatus.Draft
                && i.CreatedBy != null
                && !approverNames.Contains(i.CreatedBy))
            .Select(i => new { i.Id, i.CompanyId, i.InvoiceNumber, i.CreatedBy })
            .ToListAsync(cancellationToken);

        foreach (var invoice in pending)
        {
            await NotifyInvoiceAwaitingApprovalAsync(
                invoice.CompanyId,
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.CreatedBy ?? "A user",
                cancellationToken);
        }
    }

    private async Task<List<string>> GetApproverUserIdsAsync(int companyId, CancellationToken cancellationToken)
    {
        var users = await (
            from user in _db.Users
            join userRole in _db.UserRoles on user.Id equals userRole.UserId
            join role in _db.Roles on userRole.RoleId equals role.Id
            where user.IsActive && ApproverRoles.Contains(role.Name)
            select new { user.Id, Role = role.Name })
            .ToListAsync(cancellationToken);

        var adminIds = users
            .Where(u => string.Equals(u.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            .Select(u => u.Id)
            .Distinct()
            .ToList();

        var assignedAdminIds = adminIds.Count == 0
            ? []
            : await _db.UserCompanies
                .AsNoTracking()
                .Where(uc => uc.CompanyId == companyId && adminIds.Contains(uc.UserId))
                .Select(uc => uc.UserId)
                .ToListAsync(cancellationToken);

        return users
            .Where(u => string.Equals(u.Role, "SuperAdmin", StringComparison.OrdinalIgnoreCase)
                || assignedAdminIds.Contains(u.Id))
            .Select(u => u.Id)
            .Distinct()
            .ToList();
    }

    private async Task<List<string>> GetApproverNamesAsync(CancellationToken cancellationToken)
    {
        return await (
            from user in _db.Users
            join userRole in _db.UserRoles on user.Id equals userRole.UserId
            join role in _db.Roles on userRole.RoleId equals role.Id
            where ApproverRoles.Contains(role.Name)
            select user.UserName ?? user.Email ?? user.Id)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    private async Task<List<int>> GetApproverCompanyIdsAsync(string userId, CancellationToken cancellationToken)
    {
        if (_currentUser.Roles.Any(r => string.Equals(r, "SuperAdmin", StringComparison.OrdinalIgnoreCase)))
        {
            return await _db.Companies.AsNoTracking().Select(c => c.Id).ToListAsync(cancellationToken);
        }

        return await _db.UserCompanies
            .AsNoTracking()
            .Where(uc => uc.UserId == userId)
            .Select(uc => uc.CompanyId)
            .ToListAsync(cancellationToken);
    }

    private bool IsApprover() =>
        _currentUser.Roles.Any(r => ApproverRoles.Contains(r, StringComparer.OrdinalIgnoreCase));
}
