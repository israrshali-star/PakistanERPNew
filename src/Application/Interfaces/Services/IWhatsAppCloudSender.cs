namespace PakistanAccountingERP.Application.Interfaces.Services;

public record WhatsAppOutboundMessage(int CustomerId, string BuyerName, string Mobile, string ToDigits, string Body);

public record WhatsAppDeliveryResult(int CustomerId, string BuyerName, string Mobile, bool Success, string? Error);

public record WhatsAppCloudSendResult(bool Configured, IReadOnlyList<WhatsAppDeliveryResult> Deliveries);

public interface IWhatsAppCloudSender
{
    Task<WhatsAppCloudSendResult> SendTextAsync(
        IReadOnlyList<WhatsAppOutboundMessage> messages,
        CancellationToken cancellationToken = default);
}
