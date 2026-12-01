using System.Globalization;
using PakistanAccountingERP.Application.Common;
using PakistanAccountingERP.Application.DTOs;
using PakistanAccountingERP.Application.Interfaces.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PakistanAccountingERP.Application.Services;

public class CustomerReceiptPdfService : ICustomerReceiptPdfService
{
    private static readonly CultureInfo NumberCulture = CultureInfo.GetCultureInfo("en-PK");
    private static readonly Color BorderColor = Color.FromHex("#333333");

    static CustomerReceiptPdfService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        _ = UrduPdfFont.Family;
    }

    public byte[] GeneratePdf(CustomerReceiptPdfDto model)
    {
        var labels = CustomerReceiptPdfLabels.For(model.UseUrdu);
        var fontFamily = model.UseUrdu ? UrduPdfFont.Family : "Arial";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                // A4 portrait, compact so a typical receipt prints on the top half of the sheet.
                page.Size(PageSizes.A4);
                page.Margin(12);
                page.DefaultTextStyle(x => x.FontSize(9).FontFamily(fontFamily));

                var branded = AbTradingBranding.Applies(model.CompanyId);
                if (branded)
                {
                    AbTradingBranding.ApplyWatermark(page);
                }

                page.Content().Column(column =>
                {
                    column.Item().Row(row =>
                    {
                        if (branded)
                        {
                            row.ConstantItem(168).AlignLeft().AlignMiddle().Image(AbTradingBranding.Logo);
                        }
                        else
                        {
                            row.RelativeItem().AlignLeft().AlignMiddle().Text(model.CompanyName).FontSize(10);
                        }

                        row.RelativeItem().AlignRight().AlignMiddle().Text(labels.PaymentReceipt).Bold().FontSize(13);
                    });

                    column.Item().PaddingTop(8).Element(c => ComposeReceivedFromBox(c, model, labels));
                    column.Item().PaddingTop(8).Row(row =>
                    {
                        row.RelativeItem().Element(c => ComposeLeftDetailsTable(c, model, labels));
                        row.ConstantItem(8);
                        row.RelativeItem().Element(c => ComposeRightAmountTable(c, model, labels));
                    });

                    column.Item().PaddingTop(8).Text(labels.InvoicesPaid).Bold().FontSize(10);
                    column.Item().PaddingTop(4).Element(c => ComposeInvoicesPaidTable(c, model, labels));

                    column.Item().PaddingTop(6).AlignRight()
                        .Text($"{labels.ReceiptNumber}: {model.ReceiptNumber}  ·  {labels.Printed} {DateTime.Now:dd/MM/yyyy HH:mm}")
                        .FontSize(7).FontColor(Colors.Grey.Darken1);
                });
            });
        }).GeneratePdf();
    }

    private static void ComposeReceivedFromBox(
        IContainer container,
        CustomerReceiptPdfDto model,
        CustomerReceiptPdfLabels labels)
    {
        container.Border(1).BorderColor(BorderColor).Padding(6).Column(box =>
        {
            box.Item().AlignCenter().Text(labels.ReceivedFrom).Bold().FontSize(9);
            box.Item().PaddingTop(4).AlignCenter().Text(model.CustomerName).Bold().FontSize(12);
        });
    }

    private static void ComposeLeftDetailsTable(
        IContainer container,
        CustomerReceiptPdfDto model,
        CustomerReceiptPdfLabels labels)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(1.1f);
                columns.RelativeColumn(1.4f);
            });

            AddDetailRow(table, labels.Date, model.ReceiptDate.ToString("dd/MM/yyyy"));
            AddDetailRow(table, labels.PaymentMethod, model.PaymentMethodLabel);
            AddDetailRow(table, labels.CheckRefNo, ResolveCheckRefNo(model));
            AddDetailRow(
                table,
                labels.AmountInWords,
                AmountInWords.ToRupeesInMillions(model.Amount),
                valueFontSize: 8);
        });
    }

    private static void ComposeRightAmountTable(
        IContainer container,
        CustomerReceiptPdfDto model,
        CustomerReceiptPdfLabels labels)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(1.2f);
                columns.RelativeColumn(1f);
            });

            AddDetailRow(table, labels.PaymentAmount, $"PKR {FormatAmount(model.Amount)}", valueBold: true);
            if (model.RemainingBalance.HasValue)
            {
                AddDetailRow(
                    table,
                    labels.RemainingBalance,
                    $"PKR {FormatAmount(model.RemainingBalance.Value)}",
                    valueBold: true);
            }
            else
            {
                AddDetailRow(table, labels.TotalAmountDue, $"PKR {FormatAmount(model.TotalAmountDue)}", valueBold: true);
            }
        });
    }

    private static void ComposeInvoicesPaidTable(
        IContainer container,
        CustomerReceiptPdfDto model,
        CustomerReceiptPdfLabels labels)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(1.2f);
                columns.RelativeColumn(1f);
                columns.RelativeColumn(1f);
            });

            table.Header(header =>
            {
                header.Cell().Element(HeaderCell).Text(labels.InvoiceNumber);
                header.Cell().Element(HeaderCell).Text(labels.Date);
                header.Cell().Element(HeaderCell).AlignRight().Text(labels.Amount);
            });

            var invoices = model.InvoicesPaid;
            if (invoices is null || invoices.Count == 0)
            {
                table.Cell().ColumnSpan(3).Element(BodyCell).AlignCenter()
                    .Text("—").FontColor(Colors.Grey.Darken1);
                return;
            }

            foreach (var invoice in invoices)
            {
                table.Cell().Element(BodyCell).Text(invoice.InvoiceNumber);
                table.Cell().Element(BodyCell)
                    .Text(invoice.InvoiceDate.HasValue ? invoice.InvoiceDate.Value.ToString("dd/MM/yyyy") : "—");
                table.Cell().Element(BodyCell).AlignRight()
                    .Text($"PKR {FormatAmount(invoice.AppliedAmount)}");
            }

            if (model.RemainingBalance.HasValue && model.Amount > invoices.Sum(i => i.AppliedAmount))
            {
                var unallocated = model.Amount - invoices.Sum(i => i.AppliedAmount);
                if (unallocated > 0m)
                {
                    table.Cell().Element(BodyCell).Text(labels.Unallocated);
                    table.Cell().Element(BodyCell).Text("—");
                    table.Cell().Element(BodyCell).AlignRight()
                        .Text($"PKR {FormatAmount(unallocated)}");
                }
            }
        });
    }

    private static void AddDetailRow(
        TableDescriptor table,
        string label,
        string value,
        bool valueBold = false,
        float valueFontSize = 9)
    {
        table.Cell().Element(LabelCell).Text(label);
        table.Cell().Element(BodyCell).Text(text =>
        {
            var span = text.Span(value).FontSize(valueFontSize);
            if (valueBold)
            {
                span.Bold();
            }
        });
    }

    private static IContainer LabelCell(IContainer container) =>
        container.Border(1).BorderColor(BorderColor).Padding(4).DefaultTextStyle(x => x.SemiBold());

    private static IContainer BodyCell(IContainer container) =>
        container.Border(1).BorderColor(BorderColor).Padding(4);

    private static IContainer HeaderCell(IContainer container) =>
        container.Border(1).BorderColor(BorderColor).Padding(4).DefaultTextStyle(x => x.SemiBold().FontSize(8));

    private static string ResolveCheckRefNo(CustomerReceiptPdfDto model)
    {
        if (!string.IsNullOrWhiteSpace(model.ChequeNumber))
        {
            return model.ChequeNumber.Trim();
        }

        if (!string.IsNullOrWhiteSpace(model.Notes)
            && model.PaymentMethodLabel.Contains("Bank Transfer", StringComparison.OrdinalIgnoreCase))
        {
            return model.Notes.Trim();
        }

        return "—";
    }

    private static string FormatAmount(decimal value) =>
        value.ToString("N2", NumberCulture);
}
