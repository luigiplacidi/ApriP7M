using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Test eseguiti solo su Windows: usano percorsi come "C:\…" o "\\server\…",
/// file aperti da un altro processo, nomi di file senza distinzione tra
/// maiuscole e minuscole o le chiavi del registro, che esistono solo lì
/// (l'app è solo per Windows). Sugli altri sistemi, come la CI su Linux,
/// compaiono come saltati con il motivo, invece di fallire.
/// </summary>
public sealed class OnlyOnWindowsFactAttribute : FactAttribute
{
    public OnlyOnWindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = OnlyOnWindows.Reason;
        }
    }
}

/// <inheritdoc cref="OnlyOnWindowsFactAttribute"/>
public sealed class OnlyOnWindowsTheoryAttribute : TheoryAttribute
{
    public OnlyOnWindowsTheoryAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = OnlyOnWindows.Reason;
        }
    }
}

internal static class OnlyOnWindows
{
    public const string Reason = "Solo su Windows: percorsi, file o registro di Windows.";
}
