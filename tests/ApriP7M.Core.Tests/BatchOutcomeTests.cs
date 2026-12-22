using System.Text;
using ApriP7M.Core.Batch;
using ApriP7M.Core.Signatures;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Esito di "Converti tanti documenti": il colore dice la gravità (verde se
/// almeno un documento è pronto, giallo solo per interruzione o firme che non
/// corrispondono, rosso se nessuno è pronto), le parole sono coerenti e il
/// consiglio promette solo quello che le impostazioni fanno davvero.
/// </summary>
public class BatchOutcomeTests
{
    private const string Advice = "Prova a scaricare di nuovo questi file e riconvertili.";
    private const string AdviceWithAlreadyDone =
        "Prova a scaricare di nuovo questi file e riconvertili: quelli già pronti non vengono rifatti.";
    private const string DestinationAdvice =
        "Controlla che la cartella dei PDF si possa usare e che ci sia spazio, poi riprova.";

    private static readonly SignatureInfo BrokenSignature =
        new(1, "ROSSI MARIO", null, null, null, null, null, SignatureIntegrity.Broken, null, null);

    private static BatchItemResult Ok(string name = "a.p7m") => BatchItemResult.Converted(name, name + ".pdf", null, null);

    private static BatchItemResult Broken(string name = "b.p7m") => new()
    {
        SourcePath = name, OutputPath = name + ".pdf", Status = BatchItemStatus.Converted, Signatures = [BrokenSignature]
    };

    private static BatchItemResult Failed(string name = "rotto.p7m")
        => BatchItemResult.Failed(name, "Il file è rovinato.", failureKind: BatchFailureKind.Unreadable);

    private static BatchItemResult FailedOther(string name = "fsm.xml")
        => BatchItemResult.Failed(name, "È una fattura elettronica semplificata.");

    private static BatchItemResult FailedWriting(string name = "a.p7m")
        => BatchItemResult.Failed(name, "Non si può scrivere in questa cartella: il disco o la chiavetta sono pieni.",
            failureKind: BatchFailureKind.Destination);

    private static BatchItemResult Skipped(string name = "x.dat.p7m") => BatchItemResult.Skipped(name, "Saltato.");

    private static BatchConversionResult Result(bool canceled = false, bool skipsAlreadyConverted = false,
        params BatchItemResult[] items)
        => new() { Items = items, Canceled = canceled, SkipsAlreadyConverted = skipsAlreadyConverted };

    // ---- Icona della riga ----------------------------------------------------------

    [Fact]
    public void OnlyABrokenSignature_IsASevereRow()
    {
        // Rossa solo la firma che non corrisponde; ocra i non convertiti e i saltati.
        Assert.True(BatchOutcome.IsSevereProblem(Broken()));
        Assert.False(BatchOutcome.IsSevereProblem(Failed()));
        Assert.False(BatchOutcome.IsSevereProblem(FailedWriting()));
        Assert.False(BatchOutcome.IsSevereProblem(Skipped()));
        Assert.False(BatchOutcome.IsSevereProblem(Ok()));
    }

    // ---- Gravità ------------------------------------------------------------------

    [Fact]
    public void ReadyAndSomeFailed_IsSuccess()
    {
        var outcome = BatchOutcome.For(Result(items: [Ok(), Ok("c.p7m"), Failed()]));

        Assert.Equal(BatchOutcomeSeverity.Success, outcome.Severity);
        Assert.Equal("Finito: 2 PDF pronti", outcome.Title);
        Assert.True(outcome.HasRowsToReview);
    }

    [Fact]
    public void ReadyAndSomeSkipped_IsSuccess()
        => Assert.Equal(BatchOutcomeSeverity.Success, BatchOutcome.For(Result(items: [Ok(), Skipped()])).Severity);

    [Fact]
    public void AllGood_IsSuccess_WithNoRowsToReview()
    {
        var outcome = BatchOutcome.For(Result(items: [Ok(), Ok("c.p7m")]));

        Assert.Equal(BatchOutcomeSeverity.Success, outcome.Severity);
        Assert.False(outcome.HasRowsToReview);
        Assert.Null(outcome.ProblemAdvice);
    }

    [Fact]
    public void BrokenSignature_IsWarning()
    {
        var outcome = BatchOutcome.For(Result(items: [Ok(), Broken()]));

        Assert.Equal(BatchOutcomeSeverity.Warning, outcome.Severity);
        Assert.True(outcome.HasRowsToReview);
    }

    [Fact]
    public void Canceled_IsWarning()
        => Assert.Equal(BatchOutcomeSeverity.Warning, BatchOutcome.For(Result(canceled: true, items: [Ok()])).Severity);

    [Fact]
    public void NothingReady_IsError()
    {
        var outcome = BatchOutcome.For(Result(items: [Failed(), Skipped()]));

        Assert.Equal(BatchOutcomeSeverity.Error, outcome.Severity);
        Assert.True(outcome.HasRowsToReview);
    }

    [Fact]
    public void NothingNew_ButOlderDocumentsReady_IsWarning_NotError()
    {
        // Si rifà la conversione: i documenti di prima sono già pronti, il file
        // rotto è ancora rotto. Non è "nessun PDF creato" in rosso.
        var outcome = BatchOutcome.For(Result(skipsAlreadyConverted: true,
            items: [BatchItemResult.AlreadyConverted("a.p7m", "k"), BatchItemResult.AlreadyConverted("c.p7m", "k2"), Failed()]));

        Assert.Equal(BatchOutcomeSeverity.Warning, outcome.Severity);
        Assert.Equal("Nessun PDF nuovo", outcome.Title);
        Assert.True(outcome.HasRowsToReview);
    }

    [Fact]
    public void NothingNew_AndNothingReadyFromBefore_StaysError()
    {
        var outcome = BatchOutcome.For(Result(skipsAlreadyConverted: true, items: [Failed()]));

        Assert.Equal(BatchOutcomeSeverity.Error, outcome.Severity);
        Assert.Equal("Nessun PDF creato", outcome.Title);
    }

    [Fact]
    public void AlreadyAllConverted_StaysSuccess()
    {
        var outcome = BatchOutcome.For(Result(items: [BatchItemResult.AlreadyConverted("a.p7m", "k")]));

        Assert.Equal(BatchOutcomeSeverity.Success, outcome.Severity);
        Assert.False(outcome.HasRowsToReview);
    }

    // ---- Parole -------------------------------------------------------------------

    [Fact]
    public void CountLine_SaysNotConverted_NotWithProblems()
    {
        var one = BatchOutcome.For(Result(items: [Ok(), Failed()]));
        var two = BatchOutcome.For(Result(items: [Ok(), Failed(), Failed("altro.p7m")]));

        Assert.Contains("1 non convertito", one.CountParts);
        Assert.Contains("2 non convertiti", two.CountParts);
        Assert.DoesNotContain(two.CountParts, p => p.Contains("con problemi"));
    }

    [Fact]
    public void ProblemListTitle_IsNotConverted_UnlessThereAreDocumentsToCheck()
    {
        Assert.Equal("Documenti non convertiti", BatchOutcome.For(Result(items: [Ok(), Failed()])).ProblemListTitle);
        Assert.Equal("Documenti da controllare", BatchOutcome.For(Result(items: [Ok(), Broken()])).ProblemListTitle);
    }

    // ---- Consiglio ----------------------------------------------------------------

    [Fact]
    public void Advice_WhenAlreadyDoneAreSkipped_SaysTheyAreNotRedone()
        => Assert.Equal(AdviceWithAlreadyDone,
            BatchOutcome.For(Result(skipsAlreadyConverted: true, items: [Ok(), Failed()])).ProblemAdvice);

    [Fact]
    public void Advice_WhenEverythingIsRedone_IsOnlyTheFirstSentence()
        => Assert.Equal(Advice, BatchOutcome.For(Result(skipsAlreadyConverted: false, items: [Ok(), Failed()])).ProblemAdvice);

    [Fact]
    public void Advice_AlsoWhenNothingIsReady()
        => Assert.Equal(AdviceWithAlreadyDone,
            BatchOutcome.For(Result(skipsAlreadyConverted: true, items: [Failed()])).ProblemAdvice);

    [Fact]
    public void Advice_OnlyForFilesThatDidNotConvert()
    {
        // Scaricare di nuovo non serve a un file saltato (tipo non ammesso, nome
        // già presente) né a una firma che non corrisponde: lì niente consiglio.
        Assert.Null(BatchOutcome.For(Result(skipsAlreadyConverted: true, items: [Ok(), Skipped()])).ProblemAdvice);
        Assert.Null(BatchOutcome.For(Result(skipsAlreadyConverted: true, items: [Ok(), Broken()])).ProblemAdvice);
    }

    [Fact]
    public void Advice_NotForFailuresThatDownloadingAgainDoesNotFix()
    {
        // Fattura semplificata, PDF non disegnabile, versione non gestita: il
        // file non è rovinato, riscaricarlo non cambia nulla.
        Assert.Null(BatchOutcome.For(Result(skipsAlreadyConverted: true, items: [Ok(), FailedOther()])).ProblemAdvice);
        Assert.Equal(1, BatchOutcome.For(Result(items: [Ok(), FailedOther()])).CountParts.Count(p => p == "1 non convertito"));
    }

    [Fact]
    public void Advice_ForTheDestination_SaysToCheckTheFolder()
        => Assert.Equal(DestinationAdvice,
            BatchOutcome.For(Result(skipsAlreadyConverted: true, items: [Ok(), FailedWriting()])).ProblemAdvice);

    [Fact]
    public void Advice_BothKinds_BothSentences()
        => Assert.Equal(AdviceWithAlreadyDone + " " + DestinationAdvice,
            BatchOutcome.For(Result(skipsAlreadyConverted: true, items: [Failed(), FailedWriting(), FailedOther()])).ProblemAdvice);

    // ---- Il convertitore dice se i già fatti si saltano ------------------------------

    [Fact]
    public async Task Converter_SaysWhetherAlreadyConvertedAreSkipped()
    {
        var root = Path.Combine(Path.GetTempPath(), "aprip7m-outcome-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var file = Path.Combine(root, "rotto.p7m");
            File.WriteAllBytes(file, Encoding.ASCII.GetBytes("non valido"));
            var destination = Path.Combine(root, "out");

            var withHistory = await new BatchConverter().ConvertAsync([file], new BatchConversionOptions
            {
                DestinationFolder = destination,
                IsAlreadyConverted = (_, _) => false
            });
            var withoutHistory = await new BatchConverter().ConvertAsync([file], new BatchConversionOptions
            {
                DestinationFolder = destination
            });

            Assert.True(withHistory.SkipsAlreadyConverted);
            Assert.False(withoutHistory.SkipsAlreadyConverted);
            Assert.Equal(AdviceWithAlreadyDone, BatchOutcome.For(withHistory).ProblemAdvice);
            Assert.Equal(Advice, BatchOutcome.For(withoutHistory).ProblemAdvice);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
