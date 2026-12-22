using ApriP7M.Core.Ui;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Errore di apertura nella Home: titolo fisso e senza colpe, consiglio di
/// riscaricare solo per i file probabilmente rovinati, e la spiegazione
/// precisa dell'errore che non si perde mai.
/// </summary>
public class OpenErrorTextTests
{
    private const string Advice =
        "Probabilmente è arrivato incompleto o rovinato: scaricalo di nuovo dalla PEC, " +
        "oppure chiedi a chi te l'ha mandato di inviarlo ancora.";

    [Fact]
    public void Title_IsTheAgreedSentence()
        => Assert.Equal("Questo file non si riesce ad aprire", OpenErrorText.Title);

    [Fact]
    public void TitleAndAdvice_ReadAsTheAgreedText()
        => Assert.Equal(
            "Questo file non si riesce ad aprire. Probabilmente è arrivato incompleto o rovinato: scaricalo di nuovo dalla PEC, oppure chiedi a chi te l'ha mandato di inviarlo ancora.",
            OpenErrorText.Title + ". " + OpenErrorText.DamagedAdvice);

    // La spiegazione che aggiunge qualcosa al consiglio resta, sotto di lui.
    [Theory]
    [InlineData(ErrorCode.EmptyFile, "Il file è vuoto: non c'è nulla da aprire.")]
    [InlineData(ErrorCode.EmptyFile, "Il file XML è vuoto.")]
    [InlineData(ErrorCode.NotValidCms, "Il file è firmato o annidato troppe volte: non è stato possibile arrivare al documento.")]
    [InlineData(ErrorCode.InvoiceParseFailed, "Questo XML non sembra una fattura elettronica.")]
    [InlineData(ErrorCode.InvoiceParseFailed, "La fattura non contiene alcun corpo documento.")]
    [InlineData(ErrorCode.InvoiceParseFailed, "Non è stato possibile generare l'anteprima HTML della fattura.")]
    [InlineData(ErrorCode.ZipCorrupted, "L'archivio contiene troppi file: per sicurezza non viene aperto.")]
    [InlineData(ErrorCode.ZipCorrupted, "L'archivio è troppo grande una volta decompresso: per sicurezza non viene aperto.")]
    public void DamagedFile_AdviceFirst_ThenTheDetail(ErrorCode code, string detail)
        => Assert.Equal(Advice + "\n" + detail, OpenErrorText.Message(code, detail));

    // "Danneggiato" o "non leggibile" lo dice già il consiglio ("incompleto o
    // rovinato"): una volta sola. I testi sono quelli che la Core usa davvero.
    [Theory]
    [InlineData(ErrorCode.NotValidCms, "Questo file non sembra un .p7m valido. Potrebbe essere danneggiato o non firmato.")]
    [InlineData(ErrorCode.CmsContentUnreadable, "Il documento dentro il .p7m non è leggibile.")]
    [InlineData(ErrorCode.InvoiceParseFailed, "Il file XML della fattura non è leggibile o è danneggiato.")]
    [InlineData(ErrorCode.ZipCorrupted, "L'archivio ZIP è danneggiato o non valido.")]
    [InlineData(ErrorCode.TimestampedFileUnreadable, "Questo file con marca temporale non si legge: potrebbe essere danneggiato.")]
    public void DamagedFile_DetailThatOnlyRepeatsTheAdvice_IsSaidOnce(ErrorCode code, string detail)
    {
        Assert.True(OpenErrorText.RepeatsAdvice(detail));
        Assert.Equal(Advice, OpenErrorText.Message(code, detail));
    }

    [Fact]
    public void RealCoreMessages_ForAP7mThatIsNotValid_ShowTheAdviceOnly()
    {
        // Il caso delle foto: un .p7m rovinato aperto dalla Home.
        var ex = Assert.Throws<ApriP7MException>(() => ApriP7M.Core.P7m.CmsExtractor.Extract([1, 2, 3, 4], "rotto.p7m"));
        Assert.Equal(ErrorCode.NotValidCms, ex.Code);
        Assert.Equal(Advice, OpenErrorText.Message(ex.Code, ex.Message));
    }

    [Theory]
    [InlineData(ErrorCode.FileNotFound, "Il file non esiste o non è più disponibile.")]
    [InlineData(ErrorCode.FileTooLarge, "Il file è troppo grande da aprire (oltre 250 MB).")]
    [InlineData(ErrorCode.UnsupportedFormat, "Questo tipo di file non è supportato da Apri P7M.")]
    [InlineData(ErrorCode.CmsHasNoContent, "Questo .p7m non contiene il documento al suo interno (firma separata).")]
    [InlineData(ErrorCode.InvoiceSimplifiedUnsupported, "È una fattura elettronica semplificata.")]
    [InlineData(ErrorCode.ZipPathTraversal, "L'archivio contiene un percorso non sicuro ed è stato bloccato.")]
    [InlineData(ErrorCode.ZipEmpty, "L'archivio non contiene file P7M, XML o PDF da aprire.")]
    public void OtherReasons_KeepOnlyTheirOwnExplanation(ErrorCode code, string detail)
    {
        // Riscaricare non servirebbe: il motivo preciso dice già cosa succede.
        var message = OpenErrorText.Message(code, detail);

        Assert.Equal(detail, message);
        Assert.DoesNotContain("rovinato", message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void NoDetail_StillSaysWhatToDo(string? detail)
    {
        Assert.Equal(Advice, OpenErrorText.Message(ErrorCode.NotValidCms, detail));
        Assert.Equal(Advice, OpenErrorText.Message(ErrorCode.FileTooLarge, detail));
    }

    [Fact]
    public void Unexpected_SaysWhatToDo_AndWhereToWrite()
    {
        Assert.StartsWith(Advice, OpenErrorText.UnexpectedMessage);
        Assert.Contains("info@aprip7m.it", OpenErrorText.UnexpectedMessage);
    }

    [Fact]
    public void NoBlame_InAnyText()
    {
        foreach (var text in new[] { OpenErrorText.Title, OpenErrorText.DamagedAdvice, OpenErrorText.UnexpectedMessage })
        {
            Assert.DoesNotContain("hai sbagliato", text);
            Assert.DoesNotContain("errore tuo", text);
        }
    }
}
