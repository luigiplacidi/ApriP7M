using ApriP7M.Core.Diagnostics;
using Xunit;

namespace ApriP7M.Core.Tests;

public class CrashSessionTests : IDisposable
{
    private static readonly DateTime When = new(2026, 10, 15, 9, 30, 0, DateTimeKind.Utc);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "apri-crash-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void TakePending_ShowsACrashOnlyOnce_EvenIfTheUserNeverAnswers()
    {
        var first = new CrashSession(_folder);
        first.Start("1.1.0", "10.0.26100", When);
        first.SaveReport("InvalidOperationException (0x80131509): dettagli veri");
        first.End();

        // Avvio dopo il crash: l'avviso viene mostrato e la finestra chiusa senza rispondere.
        var next = new CrashSession(_folder);
        next.Start("1.1.0", "10.0.26100", When);
        Assert.True(next.TakePending(out var report));
        Assert.Contains("dettagli veri", report);
        next.End();

        // Avvio successivo: nessun avviso.
        var third = new CrashSession(_folder);
        third.Start("1.1.0", "10.0.26100", When);
        Assert.False(third.TakePending(out _));
        Assert.False(third.TryReadPending(out _));
    }

    [Fact]
    public void TakePending_ANewCrashAfterwardsIsProposedAgain()
    {
        var first = new CrashSession(_folder);
        first.Start("1.1.0", "10.0.26100", When);
        first.SaveReport("primo crash");
        first.End();

        var second = new CrashSession(_folder);
        second.Start("1.1.0", "10.0.26100", When);
        Assert.True(second.TakePending(out _));
        second.SaveReport("secondo crash");

        var third = new CrashSession(_folder);
        third.Start("1.1.0", "10.0.26100", When);
        Assert.True(third.TakePending(out var report));
        Assert.Contains("secondo crash", report);
    }

    [Fact]
    public void UncleanExit_ProducesReportOnlyWhenNoOtherReport()
    {
        new CrashSession(_folder).Start("1.1.0", "10.0.26100", When); // poi la sessione "muore"

        var next = new CrashSession(_folder);
        next.Start("1.1.0", "10.0.26100", When);

        Assert.True(next.TryReadPending(out var report));
        Assert.Contains("senza passare dalla chiusura normale", report);
    }

    [Fact]
    public void UncleanExit_KeepsTheDetailedReportWhenThereIsOne()
    {
        var first = new CrashSession(_folder);
        first.Start("1.1.0", "10.0.26100", When);
        first.SaveReport("InvalidOperationException (0x80131509): dettagli veri");

        var next = new CrashSession(_folder);
        next.Start("1.1.0", "10.0.26100", When);

        Assert.True(next.TryReadPending(out var report));
        Assert.Contains("dettagli veri", report);
        Assert.DoesNotContain("senza passare dalla chiusura normale", report);
    }

    [Fact]
    public void CleanExit_LeavesNothingToSend()
    {
        var first = new CrashSession(_folder);
        first.Start("1.1.0", "10.0.26100", When);
        first.End();

        var next = new CrashSession(_folder);
        next.Start("1.1.0", "10.0.26100", When);

        Assert.False(next.TryReadPending(out _));
    }

    [Fact]
    public void SecondCopyOfTheApp_IsNotACrash()
    {
        // Due file aperti con doppio clic: due processi. La prima copia è ancora
        // viva, quindi la sua sessione aperta non è un crash.
        new CrashSession(_folder, processId: 100, isRunning: _ => true).Start("1.1.0", "10.0.26100", When);

        var second = new CrashSession(_folder, processId: 200, isRunning: pid => pid == 100);
        second.Start("1.1.0", "10.0.26100", When);

        Assert.False(second.TryReadPending(out _));
    }

    [Fact]
    public void SessionLeftOpenBeforeARestartOfWindows_IsNotACrash()
    {
        // App lasciata aperta e PC spento o riavviato: Windows chiude tutto
        // senza passare dalla chiusura della finestra. Non è un errore.
        new CrashSession(_folder, processId: 100, isRunning: _ => false).Start("1.1.0", "10.0.26100", When);
        foreach (var file in Directory.GetFiles(_folder, CrashSession.SessionFilePrefix + "*"))
        {
            File.SetLastWriteTimeUtc(file, When.AddHours(-10));
        }

        var afterReboot = new CrashSession(_folder, processId: 200, isRunning: _ => false, bootTimeUtc: () => When.AddHours(-1));
        afterReboot.Start("1.1.0", "10.0.26100", When);

        Assert.False(afterReboot.TryReadPending(out _));
    }

    [Fact]
    public void UndeletableOldMarker_StillMarksTheNewSession()
    {
        // Un segno vecchio che non si riesce a cancellare (bloccato da un altro
        // programma) non deve spegnere il controllo per la sessione nuova.
        Directory.CreateDirectory(_folder);
        var stale = Path.Combine(_folder, CrashSession.SessionFilePrefix + "-100");
        File.WriteAllText(stale, "");
        using var locked = new FileStream(stale, FileMode.Open, FileAccess.Read, FileShare.None);

        var session = new CrashSession(_folder, processId: 200, isRunning: _ => false);
        session.Start("1.1.0", "10.0.26100", When);

        Assert.True(File.Exists(Path.Combine(_folder, CrashSession.SessionFilePrefix + "-200")));
    }

    [Fact]
    public void UncleanExit_IncludesLastLogLines()
    {
        new CrashSession(_folder).Start("1.1.0", "10.0.26100", When); // sessione che poi "muore"

        Directory.CreateDirectory(_folder);
        var logPath = Path.Combine(_folder, "crash.log");
        File.WriteAllLines(logPath, new[] { "riga uno del log", "riga due del log" });
        var recentLog = string.Join("\n", File.ReadAllLines(logPath));

        var next = new CrashSession(_folder);
        next.Start("1.1.0", "10.0.26100", When, recentLog);

        Assert.True(next.TryReadPending(out var report));
        Assert.Contains("riga due del log", report);
    }

    [Fact]
    public void DiscardPending_RemovesTheReport()
    {
        var session = new CrashSession(_folder);
        session.SaveReport("qualcosa");
        session.DiscardPending();

        Assert.False(session.TryReadPending(out _));
    }
}
