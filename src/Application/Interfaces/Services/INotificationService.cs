using PakistanAccountingERP.Application.DTOs;

namespace PakistanAccountingERP.Application.Interfaces.Services;

public interface INotificationService
{
    Task NotifyInvoiceAwaitingApprovalAsync(
        int companyId,
        int invoiceId,
        string invoiceNumber,
        string createdBy,
        CancellationToken cancellationToken = default);

    Task<NotificationListDto> GetMineAsync(CancellationToken cancellationToken = default);

    Task MarkReadAsync(int id, CancellationToken cancellationToken = default);

    Task MarkAllReadAsync(CancellationToken cancellationToken = default);

    Task MarkInvoiceNotificationsReadAsync(int invoiceId, CancellationToken cancellationToken = default);

    Task<NotificationOpenDto?> OpenAsync(int id, CancellationToken cancellationToken = default);
}
