using System.Text;
using ApriP7M.Core.Invoice;
using ApriP7M.Core.Pdf;
using Xunit;

namespace ApriP7M.Core.Tests;

/// <summary>
/// Dati per chi paga o registra la fattura (ritenuta, cassa, bollo, split
/// payment, pagamento con scadenza e IBAN, tipo di documento): letti dall'XML
/// e aggiunti al PDF solo quando ci sono.
/// </summary>
[Collection(nameof(PdfSerialCollection))]
public class InvoicePaymentDataTests
{
    private const string ProfessionalInvoice = """
        <?xml version="1.0" encoding="UTF-8"?>
        <p:FatturaElettronica versione="FPR12" xmlns:p="http://ivaservizi.agenziaentrate.gov.it/docs/xsd/fatture/v1.2">
          <FatturaElettronicaHeader>
            <CedentePrestatore>
              <DatiAnagrafici>
                <IdFiscaleIVA><IdPaese>IT</IdPaese><IdCodice>01234567890</IdCodice></IdFiscaleIVA>
                <Anagrafica><Nome>Anna</Nome><Cognome>Bianchi</Cognome></Anagrafica>
              </DatiAnagrafici>
            </CedentePrestatore>
            <CessionarioCommittente>
              <DatiAnagrafici>
                <IdFiscaleIVA><IdPaese>IT</IdPaese><IdCodice>09876543210</IdCodice></IdFiscaleIVA>
                <Anagrafica><Denominazione>Comune di Esempio</Denominazione></Anagrafica>
              </DatiAnagrafici>
            </CessionarioCommittente>
          </FatturaElettronicaHeader>
          <FatturaElettronicaBody>
            <DatiGenerali>
              <DatiGeneraliDocumento>
                <TipoDocumento>TD06</TipoDocumento>
                <Divisa>EUR</Divisa>
                <Data>2026-02-10</Data>
                <Numero>12</Numero>
                <DatiRitenuta>
                  <TipoRitenuta>RT01</TipoRitenuta>
                  <ImportoRitenuta>200.00</ImportoRitenuta>
                  <AliquotaRitenuta>20.00</AliquotaRitenuta>
                  <CausalePagamento>A</CausalePagamento>
                </DatiRitenuta>
                <DatiBollo><BolloVirtuale>SI</BolloVirtuale><ImportoBollo>2.00</ImportoBollo></DatiBollo>
                <DatiCassaPrevidenziale>
                  <TipoCassa>TC04</TipoCassa>
                  <AlCassa>4.00</AlCassa>
                  <ImportoContributoCassa>40.00</ImportoContributoCassa>
                </DatiCassaPrevidenziale>
                <ImportoTotaleDocumento>1262.80</ImportoTotaleDocumento>
                <Causale>Progettazione impianto</Causale>
              </DatiGeneraliDocumento>
            </DatiGenerali>
            <DatiBeniServizi>
              <DettaglioLinee>
                <NumeroLinea>1</NumeroLinea>
                <Descrizione>Progettazione</Descrizione>
                <PrezzoUnitario>1000.00</PrezzoUnitario>
                <PrezzoTotale>1000.00</PrezzoTotale>
                <AliquotaIVA>22.00</AliquotaIVA>
              </DettaglioLinee>
              <DatiRiepilogo>
                <AliquotaIVA>22.00</AliquotaIVA>
                <ImponibileImporto>1040.00</ImponibileImporto>
                <Imposta>228.80</Imposta>
                <EsigibilitaIVA>S</EsigibilitaIVA>
              </DatiRiepilogo>
              <DatiRiepilogo>
                <AliquotaIVA>0.00</AliquotaIVA>
                <Natura>N1</Natura>
                <ImponibileImporto>2.00</ImponibileImporto>
                <Imposta>0.00</Imposta>
              </DatiRiepilogo>
            </DatiBeniServizi>
            <DatiPagamento>
              <CondizioniPagamento>TP02</CondizioniPagamento>
              <DettaglioPagamento>
                <Beneficiario>Anna Bianchi</Beneficiario>
                <ModalitaPagamento>MP05</ModalitaPagamento>
                <DataScadenzaPagamento>2026-03-10</DataScadenzaPagamento>
                <ImportoPagamento>834.00</ImportoPagamento>
                <IstitutoFinanziario>Banca Esempio</IstitutoFinanziario>
                <IBAN>IT60X0542811101000000123456</IBAN>
              </DettaglioPagamento>
            </DatiPagamento>
          </FatturaElettronicaBody>
        </p:FatturaElettronica>
        """;

    [Fact]
    public void Parse_ReadsWithholdingStampPensionFundAndPayment()
    {
        var doc = XmlInvoiceParser.Parse(Encoding.UTF8.GetBytes(ProfessionalInvoice)).Documents[0];

        var withholding = Assert.Single(doc.Withholdings);
        Assert.Equal("RT01", withholding.Type);
        Assert.Equal("200.00", withholding.Amount);
        Assert.Equal("20.00", withholding.Rate);

        var fund = Assert.Single(doc.PensionFunds);
        Assert.Equal("TC04", fund.Type);
        Assert.Equal("40.00", fund.Amount);

        Assert.Equal("2.00", doc.StampDutyAmount);
        Assert.Equal(["Progettazione impianto"], doc.Reasons);

        Assert.Equal("S", doc.VatSummaries[0].Chargeability);
        Assert.Equal("N1", doc.VatSummaries[1].Nature);

        var payment = Assert.Single(Assert.Single(doc.Payments).Details);
        Assert.Equal("MP05", payment.Method);
        Assert.Equal("2026-03-10", payment.DueDate);
        Assert.Equal("834.00", payment.Amount);
        Assert.Equal("IT60X0542811101000000123456", payment.Iban);
        Assert.Equal("Anna Bianchi", payment.Beneficiary);
    }

    [Fact]
    public void Codes_AreTranslatedIntoWords()
    {
        Assert.Equal("Nota di credito", FatturaPaCodes.DocumentType("TD04"));
        Assert.Equal("Fattura semplificata", FatturaPaCodes.DocumentType("TD07"));
        Assert.Equal("Nota di credito semplificata", FatturaPaCodes.DocumentType("TD08"));
        Assert.Equal("Nota di debito semplificata", FatturaPaCodes.DocumentType("TD09"));
        Assert.Equal("Bonifico", FatturaPaCodes.PaymentMethod("MP05"));
        Assert.Equal("in un'unica soluzione", FatturaPaCodes.PaymentConditionsLabel("TP02"));
        Assert.Equal("Ritenuta persone fisiche", FatturaPaCodes.WithholdingType("RT01"));
        Assert.Equal("N6.3 – inversione contabile (reverse charge)", FatturaPaCodes.Nature("N6.3"));

        // Un codice sconosciuto resta com'è: meglio il codice che niente.
        Assert.Equal("TD99", FatturaPaCodes.DocumentType("TD99"));
        Assert.True(FatturaPaCodes.IsOrdinaryInvoice("TD01"));
        Assert.True(FatturaPaCodes.IsOrdinaryInvoice(""));
        Assert.False(FatturaPaCodes.IsOrdinaryInvoice("TD04"));
    }

    [Fact]
    public void Render_WithAllAdditionalData_ProducesALongerPdf()
    {
        var full = XmlInvoiceParser.Parse(Encoding.UTF8.GetBytes(ProfessionalInvoice));

        // Stessa fattura senza i dati aggiuntivi: il PDF completo deve contenere di più.
        var bare = XmlInvoiceParser.Parse(Encoding.UTF8.GetBytes(ProfessionalInvoice));
        var doc = bare.Documents[0];
        doc.Withholdings.Clear();
        doc.PensionFunds.Clear();
        doc.StampDutyAmount = "";
        doc.Reasons.Clear();
        doc.Payments.Clear();
        foreach (var v in doc.VatSummaries)
        {
            v.Chargeability = "";
            v.Nature = "";
        }

        foreach (var theme in InvoiceTheme.All)
        {
            var withData = InvoicePdfRenderer.Render(full, theme);
            var without = InvoicePdfRenderer.Render(bare, theme);

            Assert.True(withData.Length > without.Length,
                $"Con il tema {theme.Name} i dati di pagamento non sembrano finire nel PDF.");
        }
    }
}
