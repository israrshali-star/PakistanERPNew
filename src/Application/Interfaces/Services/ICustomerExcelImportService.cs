using PakistanAccountingERP.Domain.Enums;

namespace PakistanAccountingERP.Application.Interfaces.Services;

public sealed record CustomerExcelImportOptions
{
    public CustomerType? CustomerType { get; init; }
    public InvoiceType? InvoiceType { get; init; }
    public string? ScenarioCode { get; init; }
    public bool FormatPakistanMobile { get; init; }
}

public sealed record CustomerExcelImportResult(
    bool Success,
    string Message,
    int Imported = 0,
    int Skipped = 0,
    int Updated = 0);

public interface ICustomerExcelImportService
{
    Task<CustomerExcelImportResult> ImportAsync(
        string filePath,
        int companyId,
        bool updateExisting = false,
        CustomerExcelImportOptions? options = null,
        CancellationToken cancellationToken = default);

    Task<CustomerExcelImportResult> FixDuplicateNameInAddressesAsync(
        int companyId,
        CancellationToken cancellationToken = default);
}
