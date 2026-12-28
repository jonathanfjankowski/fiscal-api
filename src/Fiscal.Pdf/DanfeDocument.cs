using Fiscal.Core.Contracts;
using Fiscal.Core.Entities;
using Fiscal.Core.Enums;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Fiscal.Pdf;

/// <summary>
/// DANFE A4 Retrato (NF-e modelo 55) conforme Manual de Orientação do
/// Contribuinte (MOC — Anexo I) e NT 2025.002 / NT 2026.005 (IBS / CBS / IS),
/// com suporte a logotipo do emitente.
/// </summary>
internal static class DanfeDocument
{
    public static byte[] Gerar(DocumentoFiscal doc, Tenant tenant) =>
        CriarDocumento(doc, tenant).GeneratePdf();

    internal static IDocument CriarDocumento(DocumentoFiscal doc, Tenant tenant)
    {
        var req = PdfFormatters.TryDeserialize(doc.PayloadEntrada);
        var homologacao = doc.Ambiente == (short)Ambiente.Homologacao;
        var entrada = string.Equals(req?.TipoOperacao, "entrada", StringComparison.OrdinalIgnoreCase);
        var numeroFmt = PdfFormatters.FormatarNumeroNfe(doc.Numero);
        var serieFmt = (doc.Serie ?? 1).ToString();
        var dataEmissao = doc.CriadoEm.ToLocalTime();
        var dhAutorizacao = PdfBarcodes.ExtrairDataAutorizacao(doc.XmlRetornoSefaz);
        var protocoloTexto = string.IsNullOrWhiteSpace(doc.ProtocoloAutorizacao)
            ? "-"
            : string.IsNullOrWhiteSpace(dhAutorizacao)
                ? doc.ProtocoloAutorizacao
                : $"{doc.ProtocoloAutorizacao}  {dhAutorizacao}";

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(16);
                page.DefaultTextStyle(x => x.FontSize(7.5f));

                page.Header().Column(col =>
                {
                    // ---- Canhoto (somente na 1ª página) ----
                    col.Item().ShowOnce().Column(canhoto =>
                    {
                        canhoto.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(4.2f);
                                c.RelativeColumn(1f);
                            });

                            t.Cell().Column(left =>
                            {
                                left.Item().Border(0.6f).Padding(3).Text(
                                    $"RECEBEMOS DE {tenant.RazaoSocial.ToUpperInvariant()}, OS PRODUTOS E/OU SERVIÇOS CONSTANTES DA NOTA FISCAL ELETRÔNICA INDICADA AO LADO")
                                    .FontSize(5.8f);

                                left.Item().Row(r =>
                                {
                                    r.RelativeItem(1.2f).Border(0.6f).Padding(3).Column(x =>
                                    {
                                        x.Item().Text("DATA DE RECEBIMENTO").Bold().FontSize(5.2f);
                                        x.Item().PaddingTop(8).Text(" ").FontSize(6);
                                    });
                                    r.RelativeItem(2.8f).Border(0.6f).Padding(3).Column(x =>
                                    {
                                        x.Item().Text("IDENTIFICAÇÃO E ASSINATURA DO RECEBEDOR").Bold().FontSize(5.2f);
                                        x.Item().PaddingTop(8).Text(" ").FontSize(6);
                                    });
                                });
                            });

                            t.Cell().Border(0.6f).Padding(3).AlignCenter().AlignMiddle().Column(x =>
                            {
                                x.Item().AlignCenter().Text("NF-e").Bold().FontSize(8.5f);
                                x.Item().AlignCenter().Text($"Nº {numeroFmt}").Bold().FontSize(8);
                                x.Item().AlignCenter().Text($"Série: {serieFmt}").Bold().FontSize(7.5f);
                            });
                        });

                        canhoto.Item().PaddingVertical(4).LineHorizontal(0.5f).LineDashPattern([3f, 3f]);
                    });

                    // ---- Cabeçalho principal (3 colunas MOC) ----
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2.15f); // Emitente + Logo
                            c.RelativeColumn(1.05f); // DANFE
                            c.RelativeColumn(2.35f); // Chave + Barcode
                        });

                        // Coluna 1: Logo + Identificação do Emitente
                        t.Cell().Border(0.6f).Padding(4).Column(c =>
                        {
                            if (tenant.Logo is { Length: > 0 } logoBytes)
                            {
                                c.Item().Height(42).AlignCenter().Image(logoBytes).FitArea();
                                c.Item().PaddingTop(2);
                            }

                            c.Item().AlignCenter().Text(tenant.RazaoSocial).Bold().FontSize(8.5f);
                            var endLinha1 = $"{tenant.Logradouro ?? "-"}, {tenant.Numero ?? "-"}" +
                                            (string.IsNullOrWhiteSpace(tenant.Complemento) ? "" : $" - {tenant.Complemento}");
                            c.Item().AlignCenter().Text($"{endLinha1}, {tenant.Bairro ?? "-"}").FontSize(6.5f);
                            c.Item().AlignCenter().Text($"{tenant.NomeMunicipio ?? "-"}").FontSize(6.5f);
                            c.Item().AlignCenter().Text($"{tenant.Uf} CEP {PdfFormatters.FormatarCep(tenant.Cep)}").FontSize(6.5f);
                        });

                        // Coluna 2: DANFE + Entrada/Saída + Nº/Série/Folha
                        t.Cell().Border(0.6f).Padding(4).Column(c =>
                        {
                            c.Item().AlignCenter().Text("DANFE").Bold().FontSize(12);
                            c.Item().AlignCenter().Text("DOCUMENTO AUXILIAR DE\nNOTA FISCAL ELETRÔNICA").Bold().FontSize(6);

                            c.Item().PaddingTop(4).Row(r =>
                            {
                                r.RelativeItem().Column(op =>
                                {
                                    op.Item().Text("0 - Entrada").FontSize(6.5f);
                                    op.Item().Text("1 - Saída").FontSize(6.5f);
                                });
                                r.ConstantItem(22).Border(0.8f).AlignCenter().AlignMiddle()
                                    .Text(entrada ? "0" : "1").Bold().FontSize(10);
                            });

                            c.Item().PaddingTop(4).AlignCenter().Text($"Nº  {numeroFmt}").Bold().FontSize(8.5f);
                            c.Item().AlignCenter().Text($"Série: {serieFmt}").Bold().FontSize(7.5f);
                            c.Item().PaddingTop(2).AlignCenter().Text(text =>
                            {
                                text.Span("Folha ").FontSize(6.5f);
                                text.CurrentPageNumber().FontSize(6.5f);
                                text.Span(" / ").FontSize(6.5f);
                                text.TotalPages().FontSize(6.5f);
                            });
                        });

                        // Coluna 3: Barcode + Chave de Acesso + Consulta
                        t.Cell().Border(0.6f).Padding(4).Column(c =>
                        {
                            var barcode = PdfBarcodes.GerarCodigoBarrasChave(doc.ChaveAcesso);
                            if (barcode is not null)
                            {
                                c.Item().Height(36).AlignCenter().Image(barcode).FitArea();
                            }
                            else
                            {
                                c.Item().Height(26).AlignCenter().AlignMiddle()
                                    .Text("[CHAVE SEM 44 DÍGITOS]").FontSize(6.5f).FontColor(Colors.Grey.Darken1);
                            }

                            c.Item().PaddingTop(2).BorderTop(0.5f).PaddingTop(2).Column(k =>
                            {
                                k.Item().Text("CHAVE DE ACESSO DA NF-E").Bold().FontSize(5.2f);
                                k.Item().AlignCenter().Text(PdfFormatters.FormatarChave(doc.ChaveAcesso)).Bold().FontSize(7.2f);
                            });

                            c.Item().PaddingTop(3).BorderTop(0.5f).PaddingTop(3).AlignCenter()
                                .Text("Consulta de autenticidade no portal da NF-e\nwww.nfe.fazenda.gov.br/portal ou no site da Sefaz Autorizadora")
                                .FontSize(6);
                        });
                    });

                    // ---- Natureza / Protocolo / Inscrições / CRT + Regime IBS/CBS ----
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.65f);
                            c.RelativeColumn(1.35f);
                        });
                        Campo(t.Cell(), "NATUREZA DA OPERAÇÃO", req?.NaturezaOperacao ?? "VENDA DE MERCADORIA");
                        Campo(t.Cell(), "PROTOCOLO DE AUTORIZAÇÃO DE USO", protocoloTexto);
                    });

                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn();
                            c.RelativeColumn();
                            c.RelativeColumn();
                        });
                        Campo(t.Cell(), "INSCRIÇÃO ESTADUAL", tenant.InscricaoEstadual ?? "-");
                        Campo(t.Cell(), "INSCR. ESTADUAL DO SUBST. TRIB.", "-");
                        Campo(t.Cell(), "C.N.P.J. / C.P.F.", PdfFormatters.FormatarCnpj(tenant.Cnpj));
                    });

                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn();
                            c.RelativeColumn();
                        });
                        Campo(t.Cell(), "CÓDIGO DO REGIME TRIBUTÁRIO", PdfFormatters.RotuloCrtDanfe(tenant.RegimeTributario));
                        Campo(t.Cell(), "TIPO DE REGIME DE APURAÇÃO DO IBS E DA CBS",
                            PdfFormatters.RotuloTipoRegimeIbsCbs(tenant.TipoRegimeIbsCbs));
                    });

                    if (homologacao)
                    {
                        col.Item().PaddingTop(2).Background(Colors.Red.Lighten5).Border(0.6f).BorderColor(Colors.Red.Darken2)
                            .Padding(2).AlignCenter()
                            .Text("EMISSÃO EM HOMOLOGAÇÃO — SEM VALOR FISCAL")
                            .Bold().FontSize(8).FontColor(Colors.Red.Darken2);
                    }
                });

                page.Content().PaddingTop(4).Column(col =>
                {
                    // ---- DESTINATÁRIO / REMETENTE ----
                    var dest = req?.Destinatario;
                    col.Item().Text("DESTINATÁRIO / REMETENTE").Bold().FontSize(6.5f);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(5.8f);
                            c.RelativeColumn(2.4f);
                            c.RelativeColumn(1.8f);
                        });
                        Campo(t.Cell(), "NOME / RAZÃO SOCIAL", dest?.Nome ?? "-");
                        Campo(t.Cell(), "C.N.P.J. / C.P.F.", dest is null ? "-" : PdfFormatters.FormatarCnpjCpf(dest.CnpjCpf));
                        Campo(t.Cell(), "DATA DA EMISSÃO", dataEmissao.ToString("dd/MM/yyyy"));
                    });
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(4.8f);
                            c.RelativeColumn(2.1f);
                            c.RelativeColumn(1.3f);
                            c.RelativeColumn(1.8f);
                        });
                        var endTexto = dest?.Endereco is null
                            ? "-"
                            : $"{dest.Endereco.Logradouro ?? "-"}, {dest.Endereco.Numero ?? "-"}" +
                              (string.IsNullOrWhiteSpace(dest.Endereco.Complemento) ? "" : $" - {dest.Endereco.Complemento}");
                        Campo(t.Cell(), "ENDEREÇO", endTexto);
                        Campo(t.Cell(), "BAIRRO / DISTRITO", dest?.Endereco?.Bairro ?? "-");
                        Campo(t.Cell(), "CEP", PdfFormatters.FormatarCep(dest?.Endereco?.Cep));
                        Campo(t.Cell(), "DATA DA ENTRADA / SAÍDA", dataEmissao.ToString("dd/MM/yyyy"));
                    });
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.8f);
                            c.RelativeColumn(1.6f);
                            c.RelativeColumn(0.8f);
                            c.RelativeColumn(2.0f);
                            c.RelativeColumn(1.8f);
                        });
                        Campo(t.Cell(), "MUNICÍPIO", dest?.Endereco?.NomeMunicipio ?? "-");
                        Campo(t.Cell(), "FONE / FAX", "-");
                        Campo(t.Cell(), "UF", dest?.Endereco?.Uf ?? "-");
                        Campo(t.Cell(), "INSCRIÇÃO ESTADUAL", dest?.InscricaoEstadual ?? "-");
                        Campo(t.Cell(), "HORA DA SAÍDA", dataEmissao.ToString("HH:mm:ss"));
                    });

                    // ---- TOTAL DOS PRODUTOS E TOTAL DA NOTA ----
                    var t2 = req?.Totais;
                    col.Item().PaddingTop(4).Text("TOTAL DOS PRODUTOS E TOTAL DA NOTA").Bold().FontSize(6.5f);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            for (var i = 0; i < 5; i++) c.RelativeColumn();
                        });
                        Campo(t.Cell(), "VALOR TOTAL DOS PRODUTOS", (t2?.ValorProdutos ?? 0).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO FRETE", (t2?.ValorFrete ?? 0).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO SEGURO", (t2?.ValorSeguro ?? 0).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "DESCONTO", (t2?.ValorDesconto ?? 0).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "OUTRAS DESPESAS", (t2?.OutrasDespesas ?? 0).ToString("N2"), alignRight: true);
                        t.Cell().ColumnSpan(5).Border(0.5f).Padding(2.5f).Column(x =>
                        {
                            x.Item().Text("VALOR TOTAL DA NOTA").Bold().FontSize(5.2f);
                            x.Item().Text((t2?.ValorNota ?? 0).ToString("N2")).Bold().FontSize(7.5f);
                        });
                    });

                    // ---- TOTAL DO ICMS / IPI ----
                    col.Item().PaddingTop(4).Text("TOTAL DO ICMS / IPI").Bold().FontSize(6.5f);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            for (var i = 0; i < 5; i++) c.RelativeColumn();
                        });
                        Campo(t.Cell(), "BASE DE CÁLCULO DO ICMS", PdfFormatters.SomaBaseIcms(req).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO ICMS", PdfFormatters.SomaIcms(req).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "BASE DE CÁLCULO DO ICMS ST", PdfFormatters.SomaBcSt(req).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO ICMS ST", PdfFormatters.SomaSt(req).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO IPI", PdfFormatters.SomaIpi(req).ToString("N2"), alignRight: true);
                    });
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            for (var i = 0; i < 4; i++) c.RelativeColumn();
                        });
                        Campo(t.Cell(), "VALOR DO FCP", PdfFormatters.SomaFcp(req).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO FCP RETIDO POR ST", PdfFormatters.SomaFcpRetidoSt(req).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO DIFAL NA UF DE DESTINO", PdfFormatters.SomaDifalDestino(req).ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO FCP NA UF DE DESTINO", PdfFormatters.SomaFcpDestino(req).ToString("N2"), alignRight: true);
                    });

                    // ---- TOTAL DO IBS / CBS / IS ----
                    var vCbs = PdfFormatters.SomaCbs(req);
                    var vIbsUf = PdfFormatters.SomaIbsEstadual(req);
                    var vIbsMun = PdfFormatters.SomaIbsMunicipal(req);
                    var vIs = PdfFormatters.SomaIs(req);
                    col.Item().PaddingTop(4).Text("TOTAL DO IBS / CBS / IS").Bold().FontSize(6.5f);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            for (var i = 0; i < 4; i++) c.RelativeColumn();
                        });
                        Campo(t.Cell(), "VALOR DA CBS", vCbs.ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO IBS UF", vIbsUf.ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO IBS MUNICÍPIO", vIbsMun.ToString("N2"), alignRight: true);
                        Campo(t.Cell(), "VALOR DO IMPOSTO SELETIVO", vIs.ToString("N2"), alignRight: true);
                    });

                    // ---- TRANSPORTADOR / VOLUMES TRANSPORTADOS ----
                    var tra = req?.Transporte;
                    col.Item().PaddingTop(4).Text("TRANSPORTADOR / VOLUMES TRANSPORTADOS").Bold().FontSize(6.5f);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.5f);
                            c.RelativeColumn(1.8f);
                            c.RelativeColumn(1.0f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(0.6f);
                            c.RelativeColumn(1.9f);
                        });
                        Campo(t.Cell(), "NOME / RAZÃO SOCIAL", tra?.Transportadora?.Nome ?? "-");
                        Campo(t.Cell(), "FRETE POR CONTA", PdfFormatters.NomeModalidadeFrete(tra?.ModalidadeFrete, req?.Totais.ValorFrete));
                        Campo(t.Cell(), "CÓDIGO ANTT", "-");
                        Campo(t.Cell(), "PLACA DO VEÍCULO", "-");
                        Campo(t.Cell(), "UF", "-");
                        Campo(t.Cell(), "C.N.P.J. / C.P.F.", tra?.Transportadora?.CnpjCpf is { } cnpj ? PdfFormatters.FormatarCnpjCpf(cnpj) : "-");
                    });
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(4.5f);
                            c.RelativeColumn(2.8f);
                            c.RelativeColumn(0.7f);
                            c.RelativeColumn(2.0f);
                        });
                        Campo(t.Cell(), "ENDEREÇO", tra?.Transportadora?.EnderecoLogradouro ?? "-");
                        Campo(t.Cell(), "MUNICÍPIO", tra?.Transportadora?.EnderecoMunicipio ?? "-");
                        Campo(t.Cell(), "UF", tra?.Transportadora?.EnderecoUf ?? "-");
                        Campo(t.Cell(), "INSCRIÇÃO ESTADUAL", tra?.Transportadora?.InscricaoEstadual ?? "-");
                    });
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.0f);
                            c.RelativeColumn(2.0f);
                            c.RelativeColumn(2.0f);
                            c.RelativeColumn(1.6f);
                            c.RelativeColumn(1.7f);
                            c.RelativeColumn(1.7f);
                        });

                        var volumes = tra?.Volumes is { Count: > 0 } vols ? vols : [new VolumeDto()];
                        foreach (var vol in volumes)
                        {
                            Campo(t.Cell(), "QUANTIDADE", vol.Quantidade?.ToString() ?? "0");
                            Campo(t.Cell(), "ESPÉCIE", vol.Especie ?? "-");
                            Campo(t.Cell(), "MARCA", vol.Marca ?? "-");
                            Campo(t.Cell(), "NÚMERO", vol.Numeracao ?? "-");
                            Campo(t.Cell(), "PESO BRUTO", (vol.PesoBruto ?? 0).ToString("N3"), alignRight: true);
                            Campo(t.Cell(), "PESO LÍQUIDO", (vol.PesoLiquido ?? 0).ToString("N3"), alignRight: true);
                        }
                    });

                    // ---- DADOS DOS PRODUTOS / SERVIÇOS (8 colunas NT 2026.005) ----
                    col.Item().PaddingTop(4).Text("DADOS DOS PRODUTOS / SERVIÇOS").Bold().FontSize(6.5f);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2.3f); // DESCRIÇÃO DO PRODUTO / SERVIÇO
                            c.ConstantColumn(44);  // CST / CFOP
                            c.ConstantColumn(40);  // QTD / UN
                            c.ConstantColumn(42);  // VLR UNIT
                            c.ConstantColumn(40);  // VLR TOTAL
                            c.RelativeColumn(1.3f); // BASES DE CÁLCULO
                            c.RelativeColumn(1.3f); // ALÍQUOTAS
                            c.RelativeColumn(1.3f); // VALOR DOS TRIBUTOS
                        });

                        t.Header(header =>
                        {
                            string[] headers =
                            [
                                "DESCRIÇÃO DO PRODUTO / SERVIÇO",
                                "CST / CFOP",
                                "QTD / UN",
                                "VLR UNIT",
                                "VLR TOTAL",
                                "BASES DE CÁLCULO",
                                "ALÍQUOTAS",
                                "VALOR DOS TRIBUTOS",
                            ];
                            foreach (var h in headers)
                            {
                                header.Cell().Border(0.6f).Background("#EAEAEA").Padding(2)
                                    .AlignCenter().AlignMiddle().Text(h).Bold().FontSize(5.4f);
                            }
                        });

                        foreach (var item in req?.Itens ?? [])
                        {
                            var icms = item.Impostos?.Icms;
                            var ipi = item.Impostos?.Ipi;
                            var ibs = item.Impostos?.IbsCbs;
                            var impSel = item.Impostos?.Is;
                            var cst = icms?.Cst ?? icms?.Csosn ?? "-";

                            // Coluna 1: Descrição + NCM + cClassTrib
                            t.Cell().Border(0.5f).Padding(2.5f).Column(c =>
                            {
                                c.Item().Text($"{item.Codigo} - {item.Descricao}").FontSize(6.2f);
                                var meta = new List<string>();
                                if (!string.IsNullOrWhiteSpace(item.Ncm))
                                    meta.Add($"[NCM {item.Ncm}]");
                                if (!string.IsNullOrWhiteSpace(ibs?.CClassTrib))
                                    meta.Add($"[cClassTrib {ibs.CClassTrib}]");
                                if (meta.Count > 0)
                                    c.Item().Text(string.Join(" ", meta)).FontSize(5.8f);
                            });

                            // Coluna 2: CST / CFOP
                            t.Cell().Border(0.5f).Padding(2.5f).Column(c =>
                            {
                                c.Item().Text($"CST: {cst}").FontSize(6);
                                c.Item().Text($"CFOP: {item.Cfop ?? "-"}").FontSize(6);
                            });

                            // Coluna 3: QTD / UN
                            t.Cell().Border(0.5f).Padding(2.5f).AlignRight().Column(c =>
                            {
                                c.Item().AlignRight().Text(item.Quantidade.ToString("N4")).FontSize(6);
                                c.Item().AlignRight().Text($"[{item.Unidade ?? "UN"}]").FontSize(6);
                            });

                            // Coluna 4: VLR UNIT
                            t.Cell().Border(0.5f).Padding(2.5f).AlignRight()
                                .Text(item.ValorUnitario.ToString("N6")).FontSize(6);

                            // Coluna 5: VLR TOTAL
                            t.Cell().Border(0.5f).Padding(2.5f).AlignRight()
                                .Text(item.ValorTotal.ToString("N2")).FontSize(6.2f);

                            // Coluna 6: BASES DE CÁLCULO
                            t.Cell().Border(0.5f).Padding(2.5f).Column(c =>
                            {
                                LinhaTributo(c, "ICMS", icms?.BaseCalculo);
                                LinhaTributo(c, "IBS/CBS", ibs?.BaseCalculo);
                                LinhaTributo(c, "IS", impSel?.BaseCalculo);
                                LinhaTributo(c, "IPI", ipi?.BaseCalculo);
                            });

                            // Coluna 7: ALÍQUOTAS
                            t.Cell().Border(0.5f).Padding(2.5f).Column(c =>
                            {
                                LinhaTributoDuplo(c, "ICMS", icms?.Aliquota, "CBS", ibs?.AliquotaCbs, "%");
                                LinhaTributoDuplo(c, "IBS UF", ibs?.AliquotaIbsEstadual, "IPI", ipi?.Aliquota, "%");
                                LinhaTributoDuplo(c, "IBS MUN", ibs?.AliquotaIbsMunicipal, "IS", impSel?.Aliquota, "%");
                            });

                            // Coluna 8: VALOR DOS TRIBUTOS
                            t.Cell().Border(0.5f).Padding(2.5f).Column(c =>
                            {
                                LinhaTributoDuplo(c, "ICMS", icms?.Valor, "CBS", ibs?.ValorCbs);
                                LinhaTributoDuplo(c, "IBS UF", ibs?.ValorIbsEstadual, "IPI", ipi?.Valor);
                                LinhaTributoDuplo(c, "IBS MUN", ibs?.ValorIbsMunicipal, "IS", impSel?.Valor);
                            });
                        }
                    });
                });

                // ---- DADOS ADICIONAIS fixado no rodapé da página (padrão MOC) ----
                page.Footer().Column(col =>
                {
                    col.Item().Text("DADOS ADICIONAIS").Bold().FontSize(6.5f);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(7.0f);
                            c.RelativeColumn(3.0f);
                        });

                        t.Cell().MinHeight(75).Border(0.6f).Padding(3).Column(x =>
                        {
                            x.Item().Text("INFORMAÇÕES COMPLEMENTARES").Bold().FontSize(5.2f);
                            if (!string.IsNullOrWhiteSpace(req?.InformacoesComplementares))
                                x.Item().PaddingTop(2).Text(req.InformacoesComplementares).FontSize(6.5f);

                            if (req?.NfesReferenciadas is { Count: > 0 } refs)
                            {
                                var chaves = string.Join("; ", refs.Select(r => PdfFormatters.FormatarChave(r.ChaveAcesso)));
                                x.Item().PaddingTop(2).Text($"NF-e referenciadas: {chaves}").FontSize(6.2f);
                            }

                            if (!string.IsNullOrEmpty(doc.MotivoStatus))
                                x.Item().PaddingTop(2).Text(doc.MotivoStatus).FontSize(6);

                            if (doc.ModoContingencia is not null)
                            {
                                x.Item().PaddingTop(1).Text(
                                    $"[Contingência: {doc.ModoContingencia}" +
                                    (doc.EpecProtocolo is not null ? $" — EPEC {doc.EpecProtocolo}" : "") + "]")
                                    .FontSize(6);
                            }
                        });

                        t.Cell().MinHeight(75).Border(0.6f).Padding(3).Column(x =>
                        {
                            x.Item().Text("RESERVADO AO FISCO").Bold().FontSize(5.2f);
                        });
                    });

                    col.Item().PaddingTop(2).Row(r =>
                    {
                        r.RelativeItem().Text($"FiscalAPI — DANFE gerado em {DateTimeOffset.Now:dd/MM/yyyy HH:mm}").FontSize(6).FontColor(Colors.Grey.Darken1);
                        r.RelativeItem().AlignRight().Text(t =>
                        {
                            t.Span("Página ").FontSize(6).FontColor(Colors.Grey.Darken1);
                            t.CurrentPageNumber().FontSize(6).FontColor(Colors.Grey.Darken1);
                            t.Span(" de ").FontSize(6).FontColor(Colors.Grey.Darken1);
                            t.TotalPages().FontSize(6).FontColor(Colors.Grey.Darken1);
                        });
                    });
                });
            });
        });

        return document;
    }

    private static void Campo(IContainer cell, string label, string valor, bool alignRight = false, bool bold = false)
    {
        cell.Border(0.5f).Padding(2.5f).Column(x =>
        {
            x.Item().Text(label).Bold().FontSize(5.2f);
            var textItem = alignRight ? x.Item().AlignRight() : x.Item();
            var span = textItem.Text(valor).FontSize(7.2f);
            if (bold) span.Bold();
        });
    }

    private static void LinhaTributo(ColumnDescriptor col, string nome, decimal? valor)
    {
        var texto = valor is { } v ? $"{nome}: {v:N2}" : $"{nome}: -";
        col.Item().Text(texto).FontSize(5.5f);
    }

    private static void LinhaTributoDuplo(
        ColumnDescriptor col,
        string nome1,
        decimal? val1,
        string nome2,
        decimal? val2,
        string sufixo = "")
    {
        var s1 = val1 is { } v1 ? $"{v1:N2}{sufixo}" : "-";
        var s2 = val2 is { } v2 ? $"{v2:N2}{sufixo}" : "-";
        col.Item().Text($"{nome1}: {s1} / {nome2}: {s2}").FontSize(5.5f);
    }
}
