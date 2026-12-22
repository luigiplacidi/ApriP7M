using ApriP7M.Core.Diagnostics;
using Xunit;

namespace ApriP7M.Core.Tests.Pdf;

internal static class CrashThrower
{
    public static void Throw() => throw new InvalidOperationException("dal renderer");
}

public class CrashReportFrameTests
{
    [Fact]
    public void Format_KeepsFramesFromNamespacesNamedLikeFileTypes()
    {
        // "Pdf", "Xml", "P7m", "Zip" nei namespace non sono nomi di file: lo
        // stack deve restare leggibile, è proprio quello che serve per correggere.
        Exception ex;
        try
        {
            CrashThrower.Throw();
            return;
        }
        catch (Exception caught)
        {
            ex = caught;
        }

        var text = CrashReport.Format(ex, "AppDomain", "1.1.0", "10.0.26100", DateTime.UtcNow);

        Assert.Contains("at ApriP7M.Core.Tests.Pdf.CrashThrower.Throw()", text);
        Assert.DoesNotContain("<file:", text);
    }

    [Theory]
    [InlineData("AppDomain", true)]
    [InlineData("UI", false)]
    [InlineData("Task", false)]
    public void OnlyFatalErrorsAskToSend(string source, bool expected)
    {
        // Gli errori gestiti (l'app resta aperta) vanno solo nel registro:
        // chiedere ogni volta di mandarli sarebbe rumore.
        Assert.Equal(expected, CrashReport.ShouldAskToSend(source));
    }
}
