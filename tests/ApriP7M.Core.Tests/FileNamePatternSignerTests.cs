using ApriP7M.Core.Batch;
using ApriP7M.Core.Signatures;
using Xunit;

namespace ApriP7M.Core.Tests;

public class FileNamePatternSignerTests
{
    private static readonly DateTime Today = new(2026, 9, 23);

    private static SignatureInfo Sig(string name, DateTime? time = null, string? given = null, string? surname = null, int level = 1) =>
        new(level, name, null, null, null, null, time, SignatureIntegrity.Intact, true, null, given, surname);

    [Fact] public void SignerAndDate() => Assert.Equal("contratto - Rossi Mario - 2026-06-24.pdf",
        FileNamePattern.Build("{nome} - {firmatario} - {data-firma}", null, "contratto.pdf.p7m", 1, Today, null,
            [Sig("MARIO ROSSI", new DateTime(2026, 6, 23, 22, 30, 0, DateTimeKind.Utc), "MARIO", "ROSSI")]));   // 22:30 UTC = 00:30 del 24/06 in Italia

    [Fact] public void MissingSigner_DropsThePiece() => Assert.Equal("contratto.pdf",
        FileNamePattern.Build("{nome} - {firmatario} - {data-firma}", null, "contratto.pdf.p7m", 1, Today, null, []));

    [Fact] public void KeepsOriginalExtension() => Assert.Equal("lettera - Bianchi Laura.docx",
        FileNamePattern.Build("{nome} - {firmatario}", null, "lettera.docx.p7m", 1, Today, null,
            [Sig("LAURA BIANCHI", null, "LAURA", "BIANCHI")], ".docx"));

    [Fact] public void AccentsAndApostrophes_AreSafe() => Assert.Equal("atto - D'Angelo Maria.pdf",
        FileNamePattern.Build("{nome} - {firmatario}", null, "atto.pdf.p7m", 1, Today, null,
            [Sig("MARIA D'ANGELO", null, "MARIA", "D'ANGELO")]));

    [Fact] public void CommonNameOnly_KeepsItsOrderWithCapitals() => Assert.Equal("atto - D'Angelo Maria.pdf",
        FileNamePattern.Build("{nome} - {firmatario}", null, "atto.pdf.p7m", 1, Today, null, [Sig("D'ANGELO MARIA")]));

    [Fact] public void UsesTheOutermostSignature_AndNoDateWhenAbsent()
    {
        var inner = Sig("LUCA VERDI", new DateTime(2026, 1, 2, 10, 0, 0, DateTimeKind.Utc), "LUCA", "VERDI", level: 2);
        var outer = Sig("MARIO ROSSI", new DateTime(2026, 3, 4, 10, 0, 0, DateTimeKind.Utc), "MARIO", "ROSSI");
        Assert.Equal("a - Rossi Mario - 2026-03-04.pdf",
            FileNamePattern.Build("{nome} - {firmatario} - {data-firma}", null, "a.pdf.p7m", 1, Today, null, [inner, outer]));
        Assert.Equal("a - Rossi Mario.pdf",
            FileNamePattern.Build("{nome} - {firmatario} - {data-firma}", null, "a.pdf.p7m", 1, Today, null, [Sig("MARIO ROSSI", null, "MARIO", "ROSSI")]));
    }

    [Fact] public void Placeholders_AndPreset_AreOffered()
    {
        Assert.Contains(FileNamePattern.Placeholders, p => p.Token == "{firmatario}" && p.Label == "Chi ha firmato");
        Assert.Contains(FileNamePattern.Placeholders, p => p.Token == "{data-firma}" && p.Label == "Data della firma");
        Assert.Contains(FileNamePattern.Presets, p => p.Name == "Firmatario e data della firma" && p.Pattern == "{nome} - {firmatario} - {data-firma}");
        Assert.Empty(FileNamePattern.UnknownPlaceholders("{firmatario}{data-firma}"));
    }

    [Theory]
    [InlineData("{nome} - {firmatario} - {data-firma}", "a - 2026-03-04.pdf")]
    [InlineData("{firmatario} - {data-firma} - {nome}", "2026-03-04 - a.pdf")]
    [InlineData("{nome}_{firmatario}_{data-firma}", "a_2026-03-04.pdf")]
    [InlineData("{firmatario} - {nome} - {data-firma}", "a - 2026-03-04.pdf")]
    [InlineData("{data-firma} - {nome} - {firmatario}", "2026-03-04 - a.pdf")]
    [InlineData("{nome} {firmatario} {data-firma}", "a 2026-03-04.pdf")]
    public void EmptySigner_LeavesNoDoubleOrEdgeSeparators(string pattern, string expected)
    {
        var sig = new SignatureInfo(1, null, null, null, null, null, new DateTime(2026, 3, 4, 10, 0, 0, DateTimeKind.Utc),
            SignatureIntegrity.Intact, true, null);
        Assert.Equal(expected, FileNamePattern.Build(pattern, null, "a.pdf.p7m", 1, Today, null, [sig]));
    }

    [Fact] public void EmptyDate_InTheMiddle_LeavesNoDoubleSeparators() => Assert.Equal("a - Rossi Mario.pdf",
        FileNamePattern.Build("{nome} - {data-firma} - {firmatario}", null, "a.pdf.p7m", 1, Today, null, [Sig("MARIO ROSSI", null, "MARIO", "ROSSI")]));

    [Fact] public void Fallback_DoesNotDuplicateTheExtension() => Assert.Equal("lettera.docx",
        FileNamePattern.Build("{firmatario}", null, "lettera.docx.p7m", 1, Today, null, [], ".docx"));
}
