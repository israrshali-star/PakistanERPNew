using PakistanAccountingERP.Application.DTOs;

namespace PakistanAccountingERP.Application.Interfaces.Services;

public interface IBankService
{
    Task<DataTableResponse<BankListItemDto>> GetDataTableAsync(
        DataTableRequest request,
        CancellationToken cancellationToken = default);

    Task<BankDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BankChartOfAccountLookupDto>> GetChartOfAccountLookupsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BankLookupDto>> GetActiveBankLookupsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a bank row for each cash or bank chart account that does not have one yet,
    /// so receipt and payment lists include those accounts.
    /// </summary>
    Task EnsureCashAndBankAccountsLinkedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Links one chart account into the bank search after it is created or renamed.
    /// </summary>
    Task SyncBankForChartAccountAsync(int chartOfAccountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes an unused bank link so the chart account can be deleted.
    /// Returns false when the linked bank is already used on receipts, payments, or transactions.
    /// </summary>
    Task<bool> TryRemoveUnusedChartAccountBankAsync(int chartOfAccountId, CancellationToken cancellationToken = default);

    Task<BankSaveResult> CreateAsync(BankSaveRequest request, CancellationToken cancellationToken = default);

    Task<BankSaveResult> UpdateAsync(BankSaveRequest request, CancellationToken cancellationToken = default);

    Task<BankSaveResult> DeleteAsync(int id, CancellationToken cancellationToken = default);
}
