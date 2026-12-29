using PakistanAccountingERP.Domain.Enums;

namespace PakistanAccountingERP.Application.DTOs;

public record CustomerDto(
    int Id,
    string BuyerId,
    string BuyerName,
    string? BuyerNameUrdu,
    string? Sector,
    decimal OpeningBalance,
    decimal Balance,
    string? Address,
    int? ProvinceId,
    string? ProvinceName,
    int ScenarioId,
    string? ScenarioCode,
    string? Phone,
    string? Mobile,
    string? Email,
    string? NTN,
    string? CNIC,
    string? STRN,
    CustomerType CustomerType,
    InvoiceType InvoiceType,
    decimal? FurtherTaxRate,
    bool IsActive,
    bool HasInvoices);

public record CustomerListItemDto(
    int Id,
    string BuyerId,
    string BuyerName,
    string CustomerType,
    string? ProvinceName,
    string? NTN,
    string? Phone,
    decimal OpeningBalance,
    decimal Balance,
    bool IsActive,
    string? Mobile = null);

public class CustomerSaveRequest
{
    public int? Id { get; set; }
    public string BuyerId { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public string? BuyerNameUrdu { get; set; }
    public string? Sector { get; set; }
    public decimal OpeningBalance { get; set; }
    public string? Address { get; set; }
    public int? ProvinceId { get; set; }
    public int ScenarioId { get; set; }
    public string? Phone { get; set; }
    public string? Mobile { get; set; }
    public string? Email { get; set; }
    public string? NTN { get; set; }
    public string? CNIC { get; set; }
    public string? STRN { get; set; }
    public CustomerType CustomerType { get; set; } = CustomerType.Registered;
    public InvoiceType InvoiceType { get; set; } = InvoiceType.SalesInvoice;
    /// <summary>Optional override for SN002 further tax % (e.g. 2). Leave null for company default.</summary>
    public decimal? FurtherTaxRate { get; set; }
    public bool IsActive { get; set; } = true;
}

public record CustomerSaveResult(bool Success, string? Message, CustomerDto? Customer);

public record NextBuyerIdDto(string BuyerId);

public record CustomerWhatsAppPersonDto(int Id, string BuyerName, string Mobile);

public class WhatsAppSentRequest
{
    public List<string> Numbers { get; set; } = [];
}

public record CustomerWhatsAppAudienceDto(
    string? Sector,
    int RecipientCount,
    int SkippedCount,
    IReadOnlyList<CustomerWhatsAppPersonDto> People);

public class CustomerWhatsAppBroadcastRequest
{
    public string? Sector { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<int> CustomerIds { get; set; } = [];
}

public class WhatsAppRelaySendRequest
{
    public string Message { get; set; } = string.Empty;
    public List<string> Numbers { get; set; } = [];
}

public record CustomerWhatsAppRecipientDto(
    int Id,
    string BuyerName,
    string Mobile,
    string WhatsAppUrl);

public record CustomerWhatsAppBroadcastResult(
    bool Success,
    bool SentByApi,
    string? Message,
    int Sent,
    int Failed,
    IReadOnlyList<CustomerWhatsAppRecipientDto> Recipients,
    string? GroupName = null,
    string? WhatsAppUrl = null,
    IReadOnlyList<string>? Mobiles = null);

public record CustomerLedgerAttachmentLinkDto(int Id, string FileName);

public record CustomerLedgerEntryDto(
    DateTime Date,
    string Reference,
    string Description,
    decimal Debit,
    decimal Credit,
    decimal Balance,
    decimal PendingCredit = 0m,
    int? ReceiptId = null,
    IReadOnlyList<CustomerLedgerAttachmentLinkDto>? Attachments = null,
    int? InvoiceId = null,
    bool CanShareInvoice = false);

public record CustomerLedgerDto(
    CustomerDto Customer,
    IReadOnlyList<CustomerLedgerEntryDto> Entries,
    decimal ClosingBalance);

public record CustomerStatementDto(
    CustomerDto Customer,
    DateTime FromDate,
    DateTime ToDate,
    decimal OpeningBalance,
    IReadOnlyList<CustomerLedgerEntryDto> Entries,
    decimal ClosingBalance);
