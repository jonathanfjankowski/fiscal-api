using SkiaSharp;

namespace Fiscal.Pdf;

/// <summary>Geração de código de barras CODE-128 (DANFE) e QR Code (DANFCe).</summary>
public static class PdfBarcodes
{
    /// <summary>Código de barras CODE-128 da chave de acesso (44 dígitos) em PNG.</summary>
    public static byte[]? GerarCodigoBarrasChave(string? chave)
    {
        if (string.IsNullOrWhiteSpace(chave) || chave.Length != 44 || chave.Any(c => !char.IsDigit(c)))
            return null;

        var writer = new ZXing.SkiaSharp.BarcodeWriter
        {
            Format = ZXing.BarcodeFormat.CODE_128,
            Options = new ZXing.Common.EncodingOptions
            {
                Width = 420,
                Height = 90,
                Margin = 0,
                PureBarcode = true,
            },
        };
        using var bitmap = writer.Write(chave);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>Extrai a URL do QR Code do DANFCe do XML autorizado (infNFeSupl/qrCode).</summary>
    public static string? ExtrairQrCode(string? xmlAssinado) => ExtrairTagXml(xmlAssinado, "qrCode");

    /// <summary>Extrai a URL de consulta por chave do DANFCe do XML autorizado (infNFeSupl/urlChave).</summary>
    public static string? ExtrairUrlChave(string? xmlAssinado) => ExtrairTagXml(xmlAssinado, "urlChave");

    /// <summary>Extrai a data/hora de recebimento do protocolo no XML de retorno (protNFe/infProt/dhRecbto).</summary>
    public static string? ExtrairDataAutorizacao(string? xmlRetorno) => ExtrairTagXml(xmlRetorno, "dhRecbto");

    private static string? ExtrairTagXml(string? xml, string localName)
    {
        if (string.IsNullOrWhiteSpace(xml))
            return null;

        try
        {
            var doc = new System.Xml.XmlDocument();
            doc.LoadXml(xml);
            var valor = doc.SelectSingleNode($"//*[local-name()='{localName}']")?.InnerText?.Trim();
            if (string.IsNullOrWhiteSpace(valor))
                return null;
            return valor.Replace("<![CDATA[", "").Replace("]]>", "").Trim();
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    /// <summary>QR Code em PNG a partir da URL de consulta do DANFCe.</summary>
    public static byte[] GerarQrCode(string conteudo)
    {
        using var generator = new QRCoder.QRCodeGenerator();
        using var data = generator.CreateQrCode(conteudo, QRCoder.QRCodeGenerator.ECCLevel.M);
        return new QRCoder.PngByteQRCode(data).GetGraphic(pixelsPerModule: 4);
    }
}
