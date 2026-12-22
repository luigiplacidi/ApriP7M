using ApriP7M.Core.Invoice;
using Xunit;

namespace ApriP7M.Core.Tests;

public class InvoiceDateFormatTests
{
    [Theory]
    [InlineData("2026-06-23", "23/06/2026")]
    [InlineData("2026-09-15+02:00", "15/09/2026")]
    [InlineData("2026-09-15Z", "15/09/2026")]
    [InlineData("2026-09-15-05:00", "15/09/2026")]
    [InlineData(" 2026-01-05 ", "05/01/2026")]
    [InlineData("", "")]
    [InlineData("30 giorni data fattura", "30 giorni data fattura")] // non è una data: resta com'è
    [InlineData("2026-13-45", "2026-13-45")]
    public void Format_ShowsItalianDate(string raw, string expected)
    {
        Assert.Equal(expected, InvoiceDateFormat.ToItalian(raw));
    }

    [Fact]
    public void Format_Null_IsEmpty()
    {
        Assert.Equal("", InvoiceDateFormat.ToItalian(null));
    }
}
