using QuestPDF.Infrastructure;

namespace ApriP7M.Core.Pdf;

/// <summary>Impostazione comune di QuestPDF, chiamata da ogni renderer prima di generare.</summary>
public static class QuestPdfSetup
{
    public static void Ensure()
    {
        // QuestPDF Community License (gratuita). Vedi NOTICE / README per i termini.
        QuestPDF.Settings.License = LicenseType.Community;
    }
}
