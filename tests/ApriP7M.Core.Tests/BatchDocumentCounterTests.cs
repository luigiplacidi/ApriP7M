using System.IO.Compression;
using ApriP7M.Core.Batch;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Conteggio dei documenti prima di convertire: è ciò che dice quanti
/// documenti ci sono nella selezione. Uno ZIP vale i documenti che contiene.
/// </summary>
public class BatchDocumentCounterTests : IDisposable
{
    private readonly string _root;

    public BatchDocumentCounterTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "aprip7m-counter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Pulizia best effort.
        }
    }

    [Fact]
    public void Count_PlainFiles_CountOneEach()
    {
        var files = new[] { Touch("a.xml.p7m"), Touch("b.xml"), Touch("c.pdf") };

        Assert.Equal(3, BatchDocumentCounter.Count(files));
    }

    [Fact]
    public void Count_Zip_CountsTheDocumentsInside()
    {
        var zip = Zip("fatture.zip", ("1.xml", Array.Empty<byte>()), ("2.xml.p7m", []), ("3.pdf", []), ("leggimi.txt", []));

        Assert.Equal(3, BatchDocumentCounter.Count([zip]));
    }

    [Fact]
    public void Count_NestedZip_CountsItsDocumentsToo()
    {
        var inner = ZipBytes(("1.xml", []), ("2.xml", []));
        var outer = Zip("esterno.zip", ("interno.zip", inner), ("3.pdf", []));

        // 2 nello ZIP interno + 1 nell'esterno + 1 file sciolto.
        Assert.Equal(4, BatchDocumentCounter.Count([outer, Touch("4.xml")]));
    }

    [Fact]
    public void Count_UnreadableZip_CountsAsOne()
    {
        var broken = Path.Combine(_root, "rotto.zip");
        File.WriteAllText(broken, "non sono uno zip");

        Assert.Equal(1, BatchDocumentCounter.Count([broken]));
    }

    [Fact]
    public void Count_SevenInvoices()
    {
        // Il caso concreto: 7 fatture in una cartella valgono 7 documenti,
        // che siano sciolte o dentro uno ZIP.
        var loose = Enumerable.Range(1, 7).Select(i => Touch($"f{i}.xml.p7m")).ToList();
        var zipped = Zip("sette.zip", Enumerable.Range(1, 7).Select(i => ($"f{i}.xml", Array.Empty<byte>())).ToArray());

        Assert.Equal(7, BatchDocumentCounter.Count(loose));
        Assert.Equal(7, BatchDocumentCounter.Count([zipped]));
    }

    [Fact]
    public void Count_IgnoresSdiMetadataAndNonInvoiceXml()
    {
        // Il caso tipico del portale: 3 fatture firmate con i loro 3 metadati.
        // Prima risultavano 6 documenti e il totale era sbagliato.
        var invoice = "<?xml version=\"1.0\"?><p:FatturaElettronica xmlns:p=\"x\"/>"u8.ToArray();
        var metadata = "<?xml version=\"1.0\"?><FileMetadati/>"u8.ToArray();

        var files = new List<string>();
        for (var i = 1; i <= 3; i++)
        {
            files.Add(Write($"IT01234567890_0000{i}.xml", invoice));
            files.Add(Write($"IT01234567890_0000{i}_MT_001.xml", metadata));
        }
        files.Add(Write("nota.xml", "<nota>non sono una fattura</nota>"u8.ToArray()));

        Assert.Equal(3, BatchDocumentCounter.Count(files));

        var zip = Zip("portale.zip",
            ("IT01234567890_00001.xml", invoice),
            ("IT01234567890_00001_MT_001.xml", metadata),
            ("altro.xml", metadata));
        Assert.Equal(1, BatchDocumentCounter.Count([zip]));
    }

    [Theory]
    [InlineData("IT01234567890_abcde_MT_001.xml", true)]
    [InlineData("it01234567890_abcde_mt_001.xml.p7m", true)]
    [InlineData("IT01234567890_abcde.xml", false)]
    public void SdiFiles_RecognizesMetadataNames(string name, bool expected)
        => Assert.Equal(expected, SdiFiles.IsMetadataName(name));

    private string Write(string name, byte[] content)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    private string Touch(string name)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, []);
        return path;
    }

    private string Zip(string name, params (string Name, byte[] Content)[] entries)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, ZipBytes(entries));
        return path;
    }

    private static byte[] ZipBytes(params (string Name, byte[] Content)[] entries)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (entryName, content) in entries)
            {
                using var s = archive.CreateEntry(entryName).Open();
                s.Write(content);
            }
        }

        return ms.ToArray();
    }
}
