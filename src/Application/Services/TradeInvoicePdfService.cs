using PakistanAccountingERP.Application.Common;
using PakistanAccountingERP.Application.DTOs;
using PakistanAccountingERP.Application.Interfaces.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PakistanAccountingERP.Application.Services;

public class TradeInvoicePdfService : ITradeInvoicePdfService
{
    private static readonly Color BorderGray = Color.FromHex("#333333");

    static TradeInvoicePdfService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        _ = UrduPdfFont.Family;
    }

    public byte[] GeneratePdf(TradeInvoicePrintDto model)
    {
        var labels = TradeDocumentPdfLabels.For(model.UseUrdu);
        var fontFamily = model.UseUrdu ? UrduPdfFont.Family : "Arial";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontSize(9).FontFamily(fontFamily));

                AbTradingBranding.ApplyWatermark(page);

                page.Content().Column(column =>
                {
                    column.Item().Element(c => ComposeHeader(c, model, labels));
                    column.Item().PaddingTop(10).Element(c => ComposeLinesTable(c, model, labels));
                    column.Item().PaddingTop(10).Element(c => ComposeFooter(c, model, labels));
                });
            });
        }).GeneratePdf();
    }

    private static void ComposeHeader(IContainer container, TradeInvoicePrintDto model, TradeDocumentPdfLabels labels)
    {
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Column(left =>
                {
                    left.Item().Width(108).Image(AbTradingBranding.Logo);

                    left.Item().PaddingTop(8).Text(model.CustomerName).FontSize(10);
                });

                row.ConstantItem(130).Border(1).BorderColor(BorderGray).Padding(6).Column(right =>
                {
                    right.Item().Row(r =>
                    {
                        r.ConstantItem(52).Text(labels.Date).SemiBold();
                        r.RelativeItem().Text(model.InvoiceDate.ToString("dd/MM/yyyy"));
                    });
                    right.Item().PaddingTop(4).Row(r =>
                    {
                        r.ConstantItem(52).Text(labels.InvoiceNumber).SemiBold();
                        r.RelativeItem().Text(model.InvoiceNumber);
                    });
                });
            });
        });
    }

    private static void ComposeLinesTable(IContainer container, TradeInvoicePrintDto model, TradeDocumentPdfLabels labels)
    {
        var weightLines = model.Lines
            .Where(l => TradeInvoiceLayout.CountsTowardWeightAndCartonTotals(l.ItemType, l.ItemCode))
            .ToList();
        var totalCartons = weightLines.Sum(l => l.Cartons);
        var totalQty = weightLines.Sum(l => l.Quantity);
        var totalAmount = model.Lines.Sum(l => l.Amount);

        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(3.2f);
                columns.RelativeColumn(1.5f);
                columns.ConstantColumn(58);
                columns.ConstantColumn(72);
                columns.ConstantColumn(62);
                columns.ConstantColumn(84);
            });

            table.Header(header =>
            {
                HeaderCell(header.Cell(), labels.Description);
                HeaderCell(header.Cell(), labels.CartonDescription);
                HeaderCell(header.Cell(), labels.NoOfCtn);
                HeaderCell(header.Cell(), labels.Qty);
                HeaderCell(header.Cell(), labels.Rate);
                HeaderCell(header.Cell(), labels.Amount);
            });

            foreach (var line in model.Lines)
            {
                TextCell(table.Cell(), line.Description);
                TextCell(table.Cell(), line.CartonDescription ?? string.Empty);
                NumberCell(table.Cell(), FormatQty(line.Cartons));
                NumberCell(table.Cell(), FormatQty(line.Quantity));
                NumberCell(table.Cell(), TradeInvoiceLayout.FormatAmount(line.Rate));
                NumberCell(table.Cell(), TradeInvoiceLayout.FormatAmount(line.Amount));
            }

            TextCell(table.Cell().ColumnSpan(2), labels.Total, bold: true);
            NumberCell(table.Cell(), FormatQty(totalCartons), bold: true);
            NumberCell(table.Cell(), FormatQty(totalQty), bold: true);
            TextCell(table.Cell(), string.Empty);
            NumberCell(table.Cell(), TradeInvoiceLayout.FormatAmount(totalAmount), bold: true);
        });
    }

    private static void ComposeFooter(IContainer container, TradeInvoicePrintDto model, TradeDocumentPdfLabels labels)
    {
        container.Row(row =>
        {
            row.RelativeItem().Border(1).BorderColor(BorderGray).Padding(8).Column(left =>
            {
                left.Item().Text(labels.CustomerTotalBalance).Bold();
                left.Item().PaddingTop(6)
                    .Text($"PKR {TradeInvoiceLayout.FormatAmount(model.CustomerTotalBalance)}")
                    .FontSize(11);
            });

            row.ConstantItem(210).Border(1).BorderColor(BorderGray).Padding(8).Column(right =>
            {
                right.Item().Row(r =>
                {
                    r.RelativeItem().Text($"{labels.SalesTax} ({TradeInvoiceLayout.FormatTaxRatePrecise(model.TaxRateDisplay)}%)");
                    r.ConstantItem(96).AlignRight().Text($"PKR {TradeInvoiceLayout.FormatAmount(model.TaxAmount)}");
                });
                right.Item().PaddingTop(8).Row(r =>
                {
                    r.RelativeItem().Text(labels.Total).Bold();
                    r.ConstantItem(96).AlignRight().Text($"PKR {TradeInvoiceLayout.FormatAmount(model.NetTotal)}").Bold();
                });
            });
        });
    }

    private static void HeaderCell(IContainer container, string text)
    {
        container.Border(1).BorderColor(BorderGray).Background(Colors.Grey.Lighten4)
            .PaddingVertical(5).PaddingHorizontal(3)
            .AlignMiddle()
            .Text(text).SemiBold().FontSize(8).LineHeight(1.15f);
    }

    private static void TextCell(IContainer container, string text, bool bold = false)
    {
        var item = container.Border(1).BorderColor(BorderGray)
            .PaddingVertical(4).PaddingHorizontal(3)
            .AlignMiddle()
            .Text(text).FontSize(8).LineHeight(1.15f);
        if (bold)
        {
            item.Bold();
        }
    }

    private static void NumberCell(IContainer container, string text, bool bold = false)
    {
        container.Border(1).BorderColor(BorderGray)
            .PaddingVertical(5).PaddingHorizontal(3)
            .AlignMiddle()
            .Text(block =>
            {
                block.AlignRight();
                var span = block.Span(text).FontSize(8);
                if (bold)
                {
                    span.Bold();
                }
            });
    }

    private static string FormatQty(decimal value) =>
        value % 1 == 0 ? ((int)value).ToString() : value.ToString("N2", TradeInvoiceLayout.NumberCulture);
}
