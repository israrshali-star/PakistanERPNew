using QuestPDF.Fluent;

namespace PakistanAccountingERP.Application.Common;

/// <summary>
/// Company 3 (AB TRADING) letterhead: header logo and a faint watermark behind invoices and receipts.
/// </summary>
public static class AbTradingBranding
{
    private static readonly Lazy<byte[]> LogoBytes = new(() => Load("ab-trading-logo.png"));
    private static readonly Lazy<byte[]> WatermarkBytes = new(() => Load("ab-trading-watermark.png"));

    public static bool Applies(int companyId) =>
        companyId == TradeInvoiceLayout.TradeInvoiceCompanyId;

    public static byte[] Logo => LogoBytes.Value;

    public static byte[] Watermark => WatermarkBytes.Value;

    public static void ApplyWatermark(PageDescriptor page)
    {
        page.Background()
            .AlignCenter()
            .AlignMiddle()
            .Width(400)
            .Image(Watermark);
    }

    private static byte[] Load(string fileName)
    {
        var assembly = typeof(AbTradingBranding).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Logo resource '{fileName}' was not found.");

        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Logo resource '{fileName}' could not be opened.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
