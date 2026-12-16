using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PakistanAccountingERP.Application.Interfaces;
using PakistanAccountingERP.Application.Interfaces.Services;
using PakistanAccountingERP.Domain.Entities;

namespace PakistanAccountingERP.Infrastructure.Services;

public class WhatsAppCloudSender : IWhatsAppCloudSender
{
    private const string DefaultApiUrl = "https://graph.facebook.com/v21.0/";

    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentCompanyService _currentCompany;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WhatsAppCloudSender> _logger;

    public WhatsAppCloudSender(
        IUnitOfWork unitOfWork,
        ICurrentCompanyService currentCompany,
        IHttpClientFactory httpClientFactory,
        ILogger<WhatsAppCloudSender> logger)
    {
        _unitOfWork = unitOfWork;
        _currentCompany = currentCompany;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<WhatsAppCloudSendResult> SendTextAsync(
        IReadOnlyList<WhatsAppOutboundMessage> messages,
        CancellationToken cancellationToken = default)
    {
        var companyId = _currentCompany.CompanyId;
        if (!companyId.HasValue || messages.Count == 0)
        {
            return new WhatsAppCloudSendResult(false, []);
        }

        var company = await _unitOfWork.Repository<Company>()
            .Query()
            .Where(c => c.Id == companyId.Value)
            .Select(c => new
            {
                c.WhatsAppEnabled,
                c.WhatsAppApiUrl,
                c.WhatsAppAccessToken,
                c.WhatsAppPhoneNumberId
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (company is null
            || !company.WhatsAppEnabled
            || string.IsNullOrWhiteSpace(company.WhatsAppAccessToken)
            || string.IsNullOrWhiteSpace(company.WhatsAppPhoneNumberId))
        {
            return new WhatsAppCloudSendResult(false, []);
        }

        var baseUrl = string.IsNullOrWhiteSpace(company.WhatsAppApiUrl)
            ? DefaultApiUrl
            : company.WhatsAppApiUrl.Trim();
        if (!baseUrl.EndsWith('/'))
        {
            baseUrl += "/";
        }

        var endpoint = baseUrl + company.WhatsAppPhoneNumberId.Trim() + "/messages";
        var client = _httpClientFactory.CreateClient("WhatsApp");
        var deliveries = new List<WhatsAppDeliveryResult>(messages.Count);

        foreach (var message in messages)
        {
            deliveries.Add(await SendOneAsync(client, endpoint, company.WhatsAppAccessToken.Trim(), message, cancellationToken));
        }

        return new WhatsAppCloudSendResult(true, deliveries);
    }

    private async Task<WhatsAppDeliveryResult> SendOneAsync(
        HttpClient client,
        string endpoint,
        string accessToken,
        WhatsAppOutboundMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Content = new StringContent(
                JsonSerializer.Serialize(new
                {
                    messaging_product = "whatsapp",
                    recipient_type = "individual",
                    to = message.ToDigits,
                    type = "text",
                    text = new { preview_url = false, body = message.Body }
                }),
                Encoding.UTF8,
                "application/json");

            using var response = await client.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return new WhatsAppDeliveryResult(message.CustomerId, message.BuyerName, message.Mobile, true, null);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning(
                "WhatsApp API returned {StatusCode} for customer {CustomerId}",
                (int)response.StatusCode,
                message.CustomerId);
            var error = string.IsNullOrWhiteSpace(body)
                ? $"WhatsApp API error ({(int)response.StatusCode})."
                : $"WhatsApp API error ({(int)response.StatusCode}).";
            return new WhatsAppDeliveryResult(message.CustomerId, message.BuyerName, message.Mobile, false, error);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "WhatsApp API call failed for customer {CustomerId}", message.CustomerId);
            return new WhatsAppDeliveryResult(
                message.CustomerId,
                message.BuyerName,
                message.Mobile,
                false,
                "Could not reach WhatsApp.");
        }
    }
}
