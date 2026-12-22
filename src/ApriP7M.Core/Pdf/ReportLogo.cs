namespace ApriP7M.Core.Pdf;

/// <summary>
/// Controllo del logo scelto per il rapporto: un PNG o un JPEG veri (si guardano
/// i primi byte, non l'estensione), non oltre 2 MB e non oltre 4000 punti per
/// lato. Funzione pura: legge solo i byte che riceve.
/// </summary>
public static class ReportLogo
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxPixelsPerSide = 4000;

    public const string NotUsableMessage = "Questa immagine non si può usare: scegli un file PNG o JPG.";
    public const string TooBigMessage = "L'immagine è troppo grande: scegline una sotto i 2 MB.";
    public const string TooManyPixelsMessage = "L'immagine è troppo grande: scegline una più piccola (al massimo 4000 punti per lato).";

    public static bool IsAcceptable(byte[] bytes, out string? problem)
    {
        problem = null;
        if (bytes is null || !TryReadSize(bytes, out var width, out var height))
        {
            problem = NotUsableMessage;
            return false;
        }

        if (bytes.Length > MaxBytes)
        {
            problem = TooBigMessage;
            return false;
        }

        if (width <= 0 || height <= 0)
        {
            problem = NotUsableMessage;
            return false;
        }

        if (width > MaxPixelsPerSide || height > MaxPixelsPerSide)
        {
            problem = TooManyPixelsMessage;
            return false;
        }

        return true;
    }

    /// <summary>Estensione giusta per il file copiato: ".png" o ".jpg" in base ai byte, null se non è né l'uno né l'altro.</summary>
    public static string? ExtensionFor(byte[] bytes)
        => bytes is null ? null : IsPng(bytes) ? ".png" : IsJpeg(bytes) ? ".jpg" : null;

    private static bool IsPng(byte[] b)
        => b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47;

    private static bool IsJpeg(byte[] b)
        => b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF;

    private static bool TryReadSize(byte[] b, out int width, out int height)
    {
        width = height = 0;
        if (IsPng(b))
        {
            // Dopo la firma (8 byte) c'è il blocco IHDR: lunghezza, "IHDR", larghezza, altezza.
            if (b.Length < 24 || b[12] != 'I' || b[13] != 'H' || b[14] != 'D' || b[15] != 'R')
            {
                return false;
            }

            width = ReadInt(b, 16);
            height = ReadInt(b, 20);
            return true;
        }

        if (IsJpeg(b))
        {
            var i = 2;
            while (i + 3 < b.Length)
            {
                if (b[i] != 0xFF)
                {
                    i++;
                    continue;
                }

                var marker = b[i + 1];
                if (marker == 0xFF)
                {
                    i++;
                    continue;
                }

                if (marker is 0x01 or (>= 0xD0 and <= 0xD8))
                {
                    i += 2;
                    continue;
                }

                var length = (b[i + 2] << 8) | b[i + 3];
                var isFrame = marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC);
                if (isFrame)
                {
                    if (i + 8 >= b.Length)
                    {
                        return false;
                    }

                    height = (b[i + 5] << 8) | b[i + 6];
                    width = (b[i + 7] << 8) | b[i + 8];
                    return true;
                }

                if (length < 2)
                {
                    return false;
                }

                i += 2 + length;
            }
        }

        return false;
    }

    private static int ReadInt(byte[] b, int offset)
    {
        var v = ((uint)b[offset] << 24) | ((uint)b[offset + 1] << 16) | ((uint)b[offset + 2] << 8) | b[offset + 3];
        return v > int.MaxValue ? int.MaxValue : (int)v;
    }
}
