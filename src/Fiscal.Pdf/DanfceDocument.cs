using Fiscal.Core.Entities;
using Fiscal.Core.Enums;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Fiscal.Pdf;

/// <summary>
/// DANFCe em bobina térmica de 80mm conforme Manual de Especificações
/// Técnicas do DANFCe, com logotipo do emitente e itens em duas linhas.
/// </summary>
internal static class DanfceDocument
{
    public static byte[] Gerar(DocumentoFiscal doc, Tenant tenant) =>
        CriarDocumento(doc, tenant).GeneratePdf();

    internal static IDocument CriarDocumento(DocumentoFiscal doc, Tenant tenant)
    {
        var req = PdfFormatters.TryDeserialize(doc.PayloadEntrada);
        var homologacao = doc.Ambiente == (short)Ambiente.Homologacao;
        var contingenciaOffline = req?.ContingenciaOffline == true ||
                                  string.Equals(doc.ModoContingencia, "OFFLINE", StringComparison.OrdinalIgnoreCase);
        var qr = PdfBarcodes.ExtrairQrCode(doc.XmlAssinado);
        var urlChave = PdfBarcodes.ExtrairUrlChave(doc.XmlAssinado)
                       ?? $"https://www.fazenda.{tenant.Uf.ToLowerInvariant()}.gov.br/nfce/consulta";
        var dhAutorizacao = PdfBarcodes.ExtrairDataAutorizacao(doc.XmlRetornoSefaz);
        var dataEmissao = doc.CriadoEm.ToLocalTime();
        var numeroFmt = PdfFormatters.FormatarNumeroNfe(doc.Numero);
        var serieFmt = (doc.Serie ?? 1).ToString("000");

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.ContinuousSize(80, Unit.Millimetre);
                page.Margin(3.5f, Unit.Millimetre);
                page.DefaultTextStyle(x => x.FontSize(7));

                page.Content().Column(col =>
                {
                    // ---- Cabeçalho ----
                    col.Item().AlignCenter().Text(tenant.RazaoSocial).Bold().FontSize(7.5f);
                    col.Item().AlignCenter().Text(
                        $"{tenant.Logradouro ?? "-"}, {tenant.Numero ?? "-"}, {tenant.Bairro ?? "-"}, {tenant.NomeMunicipio ?? "-"}/{tenant.Uf}")
                        .FontSize(6.5f);
                    col.Item().AlignCenter().Text($"CNPJ: {PdfFormatters.FormatarCnpj(tenant.Cnpj)}  IE: {tenant.InscricaoEstadual ?? "-"}").FontSize(6.5f);

                    col.Item().PaddingTop(3).LineHorizontal(1.0f);
                    col.Item().PaddingTop(2).AlignCenter().Text("DANFE NFC-e - Documento Auxiliar").Bold().FontSize(7);
                    col.Item().AlignCenter().Text("da Nota Fiscal do Consumidor Eletrônica").FontSize(6.8f);

                    // ---- Detalhe da Venda (2 linhas por item, padrão bobina 80mm) ----
                    col.Item().PaddingTop(4).Column(c =>
                    {
                        c.Item().Row(r =>
                        {
                            r.ConstantItem(22).Text("ITEM").Bold().FontSize(6);
                            r.ConstantItem(32).Text("CÓDIGO").Bold().FontSize(6);
                            r.RelativeItem().Text("DESCRIÇÃO DO PRODUTO").Bold().FontSize(6);
                        });
                        c.Item().Row(r =>
                        {
                            r.ConstantItem(30).Text("");
                            r.ConstantItem(36).AlignRight().Text("QTDE").Bold().FontSize(6);
                            r.ConstantItem(24).AlignCenter().Text("UNID.").Bold().FontSize(6);
                            r.RelativeItem().AlignRight().Text("V UNIT. (R$)").Bold().FontSize(6);
                            r.RelativeItem().AlignRight().Text("V. ITEM (R$)").Bold().FontSize(6);
                        });
                        c.Item().PaddingTop(1).LineHorizontal(0.5f);

                        if (req?.Itens is { Count: > 0 } itens)
                        {
                            for (var i = 0; i < itens.Count; i++)
                            {
                                var item = itens[i];
                                if (i > 0)
                                {
                                    c.Item().PaddingTop(2).LineHorizontal(0.4f).LineDashPattern([2f, 2f]);
                                }
                                c.Item().PaddingTop(2).Row(r =>
                                {
                                    r.ConstantItem(22).Text((i + 1).ToString("000")).FontSize(6.5f);
                                    r.ConstantItem(32).Text(item.Codigo).FontSize(6.5f);
                                    r.RelativeItem().Text(item.Descricao).FontSize(6.5f);
                                });
                                c.Item().Row(r =>
                                {
                                    r.ConstantItem(30).Text("");
                                    r.ConstantItem(36).AlignRight().Text(item.Quantidade.ToString("N2")).FontSize(6.5f);
                                    r.ConstantItem(24).AlignCenter().Text(item.Unidade ?? "UN").FontSize(6.5f);
                                    r.RelativeItem().AlignRight().Text(item.ValorUnitario.ToString("N2")).FontSize(6.5f);
                                    r.RelativeItem().AlignRight().Text(item.ValorTotal.ToString("N2")).FontSize(6.5f);
                                });
                            }
                        }
                    });

                    col.Item().PaddingTop(3).LineHorizontal(0.8f);

                    // ---- Totais e Pagamento ----
                    var totais = req?.Totais;
                    col.Item().PaddingTop(2).Row(row =>
                    {
                        row.RelativeItem().Text("QTD. TOTAL DE ITENS").FontSize(6.8f);
                        row.ConstantItem(60).AlignRight().Text((req?.Itens?.Count ?? 0).ToString()).FontSize(6.8f);
                    });
                    if (totais?.ValorDesconto is > 0)
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Text("DESCONTO").FontSize(6.8f);
                            row.ConstantItem(60).AlignRight().Text($"-{totais.ValorDesconto.Value:N2}").FontSize(6.8f);
                        });
                    }
                    var acrescimos = (totais?.ValorFrete ?? 0) + (totais?.ValorSeguro ?? 0) + (totais?.OutrasDespesas ?? 0);
                    if (acrescimos > 0)
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Text("ACRÉSCIMOS").FontSize(6.8f);
                            row.ConstantItem(60).AlignRight().Text($"+{acrescimos:N2}").FontSize(6.8f);
                        });
                    }
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text("VALOR TOTAL").Bold().FontSize(7.2f);
                        row.ConstantItem(60).AlignRight().Text((totais?.ValorNota ?? 0).ToString("N2")).Bold().FontSize(7.2f);
                    });

                    if (req?.Pagamento is { Count: > 0 } pags)
                    {
                        col.Item().PaddingTop(2).Row(row =>
                        {
                            row.RelativeItem().Text("FORMA DE PAGAMENTO").FontSize(6.8f);
                            row.ConstantItem(60).AlignRight().Text("VALOR PAGO").FontSize(6.8f);
                        });
                        foreach (var pag in pags)
                        {
                            col.Item().Row(row =>
                            {
                                row.RelativeItem().Text(PdfFormatters.NomeFormaPagamento(pag.Forma)).FontSize(6.8f);
                                row.ConstantItem(60).AlignRight().Text(pag.Valor.ToString("N2")).FontSize(6.8f);
                            });
                        }

                        var pago = pags.Sum(p => p.Valor);
                        var troco = pago - (totais?.ValorNota ?? 0);
                        if (troco > 0)
                        {
                            col.Item().Row(row =>
                            {
                                row.RelativeItem().Text("Troco").Bold().FontSize(6.8f);
                                row.ConstantItem(60).AlignRight().Text(troco.ToString("N2")).Bold().FontSize(6.8f);
                            });
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(req?.InformacoesComplementares))
                    {
                        col.Item().PaddingTop(3).LineHorizontal(0.8f);
                        col.Item().PaddingTop(2).AlignCenter().Text(req.InformacoesComplementares).FontSize(6.2f);
                    }

                    col.Item().PaddingTop(3).LineHorizontal(0.8f);

                    // ---- Identificação NFC-e + Consulta + Chave ----
                    if (homologacao)
                    {
                        col.Item().PaddingTop(2).AlignCenter()
                            .Text("HOMOLOGAÇÃO - SEM VALOR FISCAL")
                            .Bold().FontColor(Colors.Red.Darken2).FontSize(7);
                    }
                    if (contingenciaOffline)
                    {
                        col.Item().PaddingTop(1).AlignCenter()
                            .Text("EMITIDA EM CONTINGÊNCIA — Pendente de autorização")
                            .Bold().FontSize(6.8f);
                    }

                    col.Item().PaddingTop(2).AlignCenter().Text($"Número: {numeroFmt} - Série: {serieFmt}").FontSize(6.8f);
                    col.Item().AlignCenter().Text($"Emissão: {dataEmissao:dd/MM/yyyy HH:mm:ss} - Via do consumidor").FontSize(6.8f);

                    col.Item().PaddingTop(3).AlignCenter().Text("Consulte pela chave de acesso em:").FontSize(6.5f);
                    col.Item().AlignCenter().Text(urlChave).FontSize(6.3f);
                    col.Item().PaddingTop(2).AlignCenter().Text("CHAVE DE ACESSO").Bold().FontSize(6.5f);
                    col.Item().AlignCenter().Text(PdfFormatters.FormatarChave(doc.ChaveAcesso)).FontSize(6.5f);

                    col.Item().PaddingTop(3).LineHorizontal(0.8f);

                    // ---- Consumidor ----
                    col.Item().PaddingTop(2).AlignCenter().Text("CONSUMIDOR").Bold().FontSize(6.8f);
                    if (req?.Destinatario is { } dest)
                    {
                        col.Item().AlignCenter().Text($"CPF/CNPJ: {PdfFormatters.FormatarCnpjCpf(dest.CnpjCpf)} - {dest.Nome}").FontSize(6.5f);
                        if (dest.Endereco is { } end)
                        {
                            col.Item().AlignCenter()
                                .Text($"{end.Logradouro ?? "-"}, {end.Numero ?? "-"} - {end.Bairro ?? "-"}")
                                .FontSize(6);
                        }
                    }
                    else
                    {
                        col.Item().AlignCenter().Text("CONSUMIDOR NÃO IDENTIFICADO").FontSize(6.8f);
                    }

                    col.Item().PaddingTop(3).LineHorizontal(0.8f);

                    // ---- QR Code + Protocolo ----
                    col.Item().PaddingTop(2).AlignCenter().Text("Consulta via leitor de QR Code").FontSize(6.8f);
                    if (qr is not null)
                    {
                        col.Item().PaddingTop(3).AlignCenter().Width(28, Unit.Millimetre)
                            .Image(PdfBarcodes.GerarQrCode(qr)).FitWidth();
                    }

                    if (!string.IsNullOrWhiteSpace(doc.ProtocoloAutorizacao))
                    {
                        var protTexto = string.IsNullOrWhiteSpace(dhAutorizacao)
                            ? doc.ProtocoloAutorizacao
                            : $"{doc.ProtocoloAutorizacao}  {dhAutorizacao}";
                        col.Item().PaddingTop(3).AlignCenter().Text($"Protocolo de Autorização: {protTexto}").FontSize(6.5f);
                    }

                    col.Item().PaddingTop(4).LineHorizontal(1.0f);
                });
            });
        });

        return document;
    }
}
