using ApriP7M.Core.Signatures;
using Xunit;

namespace ApriP7M.Core.Tests;

public class SignatureSummaryTests
{
    private const string BrokenText =
        "Attenzione: questo documento potrebbe essere stato cambiato dopo la firma. " +
        "Non dipende da te né dal tuo PC: se è importante, chiedi a chi te l'ha mandato di inviartelo di nuovo.";

    private static SignatureInfo Sig(
        string? name, DateTime? time = null, SignatureIntegrity integrity = SignatureIntegrity.Intact,
        bool? validAtSigning = null, string? taxCode = null, bool? qualified = true) =>
        new(1, name, taxCode, "Firma Sicura Esempio S.p.A.",
            new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            time, integrity, qualified, validAtSigning);

    [Fact] public void OneIntactSigner_WithDate() =>
        Assert.Equal("Firmato da Mario Rossi il 23/06/2026. La firma corrisponde al documento.",
            SignatureSummary.Describe([Sig("MARIO ROSSI", new DateTime(2026,6,23,8,36,0,DateTimeKind.Utc))], [])!.Text);
    [Fact] public void TwoSigners() =>
        Assert.Equal("Firmato da Mario Rossi e Laura Bianchi. Le firme corrispondono al documento.", SignatureSummary.Describe([Sig("MARIO ROSSI"), Sig("LAURA BIANCHI")], [])!.Text);

    // Fino a tre firmatari si dicono tutti per nome; oltre, il primo e quanti altri.
    [Fact] public void ThreeSigners_AllNamed() =>
        Assert.Equal("Firmato da Mario Rossi, A B e C D. Le firme corrispondono al documento.", SignatureSummary.Describe([Sig("MARIO ROSSI"), Sig("A B"), Sig("C D")], [])!.Text);
    [Fact] public void FourSigners_FirstAndCount() =>
        Assert.Equal("Firmato da Mario Rossi e da altre 3 persone. Le firme corrispondono al documento.",
            SignatureSummary.Describe([Sig("MARIO ROSSI"), Sig("A B"), Sig("C D"), Sig("E F")], [])!.Text);
    [Fact] public void ThreePeople_OneUnnamed() =>
        Assert.Equal("Firmato da Mario Rossi, A B e da un'altra persona. Le firme corrispondono al documento.",
            SignatureSummary.Describe([Sig("MARIO ROSSI"), Sig("A B"), Sig(null)], [])!.Text);
    [Fact] public void ThreePeople_TwoUnnamed() =>
        Assert.Equal("Firmato da Mario Rossi e da altre 2 persone. Le firme corrispondono al documento.",
            SignatureSummary.Describe([Sig("MARIO ROSSI"), Sig(null), Sig(null)], [])!.Text);
    [Fact] public void SamePersonTwice_IsNamedOnce() =>
        Assert.Equal("Firmato da Mario Rossi. Le firme corrispondono al documento.",
            SignatureSummary.Describe([Sig("MARIO ROSSI"), Sig("Mario Rossi")], [])!.Text);

    // La firma che non corrisponde è l'unico caso grave: tono Errore, cosa fare, nessuna colpa.
    [Fact] public void Broken_IsError() {
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI", integrity: SignatureIntegrity.Broken)], [])!;
        Assert.Equal(SignatureTone.Error, s.Tone);
        Assert.Equal(BrokenText, s.Text); }
    [Fact] public void Broken_SaysNothingElse_EvenIfNotQualifiedOrStamped() {
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI", integrity: SignatureIntegrity.Broken, qualified: false)],
            [new TimestampInfo(new DateTime(2026, 6, 23, 8, 36, 0, DateTimeKind.Utc), "TSA", true)])!;
        Assert.Equal(SignatureTone.Error, s.Tone);
        Assert.Equal(BrokenText, s.Text); }
    [Fact] public void OneBrokenAmongSeveral_KeepsNames() {
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI"), Sig("LAURA BIANCHI", integrity: SignatureIntegrity.Broken)], [])!;
        Assert.Equal(SignatureTone.Error, s.Tone);
        Assert.Equal("Firmato da Mario Rossi e Laura Bianchi. " + BrokenText, s.Text); }
    [Fact] public void Broken_TextConstantIsTheOneOfThePlan() =>
        Assert.Equal(BrokenText, SignatureSummary.BrokenSentence);

    // Nel riquadro rosso solo la frase "Attenzione: …" va in grassetto: la Core
    // dice qual è, e il testo nel suo insieme non cambia.
    [Fact] public void Broken_AlertIsTheFirstSentence() {
        Assert.Equal("Attenzione: questo documento potrebbe essere stato cambiato dopo la firma.", SignatureSummary.BrokenAlert);
        Assert.Equal(SignatureSummary.BrokenAlert + " " + SignatureSummary.ErrorAdvice, SignatureSummary.BrokenSentence); }
    [Fact] public void AlertIn_FindsTheAlertInEveryErrorSentence() {
        var alone = SignatureSummary.Describe([Sig("MARIO ROSSI", integrity: SignatureIntegrity.Broken)], [])!;
        var named = SignatureSummary.Describe([Sig("MARIO ROSSI"), Sig("LAURA BIANCHI", integrity: SignatureIntegrity.Broken)], [])!;
        var stamp = SignatureSummary.Describe([Sig("MARIO ROSSI")],
            [new TimestampInfo(new DateTime(2026, 6, 23, 8, 36, 0, DateTimeKind.Utc), "TSA", false)])!;
        Assert.Equal(SignatureSummary.BrokenAlert, SignatureSummary.AlertIn(alone.Text));
        Assert.Equal(SignatureSummary.BrokenAlert, SignatureSummary.AlertIn(named.Text));
        Assert.Equal(SignatureSummary.StampAlert, SignatureSummary.AlertIn(stamp.Text));
        Assert.Equal(SignatureTone.Error, stamp.Tone); }
    [Fact] public void AlertIn_NothingForCalmSentences() =>
        Assert.Null(SignatureSummary.AlertIn(SignatureSummary.Describe([Sig("MARIO ROSSI", qualified: false)], [])!.Text));

    [Fact] public void ExpiredAtSigning_IsInfo_AndSaysNothingChangesForReading() {
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI", new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc), validAtSigning: false)], [])!;
        Assert.Equal(SignatureTone.Info, s.Tone);
        Assert.EndsWith("Il certificato era scaduto quando è stato firmato: per leggere e stampare non cambia nulla.", s.Text); }
    [Fact] public void NoSignatures_IsNull() => Assert.Null(SignatureSummary.Describe([], []));
    [Fact] public void UnknownName_UsesNeutralWording() =>
        Assert.Equal("Il documento è firmato digitalmente.", SignatureSummary.Describe([Sig(null)], [])!.Text);
    [Fact] public void Apostrophe_KeepsCapital() =>
        Assert.Contains("D'Angelo", SignatureSummary.Describe([Sig("MARCO D'ANGELO")], [])!.Text);

    [Fact] public void AllGood_IsOk() =>
        Assert.Equal(SignatureTone.Ok, SignatureSummary.Describe([Sig("A B"), Sig("C D")], [])!.Tone);
    [Fact] public void NotCheckable_IsInfo_NotWordedAsBroken() {
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI", integrity: SignatureIntegrity.NotCheckable)], [])!;
        Assert.Equal(SignatureTone.Info, s.Tone);
        Assert.Equal("Firmato da Mario Rossi. Non è stato possibile controllare se la firma corrisponde al documento.", s.Text);
        Assert.DoesNotContain("non corrisponde al documento", s.Text); }
    [Fact] public void NotCheckableAmongSeveral() {
        var s = SignatureSummary.Describe([Sig("A B"), Sig("C D", integrity: SignatureIntegrity.NotCheckable)], [])!;
        Assert.Equal(SignatureTone.Info, s.Tone);
        Assert.Equal("Firmato da A B e C D. Non è stato possibile controllare tutte le firme.", s.Text); }

    // Certificato non qualificato: informazione, non allarme.
    [Theory] [InlineData(false)] [InlineData(null)]
    public void NotQualified_IsInfo(bool? qualified) {
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI", qualified: qualified)], [])!;
        Assert.Equal(SignatureTone.Info, s.Tone);
        Assert.Equal("Firmato da Mario Rossi. La firma corrisponde al documento. Il certificato non è di tipo qualificato: per leggere e stampare non cambia nulla.", s.Text); }
    [Fact] public void NotQualified_WithDate_IsThePlanSentence() {
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI", new DateTime(2026,6,23,8,36,0,DateTimeKind.Utc), qualified: false)], [])!;
        Assert.Equal("Firmato da Mario Rossi il 23/06/2026. La firma corrisponde al documento. Il certificato non è di tipo qualificato: per leggere e stampare non cambia nulla.", s.Text); }
    [Fact] public void NotQualified_WithoutName() {
        var s = SignatureSummary.Describe([Sig(null, qualified: false)], [])!;
        Assert.Equal(SignatureTone.Info, s.Tone);
        Assert.Equal("Il documento è firmato digitalmente. Il certificato non è di tipo qualificato: per leggere e stampare non cambia nulla.", s.Text); }
    [Fact] public void NotQualifiedAmongSeveral_SaysAtLeastOne() {
        var s = SignatureSummary.Describe([Sig("A B"), Sig("C D", qualified: null)], [])!;
        Assert.Equal(SignatureTone.Info, s.Tone);
        Assert.Equal("Firmato da A B e C D. Le firme corrispondono al documento. Almeno un certificato non è di tipo qualificato: per leggere e stampare non cambia nulla.", s.Text); }
    [Fact] public void NotQualifiedAndExpired_AreOneSentence() {
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI", qualified: false, validAtSigning: false)], [])!;
        Assert.Equal(SignatureTone.Info, s.Tone);
        Assert.Equal("Firmato da Mario Rossi. La firma corrisponde al documento. Il certificato non è di tipo qualificato ed era scaduto quando è stato firmato: per leggere e stampare non cambia nulla.", s.Text); }
    [Fact] public void NotQualifiedAndExpiredAmongSeveral_AreOneSentence() {
        var s = SignatureSummary.Describe([Sig("A B"), Sig("C D", qualified: false, validAtSigning: false)], [])!;
        Assert.Equal("Firmato da A B e C D. Le firme corrispondono al documento. Almeno un certificato non è di tipo qualificato o era scaduto quando è stato firmato: per leggere e stampare non cambia nulla.", s.Text); }
    [Fact] public void Info_NeverSaysAttenzione() {
        Assert.DoesNotContain("Attenzione", SignatureSummary.Describe([Sig("MARIO ROSSI", qualified: false, validAtSigning: false)], [])!.Text);
        Assert.DoesNotContain("Attenzione", SignatureSummary.Describe([Sig("MARIO ROSSI", integrity: SignatureIntegrity.NotCheckable)], [])!.Text);
        Assert.DoesNotContain("ente riconosciuto", SignatureSummary.Describe([Sig("MARIO ROSSI", qualified: false)], [])!.Text); }

    // Prima la buona notizia (firma e marca a posto), poi la nota.
    [Fact] public void GoodNewsFirst_ThenNote() {
        var when = new DateTime(2026, 6, 23, 8, 36, 0, DateTimeKind.Utc);
        var s = SignatureSummary.Describe([Sig("MARIO ROSSI", when, qualified: null)], [new TimestampInfo(when, "TSA di Prova", true)])!;
        Assert.Equal(SignatureTone.Info, s.Tone);
        Assert.Equal("Firmato da Mario Rossi il 23/06/2026. La firma corrisponde al documento. Con data certa (marca temporale) del 23/06/2026. " +
            "Il certificato non è di tipo qualificato: per leggere e stampare non cambia nulla.", s.Text); }
    [Fact] public void Expired_IsInfo() =>
        Assert.Equal(SignatureTone.Info, SignatureSummary.Describe([Sig("A B", validAtSigning: false)], [])!.Tone);
    [Fact] public void UnnamedSignersAreCounted() =>
        Assert.Equal("Firmato da Mario Rossi e da un'altra persona. Le firme corrispondono al documento.",
            SignatureSummary.Describe([Sig("MARIO ROSSI"), Sig(null)], [])!.Text);
    [Fact] public void TwoWordSurname_TitleCased() =>
        Assert.Contains("De Luca", SignatureSummary.Describe([Sig("DE LUCA")], [])!.Text);
    [Fact] public void LateEvening_UsesItalianDate() =>
        Assert.StartsWith("Firmato da A B il 24/06/2026.",
            SignatureSummary.Describe([Sig("A B", new DateTime(2026,6,23,23,30,0,DateTimeKind.Utc))], [])!.Text);

    // Avvertenza: breve nel riquadro e nel rapporto, lunga nel dialogo.
    [Fact] public void Disclaimer_ShortAndLong() {
        Assert.Equal("Serve per leggere il documento: non è una verifica con valore legale.", SignatureSummary.Disclaimer);
        Assert.Equal("Questi dati sono letti dal file: non sostituiscono una verifica con valore legale.", SignatureSummary.DisclaimerLong); }

    // ---- Dettagli della firma --------------------------------------------------

    [Fact] public void Details_HasPlainLabels() {
        var block = Assert.Single(SignatureSummary.Details([Sig("MARIO ROSSI", taxCode: "RSSMRA80A01H501U")], []));
        Assert.Contains(block.Lines, l => l.Label == "Firmato da" && l.Value == "Mario Rossi");
        Assert.Contains(block.Lines, l => l.Label == "Codice fiscale" && l.Value == "RSSMRA80A01H501U");
        Assert.Contains(block.Lines, l => l.Label == "La firma corrisponde al documento" && l.Value == "Sì"); }
    [Fact] public void NestedEnvelope_TitleSaysInner() {
        var inner = Sig("A B") with { EnvelopeLevel = 2 };
        var blocks = SignatureSummary.Details([Sig("C D"), inner], []);
        Assert.Equal(["Firma 1", "Firma 2 (busta interna)"], blocks.Select(b => b.Title)); }
    [Fact] public void Details_ValidityRangeInItalianDates() {
        var block = Assert.Single(SignatureSummary.Details([Sig("A B")], []));
        Assert.Contains(block.Lines, l => l.Label == "Certificato valido" && l.Value == "dal 01/01/2024 al 01/01/2027"); }
    [Fact] public void Details_SigningDate_SaysWhoDeclaredIt() {
        var block = Assert.Single(SignatureSummary.Details([Sig("A B", new DateTime(2026,6,23,8,36,0,DateTimeKind.Utc))], []));
        Assert.Contains(block.Lines, l => l.Label == "Data della firma (indicata da chi ha firmato)" && l.Value == "23/06/2026");
        Assert.DoesNotContain(block.Lines, l => l.Label == "Data della firma"); }

    // "Qualificata" viene solo dal certificato (QcCompliance): niente segno di
    // controllo per il "Sì", una "i" per il "No".
    [Theory] [InlineData(true, "Sì", DetailMark.None)] [InlineData(false, "No", DetailMark.Info)] [InlineData(null, "No", DetailMark.Info)]
    public void Details_QualifiedLine_YesOrNo(bool? qualified, string expected, DetailMark mark) {
        var block = Assert.Single(SignatureSummary.Details([Sig("A B", qualified: qualified)], []));
        var line = Assert.Single(block.Lines, l => l.Label == "Firma qualificata (secondo il certificato)");
        Assert.Equal(expected, line.Value);
        Assert.Equal(mark, line.Mark);
        Assert.Null(line.Note);
        Assert.DoesNotContain(block.Lines, l => l.Label.Contains("ente riconosciuto"));
        Assert.DoesNotContain(block.Lines, l => l.Value == "Non risulta"); }

    [Theory]
    [InlineData(SignatureIntegrity.Intact, "Sì", DetailMark.Ok, "Vuol dire che il file non è stato cambiato dopo la firma.")]
    [InlineData(SignatureIntegrity.Broken, "No", DetailMark.Error, null)]
    [InlineData(SignatureIntegrity.NotCheckable, "Non verificabile", DetailMark.Info, null)]
    public void Details_MatchesLine_HasMarkAndNote(SignatureIntegrity integrity, string value, DetailMark mark, string? note) {
        var block = Assert.Single(SignatureSummary.Details([Sig("A B", integrity: integrity)], []));
        var line = Assert.Single(block.Lines, l => l.Label == "La firma corrisponde al documento");
        Assert.Equal(value, line.Value);
        Assert.Equal(mark, line.Mark);
        Assert.Equal(note, line.Note); }

    [Fact] public void Details_OtherLines_HaveNoMarkNorNote() {
        var block = Assert.Single(SignatureSummary.Details([Sig("A B", new DateTime(2026,6,23,8,36,0,DateTimeKind.Utc), taxCode: "X")], []));
        Assert.All(block.Lines.Where(l => l.Label is not "La firma corrisponde al documento"),
            l => { Assert.Equal(DetailMark.None, l.Mark); Assert.Null(l.Note); }); }
}
