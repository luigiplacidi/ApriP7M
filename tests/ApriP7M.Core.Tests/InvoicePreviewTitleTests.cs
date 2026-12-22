using ApriP7M.Core.Invoice;
using Xunit;

namespace ApriP7M.Core.Tests;

public class InvoicePreviewTitleTests
{
    [Fact]
    public void BuildsFullTitleWithFormattedDate()
    {
        var summary = new InvoiceSummary
        {
            SupplierName = "Acme S.r.l.",
            Number = "2026/001",
            Date = "2026-01-15"
        };

        Assert.Equal("Acme S.r.l. · n. 2026/001 · 15/01/2026", InvoicePreviewTitle.Build(summary));
    }

    [Fact]
    public void KeepsDateAsIsWhenNotIsoFormat()
    {
        var summary = new InvoiceSummary
        {
            SupplierName = "Acme S.r.l.",
            Number = "2026/001",
            Date = "15-01-2026"
        };

        Assert.Equal("Acme S.r.l. · n. 2026/001 · 15-01-2026", InvoicePreviewTitle.Build(summary));
    }

    [Fact]
    public void OmitsMissingSupplierGracefully()
    {
        var summary = new InvoiceSummary
        {
            SupplierName = "",
            Number = "2026/001",
            Date = "2026-01-15"
        };

        Assert.Equal("n. 2026/001 · 15/01/2026", InvoicePreviewTitle.Build(summary));
    }

    [Fact]
    public void OmitsMissingNumberGracefully()
    {
        var summary = new InvoiceSummary
        {
            SupplierName = "Acme S.r.l.",
            Number = "",
            Date = "2026-01-15"
        };

        Assert.Equal("Acme S.r.l. · 15/01/2026", InvoicePreviewTitle.Build(summary));
    }

    [Fact]
    public void OmitsMissingDateGracefully()
    {
        var summary = new InvoiceSummary
        {
            SupplierName = "Acme S.r.l.",
            Number = "2026/001",
            Date = ""
        };

        Assert.Equal("Acme S.r.l. · n. 2026/001", InvoicePreviewTitle.Build(summary));
    }

    [Fact]
    public void ReturnsEmptyWhenNothingUsable()
    {
        var summary = new InvoiceSummary { SupplierName = "", Number = "", Date = "" };

        Assert.Equal("", InvoicePreviewTitle.Build(summary));
    }
}
