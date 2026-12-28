namespace PakistanAccountingERP.Application.DTOs;

public record NotificationItemDto(
    int Id,
    string Title,
    string Message,
    string? LinkUrl,
    bool IsRead,
    DateTime CreatedAt,
    int CompanyId,
    int? SalesInvoiceId);

public record NotificationListDto(
    int UnreadCount,
    IReadOnlyList<NotificationItemDto> Items);

public record NotificationOpenDto(int CompanyId, string LinkUrl);
