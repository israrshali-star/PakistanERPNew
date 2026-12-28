using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using PakistanAccountingERP.Application;
using PakistanAccountingERP.Application.Common;
using PakistanAccountingERP.Application.DTOs;
using PakistanAccountingERP.Application.Interfaces;
using PakistanAccountingERP.Application.Interfaces.Services;
using PakistanAccountingERP.Domain.Enums;
using PakistanAccountingERP.Infrastructure;
using PakistanAccountingERP.Infrastructure.Data.Seed;
using PakistanAccountingERP.Infrastructure.Services;
using PakistanAccountingERP.Web.Extensions;
using PakistanAccountingERP.Web.Middleware;
using Serilog;

if (TryRunCompanyPurge(args, out var purgeExitCode))
{
    Environment.Exit(purgeExitCode);
}

if (TryRunQuickBooksImport(args, out var importExitCode))
{
    Environment.Exit(importExitCode);
}

if (TryRunImportCustomersExcel(args, out var importCustomersExcelExitCode))
{
    Environment.Exit(importCustomersExcelExitCode);
}

if (TryRunFixCustomerAddresses(args, out var fixCustomerAddressesExitCode))
{
    Environment.Exit(fixCustomerAddressesExitCode);
}

if (TryRunImportOpeningStock(args, out var openingStockExitCode))
{
    Environment.Exit(openingStockExitCode);
}

if (TryRunReapplyOpeningStockQuantityOnly(args, out var reapplyOpeningStockExitCode))
{
    Environment.Exit(reapplyOpeningStockExitCode);
}

if (TryRunCutoverReconcile(args, out var reconcileExitCode))
{
    Environment.Exit(reconcileExitCode);
}

if (TryRunTrialBalanceCoaImport(args, out var trialBalanceExitCode))
{
    Environment.Exit(trialBalanceExitCode);
}

if (TryRunBackdateOpeningJournals(args, out var backdateExitCode))
{
    Environment.Exit(backdateExitCode);
}

if (TryRunResyncOpeningBalances(args, out var resyncExitCode))
{
    Environment.Exit(resyncExitCode);
}

if (TryRunAlignTrialBalanceGl(args, out var alignExitCode))
{
    Environment.Exit(alignExitCode);
}

if (TryRunPostCutoverTransactions(args, out var postCutoverExitCode))
{
    Environment.Exit(postCutoverExitCode);
}

if (TryRunFixTrialBalanceMismatches(args, out var fixTrialBalanceExitCode))
{
    Environment.Exit(fixTrialBalanceExitCode);
}

if (TryRunChaseTrialBalanceGap(args, out var chaseTrialBalanceExitCode))
{
    Environment.Exit(chaseTrialBalanceExitCode);
}

if (TryRunRecalculateItemStock(args, out var recalculateItemStockExitCode))
{
    Environment.Exit(recalculateItemStockExitCode);
}

if (TryRunSyncItemCartons(args, out var syncItemCartonsExitCode))
{
    Environment.Exit(syncItemCartonsExitCode);
}

if (TryRunCopyItems(args, out var copyItemsExitCode))
{
    Environment.Exit(copyItemsExitCode);
}

if (TryRunRepairGlHistorical(args, out var repairGlHistoricalExitCode))
{
    Environment.Exit(repairGlHistoricalExitCode);
}

if (TryRunReallocateSalesTaxOpening(args, out var reallocateSalesTaxOpeningExitCode))
{
    Environment.Exit(reallocateSalesTaxOpeningExitCode);
}

if (TryRunTransferKeptAsideToSalesTax18(args, out var transferKeptAsideExitCode))
{
    Environment.Exit(transferKeptAsideExitCode);
}

if (TryRunRepairArGl(args, out var repairArGlExitCode))
{
    Environment.Exit(repairArGlExitCode);
}

if (TryRunRepairSalesTaxSubAccounts(args, out var repairSalesTaxSubAccountsExitCode))
{
    Environment.Exit(repairSalesTaxSubAccountsExitCode);
}

if (TryRunReplugOpeningBalanceEquity(args, out var replugObeExitCode))
{
    Environment.Exit(replugObeExitCode);
}

if (TryRunRepairSalesTaxPaymentGl(args, out var repairSalesTaxPaymentExitCode))
{
    Environment.Exit(repairSalesTaxPaymentExitCode);
}

if (TryRunAlignQbControlBalances(args, out var alignQbControlExitCode))
{
    Environment.Exit(alignQbControlExitCode);
}

if (TryRunAlignSalesTaxFromQuickBooks(args, out var alignSalesTaxExitCode))
{
    Environment.Exit(alignSalesTaxExitCode);
}

if (TryRunDatabaseBackup(args, out var runBackupExitCode))
{
    Environment.Exit(runBackupExitCode);
}

if (TryRunRepairInventoryAssetFromQuickBooks(args, out var repairInventoryAssetExitCode))
{
    Environment.Exit(repairInventoryAssetExitCode);
}

if (TryRunRepairVendorBillsFromQuickBooksAp(args, out var repairVendorBillsApExitCode))
{
    Environment.Exit(repairVendorBillsApExitCode);
}

if (TryRunRepairDeletedSalesInvoiceInventory(args, out var repairDeletedSalesInvoiceInventoryExitCode))
{
    Environment.Exit(repairDeletedSalesInvoiceInventoryExitCode);
}

if (TryRunRepairUnderstatedSalesInvoiceCogs(args, out var repairUnderstatedSalesInvoiceCogsExitCode))
{
    Environment.Exit(repairUnderstatedSalesInvoiceCogsExitCode);
}

if (TryRunAlignInventoryToStockSummary(args, out var alignInventoryStockExitCode))
{
    Environment.Exit(alignInventoryStockExitCode);
}

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    var logDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "Logs");
    var canWriteLogs = CanWriteDirectory(logDirectory);

    builder.Host.UseSerilog((context, services, configuration) =>
    {
        var logger = configuration
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .WriteTo.Console();

        if (canWriteLogs)
        {
            logger.WriteTo.File(
                path: Path.Combine(logDirectory, "pa-erp-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                shared: true);
        }
    });

    builder.Services.AddControllersWithViews()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
            options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
            options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        });
    builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
    {
        options.MultipartBodyLengthLimit = 15 * 1024 * 1024;
        options.ValueLengthLimit = 15 * 1024 * 1024;
    });
    builder.Services.Configure<IISServerOptions>(options =>
    {
        options.MaxRequestBodySize = 15 * 1024 * 1024;
    });
    builder.WebHost.ConfigureKestrel(options =>
    {
        options.Limits.MaxRequestBodySize = 15 * 1024 * 1024;
    });
    if (!builder.Environment.IsDevelopment()
        && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
    {
        builder.WebHost.UseUrls("http://0.0.0.0:5000");
    }
    builder.Services.AddDistributedMemoryCache();
    builder.Services.AddSession(options =>
    {
        options.IdleTimeout = TimeSpan.FromMinutes(
            builder.Configuration.GetValue("AppSettings:SessionTimeoutMinutes", 60));
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
    });
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();
    builder.Services.AddWebServices();
    builder.Services.AddAppHealthChecks();
    builder.Services.AddHostedService<ScheduledBackupHostedService>();

    var app = builder.Build();

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Home/Error");
    }

    // A published IIS site is often HTTP-only. Redirecting every request to HTTPS
    // makes the site look dead when no HTTPS binding exists.
    var httpsPort = app.Configuration["ASPNETCORE_HTTPS_PORT"] ?? app.Configuration["HTTPS_PORT"];
    if (!string.IsNullOrWhiteSpace(httpsPort))
    {
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseHttpsRedirection();
    }

    app.UseForwardedHeaders(new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost
    });
    app.UseSerilogRequestLogging();
    var contentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
    contentTypes.Mappings[".ps1"] = "text/plain";
    contentTypes.Mappings[".bat"] = "application/octet-stream";
    app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });
    app.UseRouting();
    app.UseSession();
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseMiddleware<RequireCompanyMiddleware>();

    app.MapControllers();
    app.MapAppHealthChecks();
    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}");

    try
    {
        await DbInitializer.InitializeAsync(app.Services);
        await EnsureSqlFinancialReportsAsync(app.Services);
        await EnsureSalesTaxPaymentGlConventionsAsync(app.Services);
        await EnsureOpeningBalanceEquityBalancedAsync(app.Services);
    }
    catch (Exception ex)
    {
        // Keep the process listening. A SQL or repair failure used to exit before
        // app.Run(), so IIS reported that the published site would not start.
        Log.Error(ex, "Database startup failed. The site will stay up; check SQL Server, the connection string, and the IIS app-pool login.");
    }

    Log.Information("Pakistan Accounting ERP ready ({Environment})", app.Environment.EnvironmentName);
    app.Run();
}
catch (Exception ex)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine("Pakistan Accounting ERP failed to start:");
    Console.Error.WriteLine(ex);
    Log.Fatal(ex, "Application terminated unexpectedly");
    Environment.ExitCode = 1;
    if (Environment.UserInteractive && !Console.IsInputRedirected)
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine("Press Enter to close this window...");
        Console.ReadLine();
    }
}
finally
{
    Log.CloseAndFlush();
}

static bool CanWriteDirectory(string directory)
{
    try
    {
        Directory.CreateDirectory(directory);
        var probe = Path.Combine(directory, ".write-test");
        File.WriteAllText(probe, "ok");
        File.Delete(probe);
        return true;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Log folder is not writable at {directory}: {ex.Message}");
        return false;
    }
}

static bool TryRunCompanyPurge(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--purge-company-data", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var purger = scope.ServiceProvider.GetRequiredService<ICompanyDataPurgeService>();
        var result = purger.PurgeAsync(companyId).GetAwaiter().GetResult();
        Console.WriteLine(result.Message);
        Console.WriteLine($"Rows deleted: {result.RowsDeleted}");
        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunQuickBooksImport(string[] args, out int exitCode)
{
    exitCode = 0;

    var isIifImport = args.Length >= 4
        && string.Equals(args[0], "--import-iif", StringComparison.OrdinalIgnoreCase)
        && string.Equals(args[2], "--company-id", StringComparison.OrdinalIgnoreCase)
        && int.TryParse(args[3], out _);

    var isReportImport = args.Length >= 3
        && string.Equals(args[0], "--import-qb-reports", StringComparison.OrdinalIgnoreCase)
        && string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        && int.TryParse(args[2], out _);

    if (!isIifImport && !isReportImport)
    {
        return false;
    }

    var companyId = isIifImport ? int.Parse(args[3]) : int.Parse(args[2]);
    var options = ParseQuickBooksImportOptions(args, isIifImport ? 4 : 3);
    var filePath = isIifImport ? Path.GetFullPath(args[1]) : string.Empty;

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var importer = scope.ServiceProvider.GetRequiredService<IQuickBooksIifImportService>();
        var result = isIifImport
            ? importer.ImportAsync(filePath, companyId, options).GetAwaiter().GetResult()
            : importer.ImportReportsAsync(companyId, options).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Accounts: {result.AccountsImported} imported, {result.AccountsSkipped} skipped");
        Console.WriteLine($"Items: {result.ItemsImported} imported, {result.ItemsSkipped} skipped");
        Console.WriteLine($"Customers: {result.CustomersImported} imported, {result.CustomersSkipped} skipped");
        Console.WriteLine($"Vendors: {result.VendorsImported} imported, {result.VendorsSkipped} skipped");
        Console.WriteLine($"Invoices: {result.InvoicesImported} imported, {result.InvoicesSkipped} skipped");
        Console.WriteLine($"Bills: {result.BillsImported} imported, {result.BillsSkipped} skipped");
        Console.WriteLine($"Item stock updated: {result.ItemsStockUpdated}, skipped: {result.ItemsStockSkipped}");
        Console.WriteLine($"Customer balances updated: {result.CustomerBalancesUpdated}");
        Console.WriteLine($"Vendor balances updated: {result.VendorBalancesUpdated}");

        if (isIifImport && result.Success && result.InvoicesImported == 0 && result.BillsImported == 0
            && result.CustomerBalancesUpdated == 0 && result.VendorBalancesUpdated == 0)
        {
            Console.WriteLine();
            Console.WriteLine("Normal.IIF only contains master lists (accounts, items, customers, vendors).");
            Console.WriteLine("Export these QuickBooks reports to CSV, then re-run with:");
            Console.WriteLine("  --customer-balances-csv \"path\\Customer Balance Summary.csv\"");
            Console.WriteLine("  --vendor-balances-csv \"path\\Vendor Balance Summary.csv\"");
            Console.WriteLine("  --open-invoices-csv \"path\\Open Invoices.csv\"");
            Console.WriteLine("  --open-bills-csv \"path\\Unpaid Bills.csv\"");
        }

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunImportCustomersExcel(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 4
        || !string.Equals(args[0], "--import-customers-excel", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[2], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[3], out var companyId))
    {
        return false;
    }

    var filePath = Path.GetFullPath(args[1]);
    var updateExisting = args.Any(arg => string.Equals(arg, "--update-existing", StringComparison.OrdinalIgnoreCase));
    var options = ParseCustomerExcelImportOptions(args);

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var importer = scope.ServiceProvider.GetRequiredService<ICustomerExcelImportService>();
        var result = importer.ImportAsync(filePath, companyId, updateExisting, options).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Imported: {result.Imported}, Updated: {result.Updated}, Skipped: {result.Skipped}");
        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static CustomerExcelImportOptions ParseCustomerExcelImportOptions(string[] args)
{
    CustomerType? customerType = null;
    InvoiceType? invoiceType = null;
    string? scenarioCode = null;
    var formatMobile = args.Any(arg => string.Equals(arg, "--format-mobile", StringComparison.OrdinalIgnoreCase));

    for (var i = 0; i < args.Length - 1; i++)
    {
        if (string.Equals(args[i], "--customer-type", StringComparison.OrdinalIgnoreCase)
            && Enum.TryParse<CustomerType>(args[i + 1].Replace(" ", string.Empty), true, out var parsedType))
        {
            customerType = parsedType;
        }
        else if (string.Equals(args[i], "--invoice-type", StringComparison.OrdinalIgnoreCase)
            && Enum.TryParse<InvoiceType>(args[i + 1].Replace(" ", string.Empty), true, out var parsedInvoice))
        {
            invoiceType = parsedInvoice;
        }
        else if (string.Equals(args[i], "--scenario", StringComparison.OrdinalIgnoreCase))
        {
            scenarioCode = args[i + 1].Trim();
        }
    }

    return new CustomerExcelImportOptions
    {
        CustomerType = customerType,
        InvoiceType = invoiceType,
        ScenarioCode = scenarioCode,
        FormatPakistanMobile = formatMobile
    };
}

static bool TryRunFixCustomerAddresses(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--fix-customer-addresses", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var importer = scope.ServiceProvider.GetRequiredService<ICustomerExcelImportService>();
        var result = importer.FixDuplicateNameInAddressesAsync(companyId).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Updated: {result.Updated}");
        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunImportOpeningStock(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--import-opening-stock", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    string? csvPath = null;
    var quantityOnly = false;

    for (var i = 3; i < args.Length; i++)
    {
        if (string.Equals(args[i], "--quantity-only", StringComparison.OrdinalIgnoreCase))
        {
            quantityOnly = true;
        }
        else if (!args[i].StartsWith('-') && csvPath is null)
        {
            csvPath = Path.GetFullPath(args[i]);
        }
    }

    if (string.IsNullOrWhiteSpace(csvPath))
    {
        Console.Error.WriteLine("--import-opening-stock requires a CSV file path.");
        exitCode = 1;
        return true;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var importer = scope.ServiceProvider.GetRequiredService<IQuickBooksIifImportService>();
        var options = new QuickBooksIifImportOptions
        {
            InventoryValuationCsvPath = csvPath,
            OpeningStockQuantityOnly = quantityOnly
        };
        var result = importer.ImportReportsAsync(companyId, options).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Item stock updated: {result.ItemsStockUpdated}, skipped: {result.ItemsStockSkipped}");
        Console.WriteLine($"Quantity-only mode: {quantityOnly}");
        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunReapplyOpeningStockQuantityOnly(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--reapply-opening-stock-quantity-only", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var importer = scope.ServiceProvider.GetRequiredService<IQuickBooksIifImportService>();
        var result = importer.ReapplyOpeningStockQuantityOnlyAsync(companyId).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Bill lines zeroed: {result.BillLinesUpdated}");
        Console.WriteLine($"Opening journals removed: {result.JournalsDeleted}");
        Console.WriteLine($"Inventory transactions updated: {result.TransactionsUpdated}");
        Console.WriteLine($"Items recalculated: {result.ItemsRecalculated}");
        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunCutoverReconcile(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--reconcile-cutover", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var cutoverDate = new DateTime(2026, 6, 1);
    for (var i = 3; i < args.Length; i++)
    {
        if (string.Equals(args[i], "--cutover-date", StringComparison.OrdinalIgnoreCase)
            && i + 1 < args.Length
            && DateTime.TryParse(args[++i], out var parsed))
        {
            cutoverDate = parsed.Date;
        }
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.ReconcileToOpeningBalancesAsync(companyId, cutoverDate).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Transactional journals soft-deleted: {result.TransactionalJournalsSoftDeleted}");
        Console.WriteLine($"Sales invoices reverted to draft: {result.SalesInvoicesReverted}");
        Console.WriteLine($"Customer receipts removed: {result.CustomerReceiptsRemoved}");
        Console.WriteLine($"Bank transactions removed: {result.BankTransactionsRemoved}");
        Console.WriteLine($"Vendor bills reverted to draft: {result.VendorBillsReverted}");
        Console.WriteLine($"Sum customer opening balances: {result.SumCustomerOpeningBalance:N2}");
        Console.WriteLine($"Sum vendor opening balances: {result.SumVendorOpeningBalance:N2}");
        Console.WriteLine($"AR (11110) balance: {result.AccountsReceivableBalance:N2}");
        Console.WriteLine($"AP (20000) balance: {result.AccountsPayableBalance:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunResyncOpeningBalances(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--resync-opening-balances", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var entryDate = new DateTime(2026, 5, 31);
    for (var i = 3; i < args.Length; i++)
    {
        if (string.Equals(args[i], "--date", StringComparison.OrdinalIgnoreCase)
            && i + 1 < args.Length
            && DateTime.TryParse(args[++i], out var parsed))
        {
            entryDate = parsed.Date;
        }
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var count = repair.ResyncSubledgerOpeningBalancesAsync(companyId, entryDate).GetAwaiter().GetResult();
        Console.WriteLine($"Resynced {count} customer/vendor opening balance journals (entry date {entryDate:yyyy-MM-dd}).");
        exitCode = 0;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunAlignTrialBalanceGl(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--align-trial-balance-gl", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.AlignTrialBalanceGlAsync(companyId).GetAwaiter().GetResult();
        Console.WriteLine(result.Message);
        Console.WriteLine($"AR (11110): {result.AccountsReceivableBalance:N2}");
        Console.WriteLine($"AP (20000): {result.AccountsPayableBalance:N2}");
        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunTrialBalanceCoaImport(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 4
        || !string.Equals(args[0], "--import-trial-balance-coa", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var filePath = Path.GetFullPath(args[3]);

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.ApplyTrialBalanceCoaOpeningsAsync(companyId, filePath).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Accounts updated: {result.AccountsUpdated}, skipped: {result.AccountsSkipped}");
        Console.WriteLine($"Banks synced: {result.BanksSynced}");
        Console.WriteLine($"AR (11110) balance: {result.AccountsReceivableBalance:N2}");
        Console.WriteLine($"AP (20000) balance: {result.AccountsPayableBalance:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunBackdateOpeningJournals(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--backdate-opening-journals", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var entryDate = new DateTime(2026, 5, 31);
    for (var i = 3; i < args.Length; i++)
    {
        if (string.Equals(args[i], "--date", StringComparison.OrdinalIgnoreCase)
            && i + 1 < args.Length
            && DateTime.TryParse(args[++i], out var parsed))
        {
            entryDate = parsed.Date;
        }
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var count = repair.BackdateOpeningBalanceJournalsAsync(companyId, entryDate).GetAwaiter().GetResult();
        Console.WriteLine($"Backdated {count} customer/vendor opening balance journals to {entryDate:yyyy-MM-dd}.");
        exitCode = 0;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunPostCutoverTransactions(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--post-cutover-transactions", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var fromDate = new DateTime(2026, 6, 1);
    for (var i = 3; i < args.Length; i++)
    {
        if (string.Equals(args[i], "--from-date", StringComparison.OrdinalIgnoreCase)
            && i + 1 < args.Length
            && DateTime.TryParse(args[++i], out var parsed))
        {
            fromDate = parsed.Date;
        }
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.PostCutoverTransactionsAsync(companyId, fromDate).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Journals restored: {result.JournalsRestored}");
        Console.WriteLine($"Sales invoices posted: {result.SalesInvoicesPosted}");
        Console.WriteLine($"Vendor bills approved: {result.VendorBillsApproved}");
        Console.WriteLine($"Customer receipts restored: {result.CustomerReceiptsRestored}");
        Console.WriteLine($"Bank transactions restored: {result.BankTransactionsRestored}");
        Console.WriteLine($"Skipped duplicates: {result.SkippedDuplicates}");
        Console.WriteLine($"AR (11110): {result.AccountsReceivableBalance:N2}");
        Console.WriteLine($"AP (20000): {result.AccountsPayableBalance:N2}");
        Console.WriteLine($"Trial balance debits: {result.TrialBalanceDebits:N2}");
        Console.WriteLine($"Trial balance credits: {result.TrialBalanceCredits:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunFixTrialBalanceMismatches(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--fix-trial-balance-mismatches", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.FixTrialBalanceMismatchesAsync(companyId).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Customer receipt journals fixed: {result.CustomerReceiptJournalsFixed}");
        Console.WriteLine($"Duplicate vendor bills reversed: {result.DuplicateVendorBillsReversed}");
        Console.WriteLine($"Kept Aside opening set: {result.KeptAsideOpeningSet}");
        Console.WriteLine($"Kept Aside -> Sales Tax 18%: {result.KeptAsideTransferredToSalesTax18:N2}");
        Console.WriteLine($"Cash (10015): {result.CashBalance:N2}");
        Console.WriteLine($"AR (11110): {result.AccountsReceivableBalance:N2}");
        Console.WriteLine($"Inventory (12110): {result.InventoryBalance:N2}");
        Console.WriteLine($"AP (20000): {result.AccountsPayableBalance:N2}");
        Console.WriteLine($"Kept Aside (10016): {result.KeptAsideBalance:N2}");
        Console.WriteLine($"Sales Tax 18% (25520): {result.SalesTax18Balance:N2}");
        Console.WriteLine($"Trial balance debits: {result.TrialBalanceDebits:N2}");
        Console.WriteLine($"Trial balance credits: {result.TrialBalanceCredits:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunChaseTrialBalanceGap(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--chase-trial-balance-gap", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.ChaseTrialBalanceGapAsync(companyId).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Sales tax payments reclassified: {result.SalesTaxPaymentsReclassified}");
        Console.WriteLine($"Customer bank transactions reposted: {result.BankTransactionsReposted}");
        Console.WriteLine($"AR (11110): {result.AccountsReceivableBalance:N2}");
        Console.WriteLine($"AP (20000): {result.AccountsPayableBalance:N2}");
        Console.WriteLine($"Sales tax (25500): {result.SalesTaxPayableBalance:N2}");
        Console.WriteLine($"ERP trial balance debits: {result.TrialBalanceDebits:N2}");
        Console.WriteLine($"ERP trial balance credits: {result.TrialBalanceCredits:N2}");
        Console.WriteLine($"QB trial balance total: {result.QuickBooksTotalDebits:N2}");
        Console.WriteLine($"Remaining gap vs QB: {result.RemainingGapDebits:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunSyncItemCartons(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--sync-item-cartons", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var sync = scope.ServiceProvider.GetRequiredService<IItemCartonSyncService>();
        sync.SyncCompanyItemsAsync(companyId).GetAwaiter().GetResult();
        Console.WriteLine($"Item cartons synced for company {companyId}.");
        exitCode = 0;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunCopyItems(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 5
        || !string.Equals(args[0], "--copy-items", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--from-company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var sourceCompanyId)
        || !string.Equals(args[3], "--to-company-ids", StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    var targetCompanyIds = args[4]
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(id => int.TryParse(id, out var companyId) ? companyId : (int?)null)
        .Where(id => id.HasValue)
        .Select(id => id!.Value)
        .ToList();

    if (targetCompanyIds.Count == 0)
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var copy = scope.ServiceProvider.GetRequiredService<IItemCopyService>();
        var result = copy.CopyItemsAsync(sourceCompanyId, targetCompanyIds).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Categories created: {result.CategoriesCreated}");
        Console.WriteLine($"Items created: {result.ItemsCreated}");
        Console.WriteLine($"Items skipped (already exist): {result.ItemsSkipped}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunRecalculateItemStock(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--recalculate-item-stock", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.RecalculateItemStockAsync(companyId).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Items updated: {result.ItemsUpdated}");
        Console.WriteLine($"Sum item CurrentStock: {result.SumItemStock:N2}");
        Console.WriteLine($"Sum inventory transactions: {result.SumTransactionStock:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunRepairGlHistorical(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--repair-gl-historical", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.RepairHistoricalEntriesForCompanyAsync(companyId).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Legacy COA lines remapped: {result.LegacyCoaLinesRemapped}");
        Console.WriteLine($"Duplicate journals removed: {result.DuplicateJournalsSoftDeleted}");
        Console.WriteLine($"AR (11110) balance: {result.AccountsReceivableBalance:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunReallocateSalesTaxOpening(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--reallocate-sales-tax-opening", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.ReallocateSalesTaxOpeningBalanceAsync(companyId).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Amount moved: {result.AmountMoved:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunTransferKeptAsideToSalesTax18(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--transfer-kept-aside-to-sales-tax-18", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    decimal? transferAmount = null;
    for (var i = 3; i < args.Length - 1; i++)
    {
        if (string.Equals(args[i], "--amount", StringComparison.OrdinalIgnoreCase)
            && decimal.TryParse(args[i + 1], out var parsed))
        {
            transferAmount = parsed;
            break;
        }
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.TransferKeptAsideOpeningToSalesTax18Async(companyId, transferAmount)
            .GetAwaiter()
            .GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Amount transferred: {result.AmountTransferred:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunRepairArGl(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--repair-ar-gl", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.RepairAccountsReceivableGlAsync(companyId).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Invoices fixed: {result.InvoicesFixed}");
        Console.WriteLine($"AR (11110) balance: {result.AccountsReceivableBalance:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunRepairSalesTaxSubAccounts(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--repair-sales-tax-subaccounts", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.RepairSalesTaxSubAccountTrialBalanceAsync(companyId).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"25510 opening: {result.FurtherTaxOpening:N2}");
        Console.WriteLine($"25520 opening: {result.SalesTax18Opening:N2}");
        Console.WriteLine($"Bank payments reposted: {result.BankPaymentsReposted}");
        Console.WriteLine($"25500 balance: {result.ParentSalesTaxBalance:N2}");
        Console.WriteLine($"25510 balance: {result.FurtherTaxBalance:N2}");
        Console.WriteLine($"25520 balance: {result.SalesTax18Balance:N2}");
        Console.WriteLine($"OBE (30000): {result.OpeningBalanceEquity:N2}");
        Console.WriteLine($"Trial balance debits: {result.TrialBalanceDebits:N2}");
        Console.WriteLine($"Trial balance credits: {result.TrialBalanceCredits:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunReplugOpeningBalanceEquity(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--replug-obe", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.ReplugOpeningBalanceEquityAsync(companyId).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"OBE: {result.PreviousOpeningBalanceEquity:N2} -> {result.NewOpeningBalanceEquity:N2}");
        Console.WriteLine($"Trial balance debits: {result.TrialBalanceDebits:N2}");
        Console.WriteLine($"Trial balance credits: {result.TrialBalanceCredits:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunRepairSalesTaxPaymentGl(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 2
        || !string.Equals(args[0], "--repair-sales-tax-payment-gl", StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    var allSplitTaxCompanies = args.Length >= 2
        && string.Equals(args[1], "--all-split-tax-companies", StringComparison.OrdinalIgnoreCase);

    int companyId = 0;
    if (!allSplitTaxCompanies)
    {
        if (args.Length < 3
            || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(args[2], out companyId))
        {
            return false;
        }
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();

        if (allSplitTaxCompanies)
        {
            var results = repair.RepairSalesTaxPaymentGlForSplitTaxCompaniesAsync().GetAwaiter().GetResult();
            foreach (var result in results)
            {
                Console.WriteLine($"Company {result.CompanyId}: {result.Message}");
                Console.WriteLine($"  Openings flipped: {result.OpeningsFlipped}");
                Console.WriteLine($"  Payments reposted: {result.PaymentsReposted}");
                if (!result.Success)
                {
                    exitCode = 1;
                }
            }
        }
        else
        {
            var result = repair.RepairSalesTaxPaymentGlAsync(companyId).GetAwaiter().GetResult();

            Console.WriteLine(result.Message);
            Console.WriteLine($"Openings flipped: {result.OpeningsFlipped}");
            Console.WriteLine($"Payments reposted: {result.PaymentsReposted}");
            Console.WriteLine($"Sales Tax 18% payable: {result.SalesTax18Balance:N2}");

            exitCode = result.Success ? 0 : 1;
        }
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static async Task EnsureSqlFinancialReportsAsync(IServiceProvider services)
{
    using var scope = services.CreateScope();
    var sqlReports = scope.ServiceProvider.GetRequiredService<ISqlFinancialReportDataSource>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        await sqlReports.EnsureProceduresDeployedAsync();
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Failed to deploy SQL financial report procedures.");
    }
}

static async Task EnsureSalesTaxPaymentGlConventionsAsync(IServiceProvider services)
{
    using var scope = services.CreateScope();
    var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    foreach (var companyId in TradeInvoiceLayout.SplitTaxGlCompanyIds)
    {
        var result = await repair.RepairSalesTaxPaymentGlAsync(companyId);
        if (!result.Success)
        {
            logger.LogWarning(
                "Sales tax payment GL repair failed for company {CompanyId}: {Message}",
                companyId,
                result.Message);
            continue;
        }

        if (result.OpeningsFlipped > 0 || result.PaymentsReposted > 0)
        {
            logger.LogInformation(
                "Sales tax payment GL repaired for company {CompanyId}: openings flipped {OpeningsFlipped}, payments reposted {PaymentsReposted}",
                companyId,
                result.OpeningsFlipped,
                result.PaymentsReposted);
        }
    }
}

static async Task EnsureOpeningBalanceEquityBalancedAsync(IServiceProvider services)
{
    using var scope = services.CreateScope();
    var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
    var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    var companyIds = await unitOfWork.Repository<PakistanAccountingERP.Domain.Entities.Company>()
        .Query()
        .Where(c => !c.IsDeleted)
        .Select(c => c.Id)
        .ToListAsync();

    foreach (var companyId in companyIds)
    {
        var result = await repair.ReplugOpeningBalanceEquityAsync(companyId);
        if (!result.Success)
        {
            logger.LogWarning(
                "Opening Balance Equity auto-balance failed for company {CompanyId}: {Message}",
                companyId,
                result.Message);
            continue;
        }

        var tbGap = result.TrialBalanceDebits - result.TrialBalanceCredits;
        if (Math.Abs(tbGap) >= 0.01m)
        {
            logger.LogWarning(
                "Trial balance still out for company {CompanyId} after OBE replug: debits {Debits:N2}, credits {Credits:N2}, gap {Gap:N2}",
                companyId,
                result.TrialBalanceDebits,
                result.TrialBalanceCredits,
                tbGap);
        }

        if (Math.Abs(result.PreviousOpeningBalanceEquity - result.NewOpeningBalanceEquity) >= 0.01m)
        {
            logger.LogInformation(
                "Opening Balance Equity auto-balanced for company {CompanyId}: {Previous:N2} -> {New:N2} (TB debits {Debits:N2}, credits {Credits:N2})",
                companyId,
                result.PreviousOpeningBalanceEquity,
                result.NewOpeningBalanceEquity,
                result.TrialBalanceDebits,
                result.TrialBalanceCredits);
        }
    }
}

static bool TryRunRepairInventoryAssetFromQuickBooks(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 4
        || !string.Equals(args[0], "--repair-inventory-asset-qb", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var filePath = Path.GetFullPath(args[3]);

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.RepairInventoryAssetFromQuickBooksAsync(companyId, filePath).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Vendor bills updated: {result.VendorBillsUpdated}");
        Console.WriteLine($"Sales invoices updated: {result.SalesInvoicesUpdated}");
        Console.WriteLine($"QuickBooks closing: {result.QuickBooksClosingBalance:N2}");
        Console.WriteLine($"ERP closing (12110): {result.ErpClosingBalance:N2}");
        Console.WriteLine($"Difference: {result.DifferenceVsQuickBooks:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunRepairVendorBillsFromQuickBooksAp(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 4
        || !string.Equals(args[0], "--repair-vendor-bills-ap", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var filePath = Path.GetFullPath(args[3]);
    var applyFixes = !args.Any(a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase));

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.RepairVendorBillsFromQuickBooksApAsync(companyId, filePath, applyFixes)
            .GetAwaiter()
            .GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Bills checked: {result.BillsChecked}");
        Console.WriteLine($"Bills updated: {result.BillsUpdated}");
        Console.WriteLine($"Missing in ERP: {result.BillsMissingInErp}");
        Console.WriteLine($"Missing in QuickBooks file: {result.BillsMissingInQuickBooks}");
        Console.WriteLine($"QuickBooks AP balance: {result.QuickBooksClosingBalance:N2}");
        Console.WriteLine($"ERP AP balance: {result.ErpAccountsPayableBalance:N2}");
        Console.WriteLine($"Difference: {result.DifferenceVsQuickBooks:N2}");

        foreach (var mismatch in result.Mismatches)
        {
            Console.WriteLine(
                $"{mismatch.RefNo} | {mismatch.ErpBillNumber ?? "MISSING"} | {mismatch.VendorName} | QB {mismatch.QuickBooksNetAmount:N2} | ERP {mismatch.ErpNetAmount:N2} | Diff {mismatch.Difference:N2}");
        }

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunRepairDeletedSalesInvoiceInventory(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--repair-deleted-invoice-inventory", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    string? invoiceNumber = null;
    for (var i = 3; i < args.Length - 1; i++)
    {
        if (string.Equals(args[i], "--invoice-number", StringComparison.OrdinalIgnoreCase))
        {
            invoiceNumber = args[i + 1];
            break;
        }
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.RepairDeletedSalesInvoiceInventoryAsync(companyId, invoiceNumber)
            .GetAwaiter()
            .GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Inventory transactions removed: {result.InventoryTransactionsRemoved}");
        Console.WriteLine($"Journal entries removed: {result.JournalEntriesRemoved}");
        Console.WriteLine($"Items updated: {result.ItemsUpdated}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunRepairUnderstatedSalesInvoiceCogs(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--repair-invoice-cogs", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    string? invoiceNumber = null;
    for (var i = 3; i < args.Length - 1; i++)
    {
        if (string.Equals(args[i], "--invoice-number", StringComparison.OrdinalIgnoreCase))
        {
            invoiceNumber = args[i + 1];
            break;
        }
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.RepairUnderstatedSalesInvoiceCogsAsync(companyId, invoiceNumber)
            .GetAwaiter()
            .GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Opening transactions fixed: {result.OpeningTransactionsFixed}");
        Console.WriteLine($"Invoices adjusted: {result.InvoicesAdjusted}");
        Console.WriteLine($"Total COGS adjusted: {result.TotalCogsAdjusted:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunAlignQbControlBalances(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--align-qb-control-balances", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    if (!TryParseCliDecimal(args, "--ar", out var arBalance)
        || !TryParseCliDecimal(args, "--ap", out var apBalance)
        || !TryParseCliDecimal(args, "--inventory", out var inventoryBalance))
    {
        Console.WriteLine("Usage: --align-qb-control-balances --company-id N --ar <balance> --ap <balance> --inventory <balance> [--further-tax <balance>] [--sales-tax-18 <balance>]");
        exitCode = 1;
        return true;
    }

    decimal? furtherTax = null;
    decimal? salesTax18 = null;
    if (TryParseCliDecimal(args, "--further-tax", out var furtherTaxValue))
    {
        furtherTax = furtherTaxValue;
    }

    if (TryParseCliDecimal(args, "--sales-tax-18", out var salesTax18Value))
    {
        salesTax18 = salesTax18Value;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.AlignControlAccountsToQuickBooksAsync(
                companyId,
                arBalance,
                apBalance,
                inventoryBalance,
                furtherTax,
                salesTax18)
            .GetAwaiter()
            .GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"AR (11110): {result.AccountsReceivableBalance:N2}");
        Console.WriteLine($"AP (20000): {result.AccountsPayableBalance:N2}");
        Console.WriteLine($"Inventory (12110): {result.InventoryBalance:N2}");
        if (result.FurtherTaxBalance.HasValue)
        {
            Console.WriteLine($"Further tax (25510): {result.FurtherTaxBalance:N2}");
        }

        if (result.SalesTax18Balance.HasValue)
        {
            Console.WriteLine($"Sales tax 18% (25520): {result.SalesTax18Balance:N2}");
        }

        Console.WriteLine($"OBE (30000): {result.OpeningBalanceEquity:N2}");
        Console.WriteLine($"Trial balance debits: {result.TrialBalanceDebits:N2}");
        Console.WriteLine($"Trial balance credits: {result.TrialBalanceCredits:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunDatabaseBackup(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 1
        || !string.Equals(args[0], "--run-database-backup", StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    var companyId = 0;
    for (var i = 1; i < args.Length - 1; i++)
    {
        if (string.Equals(args[i], "--company-id", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(args[i + 1], out companyId))
        {
            break;
        }
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var backup = scope.ServiceProvider.GetRequiredService<IDatabaseBackupService>();
        var result = backup.RunBackupAsync(JobRunType.Manual, BackupDestination.Online)
            .GetAwaiter()
            .GetResult();
        Console.WriteLine(result.Message ?? (result.Success ? "Backup completed." : "Backup failed."));
        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryRunAlignSalesTaxFromQuickBooks(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 4
        || !string.Equals(args[0], "--align-sales-tax-qb", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var filePath = Path.GetFullPath(args[3]);

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.AlignSalesTaxFromQuickBooksAsync(companyId, filePath)
            .GetAwaiter()
            .GetResult();

        Console.WriteLine(result.Message);
        if (result.FurtherTaxBalance.HasValue)
        {
            Console.WriteLine($"Further tax (25510): {result.FurtherTaxBalance:N2}");
        }

        if (result.SalesTax18Balance.HasValue)
        {
            Console.WriteLine($"Sales tax 18% (25520): {result.SalesTax18Balance:N2}");
        }

        if (result.FurtherTaxBalance.HasValue && result.SalesTax18Balance.HasValue)
        {
            Console.WriteLine(
                $"Combined display payable: {-(result.FurtherTaxBalance.Value + result.SalesTax18Balance.Value):N2}");
        }

        Console.WriteLine($"OBE (30000): {result.OpeningBalanceEquity:N2}");
        Console.WriteLine($"Trial balance debits: {result.TrialBalanceDebits:N2}");
        Console.WriteLine($"Trial balance credits: {result.TrialBalanceCredits:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static bool TryParseCliDecimal(string[] args, string flag, out decimal value)
{
    value = 0m;
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (!string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        return decimal.TryParse(args[i + 1], out value);
    }

    return false;
}

static bool TryRunAlignInventoryToStockSummary(string[] args, out int exitCode)
{
    exitCode = 0;

    if (args.Length < 3
        || !string.Equals(args[0], "--align-inventory-stock-summary", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(args[1], "--company-id", StringComparison.OrdinalIgnoreCase)
        || !int.TryParse(args[2], out var companyId))
    {
        return false;
    }

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApplication();

    var app = builder.Build();

    var scope = app.Services.CreateAsyncScope();
    try
    {
        var repair = scope.ServiceProvider.GetRequiredService<IGlRepairService>();
        var result = repair.AlignInventoryAssetToStockSummaryAsync(companyId)
            .GetAwaiter()
            .GetResult();

        Console.WriteLine(result.Message);
        Console.WriteLine($"Stock summary target: {result.QuickBooksClosingBalance:N2}");
        Console.WriteLine($"Old opening balance: {result.OldOpeningBalance:N2}");
        Console.WriteLine($"New opening balance: {result.NewOpeningBalance:N2}");
        Console.WriteLine($"Journal net: {result.JournalNet:N2}");
        Console.WriteLine($"ERP inventory balance: {result.ErpClosingBalance:N2}");
        Console.WriteLine($"Difference: {result.DifferenceVsQuickBooks:N2}");

        exitCode = result.Success ? 0 : 1;
    }
    finally
    {
        scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    return true;
}

static QuickBooksIifImportOptions ParseQuickBooksImportOptions(string[] args, int startIndex)
{
    var options = new QuickBooksIifImportOptions();

    for (var i = startIndex; i < args.Length; i++)
    {
        switch (args[i].ToLowerInvariant())
        {
            case "--customer-balances-csv" when i + 1 < args.Length:
                options.CustomerBalancesCsvPath = Path.GetFullPath(args[++i]);
                break;
            case "--vendor-balances-csv" when i + 1 < args.Length:
                options.VendorBalancesCsvPath = Path.GetFullPath(args[++i]);
                break;
            case "--open-invoices-csv" when i + 1 < args.Length:
                options.OpenInvoicesCsvPath = Path.GetFullPath(args[++i]);
                break;
            case "--open-bills-csv" when i + 1 < args.Length:
                options.OpenBillsCsvPath = Path.GetFullPath(args[++i]);
                break;
            case "--inventory-valuation-csv" when i + 1 < args.Length:
                options.InventoryValuationCsvPath = Path.GetFullPath(args[++i]);
                break;
            case "--opening-stock-quantity-only":
                options.OpeningStockQuantityOnly = true;
                break;
            case "--skip-master-data":
                options.SkipMasterData = true;
                break;
            case "--cutover-date" when i + 1 < args.Length
                && DateTime.TryParse(args[++i], out var cutoverDate):
                options.CutoverDate = cutoverDate.Date;
                break;
        }
    }

    return options;
}
