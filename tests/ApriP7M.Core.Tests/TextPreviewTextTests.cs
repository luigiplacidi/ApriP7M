using System.Text;
using ApriP7M.Core.Diagnostics;
using Xunit;

namespace ApriP7M.Core.Tests;

public class TextPreviewTextTests
{
    [Fact]
    public void Small_IsShownWhole()
    {
        var (text, truncated) = TextPreviewText.Truncate(Encoding.UTF8.GetBytes("<a>ciao</a>"), 1024);
        Assert.Equal("<a>ciao</a>", text);
        Assert.False(truncated);
    }

    [Fact]
    public void Large_IsCutWithoutBreakingCharacters()
    {
        var bytes = Encoding.UTF8.GetBytes(new string('è', 2000)); // 2 byte ciascuna
        var (text, truncated) = TextPreviewText.Truncate(bytes, 1001);
        Assert.True(truncated);
        Assert.DoesNotContain('�', text);
        Assert.Equal(500, text.Length);
    }
}
