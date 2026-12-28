using Fiscal.Core.Contracts;
using Fiscal.Core.Entities;
using Fiscal.Core.Enums;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Fiscal.Pdf;

/// <summary>
/// DANFSe v2.0 — Documento Auxiliar da NFS-e no Padrão Nacional (ADN v2.0),
/// com suporte a logotipo do prestador e bloco completo de Tributação IBS/CBS.
/// </summary>
internal static class DanfseDocument
{
    public static byte[] Gerar(DocumentoFiscal doc, Tenant tenant) =>
        CriarDocumento(doc, tenant).GeneratePdf();

    internal static IDocument CriarDocumento(DocumentoFiscal doc, Tenant tenant)
    {
        var subst = PdfFormatters.TryDeserializeDpsSubstituicao(doc.PayloadEntrada);
        var req = subst?.Dps ?? PdfFormatters.TryDeserializeDps(doc.PayloadEntrada);
        var servico = req?.Servico;
        var valores = req?.Valores;
        var tomador = req?.Tomador;
        var ibsCbs = req?.IbsCbs;
        var homologacao = doc.Ambiente == (short)Ambiente.Homologacao;
        var competencia = DateOnly.TryParse(req?.DataCompetencia, out var data)
            ? data
            : new DateOnly(doc.CriadoEm.Year, doc.CriadoEm.Month, doc.CriadoEm.Day);
        var dataEmissao = doc.CriadoEm.ToLocalTime();

        var chaveLimpa = doc.ChaveAcesso?.Trim();
        var qrConteudo = !string.IsNullOrWhiteSpace(chaveLimpa)
            ? $"https://www.nfse.gov.br/ConsultaPublica/?tpc=1&chave={chaveLimpa}"
            : null;

        // Cálculos auxiliares de exibição (somente apresentação dos valores já informados)
        var vServ = valores?.ValorServicos ?? 0m;
        var vDescIncond = valores?.DescontoIncondicionado ?? 0m;
        var bcIssqn = Math.Max(0m, vServ - vDescIncond);
        var aliqIssqn = valores?.AliquotaIssqn ?? 0m;
        var vIssqn = Math.Round(bcIssqn * aliqIssqn / 100m, 2, MidpointRounding.AwayFromZero);
        var issRetido = valores?.RetencaoIssqn is 2 or 3 ? vIssqn : 0m;
        var fed = valores?.TributacaoFederal;
        var retSociais = (fed?.ValorRetidoCsll ?? 0m);
        var retFed = (fed?.ValorRetidoIrrf ?? 0m) + retSociais + (fed?.ValorRetidoCpp ?? 0m);
        var totalRetencoes = issRetido + retFed;
        var vLiquido = Math.Max(0m, bcIssqn - totalRetencoes);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(16);
                page.DefaultTextStyle(x => x.FontSize(7));

                page.Header().Column(col =>
                {
                    // ---- Cabeçalho superior DANFSe v2.0 ----
                    col.Item().Border(0.6f).Padding(5).Row(row =>
                    {
                        row.RelativeItem(1.4f).AlignMiddle().Column(c =>
                        {
                            c.Item().Text(t =>
                            {
                                t.Span("NFS-e ").Bold().FontSize(14).FontColor(Colors.Green.Darken2);
                                t.Span("Nota Fiscal de\nServiço Eletrônica").FontSize(6.5f);
                            });
                        });

                        row.RelativeItem(1.4f).AlignCenter().AlignMiddle().Column(c =>
                        {
                            c.Item().AlignCenter().Text("DANFSe v2.0").Bold().FontSize(10.5f);
                            c.Item().AlignCenter().Text("Documento Auxiliar da NFS-e").Bold().FontSize(9);
                        });

                        row.RelativeItem(1.3f).AlignMiddle().Column(c =>
                        {
                            c.Item().Text($"Município: {tenant.NomeMunicipio ?? "-"}").FontSize(7);
                            c.Item().Text("Ambiente Gerador: ADN Nacional").FontSize(7);
                            c.Item().Text($"Tipo de Ambiente: {(homologacao ? "Homologação" : "Produção")}").FontSize(7);
                        });
                    });

                    // ---- Bloco Chave + Dados NFS-e/DPS + QR Code ----
                    col.Item().Border(0.6f).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.6f);
                            c.ConstantColumn(125);
                        });

                        t.Cell().Padding(4).Column(left =>
                        {
                            left.Item().Text("CHAVE DE ACESSO DA NFS-E").Bold().FontSize(5.5f);
                            left.Item().Text(string.IsNullOrEmpty(chaveLimpa) ? "-" : chaveLimpa).Bold().FontSize(7.5f);

                            left.Item().PaddingTop(4).Row(r =>
                            {
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("NÚMERO DA NFS-E").Bold().FontSize(5.5f);
                                    x.Item().Text((doc.Numero ?? 0).ToString()).FontSize(7.2f);
                                });
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("COMPETÊNCIA DA NFS-E").Bold().FontSize(5.5f);
                                    x.Item().Text($"{competencia:dd/MM/yyyy}").FontSize(7.2f);
                                });
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("DATA E HORA DA EMISSÃO DA NFS-E").Bold().FontSize(5.5f);
                                    x.Item().Text($"{dataEmissao:dd/MM/yyyy HH:mm}").FontSize(7.2f);
                                });
                            });

                            left.Item().PaddingTop(3).Row(r =>
                            {
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("NÚMERO DA DPS").Bold().FontSize(5.5f);
                                    x.Item().Text((doc.Numero ?? 0).ToString()).FontSize(7.2f);
                                });
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("SÉRIE DA DPS").Bold().FontSize(5.5f);
                                    x.Item().Text((doc.Serie ?? 1).ToString()).FontSize(7.2f);
                                });
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("DATA E HORA DA EMISSÃO DA DPS").Bold().FontSize(5.5f);
                                    x.Item().Text($"{dataEmissao:dd/MM/yyyy HH:mm}").FontSize(7.2f);
                                });
                            });

                            left.Item().PaddingTop(3).Row(r =>
                            {
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("EMITENTE DA NFS-E").Bold().FontSize(5.5f);
                                    x.Item().Text(PdfFormatters.RotuloTipoEmissorDps(req?.TipoEmissor)).FontSize(7.2f);
                                });
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("SITUAÇÃO DA NFS-E").Bold().FontSize(5.5f);
                                    x.Item().Text(doc.Status == StatusDocumento.CANCELADA ? "NFS-e Cancelada" : "NFS-e Gerada").FontSize(7.2f);
                                });
                                r.RelativeItem().Column(x =>
                                {
                                    x.Item().Text("FINALIDADE").Bold().FontSize(5.5f);
                                    x.Item().Text(ibsCbs?.Finalidade is null or 0 ? "NFS-e regular" : $"Finalidade {ibsCbs.Finalidade}").FontSize(7.2f);
                                });
                            });
                        });

                        t.Cell().Padding(4).AlignCenter().AlignMiddle().Column(right =>
                        {
                            if (qrConteudo is not null)
                            {
                                right.Item().Width(64).AlignCenter().Image(PdfBarcodes.GerarQrCode(qrConteudo)).FitWidth();
                            }
                            right.Item().PaddingTop(2).AlignCenter()
                                .Text("A autenticidade desta NFS-e pode ser verificada pela leitura deste código QR ou pela consulta da chave de acesso no Portal Nacional da NFS-e.")
                                .FontSize(5.3f);
                        });
                    });

                    if (homologacao)
                    {
                        col.Item().PaddingTop(2).Background(Colors.Red.Lighten5).Border(0.6f).BorderColor(Colors.Red.Darken2)
                            .Padding(2).AlignCenter()
                            .Text("EMISSÃO EM HOMOLOGAÇÃO — SEM VALOR FISCAL")
                            .Bold().FontSize(8).FontColor(Colors.Red.Darken2);
                    }
                });

                page.Content().Column(col =>
                {
                    // ---- PRESTADOR / FORNECEDOR ----
                    col.Item().Border(0.6f).Padding(4).Column(sec =>
                    {
                        sec.Item().Row(r =>
                        {
                            r.RelativeItem(1.6f).Text("PRESTADOR / FORNECEDOR").Bold().FontSize(6.5f);
                            r.RelativeItem(1.1f).Column(x =>
                            {
                                x.Item().Text("CNPJ / CPF / NIF").Bold().FontSize(5.2f);
                                x.Item().Text(PdfFormatters.FormatarCnpjCpf(tenant.Cnpj)).FontSize(7);
                            });
                            r.RelativeItem(1.1f).Column(x =>
                            {
                                x.Item().Text("INSCRIÇÃO MUNICIPAL").Bold().FontSize(5.2f);
                                x.Item().Text(tenant.InscricaoMunicipal ?? "-").FontSize(7);
                            });
                            r.RelativeItem(1.0f).Column(x =>
                            {
                                x.Item().Text("TELEFONE").Bold().FontSize(5.2f);
                                x.Item().Text("-").FontSize(7);
                            });
                        });
                        sec.Item().PaddingTop(3).Row(r =>
                        {
                            r.RelativeItem(2.7f).Column(x =>
                            {
                                x.Item().Text("NOME / NOME EMPRESARIAL").Bold().FontSize(5.2f);
                                x.Item().Text(tenant.RazaoSocial).FontSize(7);
                            });
                            r.RelativeItem(1.1f).Column(x =>
                            {
                                x.Item().Text("MUNICÍPIO / SIGLA UF").Bold().FontSize(5.2f);
                                x.Item().Text($"{tenant.NomeMunicipio ?? "-"} - {tenant.Uf}").FontSize(7);
                            });
                            r.RelativeItem(1.0f).Column(x =>
                            {
                                x.Item().Text("CÓDIGO IBGE / CEP").Bold().FontSize(5.2f);
                                x.Item().Text($"{tenant.CodigoMunicipioIbge ?? "-"} / {PdfFormatters.FormatarCep(tenant.Cep)}").FontSize(7);
                            });
                        });
                        sec.Item().PaddingTop(3).Row(r =>
                        {
                            var endPrest = $"{tenant.Logradouro ?? "-"}, {tenant.Numero ?? "-"}, {tenant.Bairro ?? "-"}";
                            r.RelativeItem(2.7f).Column(x =>
                            {
                                x.Item().Text("ENDEREÇO").Bold().FontSize(5.2f);
                                x.Item().Text(endPrest).FontSize(7);
                            });
                            r.RelativeItem(2.1f).Column(x =>
                            {
                                x.Item().Text("E-MAIL").Bold().FontSize(5.2f);
                                x.Item().Text("-").FontSize(7);
                            });
                        });
                        sec.Item().PaddingTop(3).Row(r =>
                        {
                            var simples = tenant.RegimeTributario is 1 or 2 or 4 ? "Optante" : "Não optante";
                            r.RelativeItem(2.7f).Column(x =>
                            {
                                x.Item().Text("SIMPLES NACIONAL NA DATA DE COMPETÊNCIA").Bold().FontSize(5.2f);
                                x.Item().Text(simples).FontSize(7);
                            });
                            r.RelativeItem(2.1f).Column(x =>
                            {
                                x.Item().Text("REGIME DE APURAÇÃO TRIBUTÁRIA PELO SN").Bold().FontSize(5.2f);
                                x.Item().Text(req?.RegimeApuracaoIbsCbsSn?.ToString() ?? "-").FontSize(7);
                            });
                        });
                    });

                    // ---- TOMADOR / ADQUIRENTE ----
                    col.Item().Border(0.6f).Padding(4).Column(sec =>
                    {
                        if (tomador is { } toma)
                        {
                            sec.Item().Row(r =>
                            {
                                r.RelativeItem(1.6f).Text("TOMADOR / ADQUIRENTE").Bold().FontSize(6.5f);
                                r.RelativeItem(1.1f).Column(x =>
                                {
                                    x.Item().Text("CNPJ / CPF / NIF").Bold().FontSize(5.2f);
                                    x.Item().Text(PdfFormatters.FormatarCnpjCpf(toma.CnpjCpf)).FontSize(7);
                                });
                                r.RelativeItem(1.1f).Column(x =>
                                {
                                    x.Item().Text("INSCRIÇÃO MUNICIPAL").Bold().FontSize(5.2f);
                                    x.Item().Text(toma.InscricaoMunicipal ?? "-").FontSize(7);
                                });
                                r.RelativeItem(1.0f).Column(x =>
                                {
                                    x.Item().Text("TELEFONE").Bold().FontSize(5.2f);
                                    x.Item().Text(toma.Telefone ?? "-").FontSize(7);
                                });
                            });
                            sec.Item().PaddingTop(3).Row(r =>
                            {
                                r.RelativeItem(2.7f).Column(x =>
                                {
                                    x.Item().Text("NOME / NOME EMPRESARIAL").Bold().FontSize(5.2f);
                                    x.Item().Text(toma.Nome ?? "-").FontSize(7);
                                });
                                r.RelativeItem(1.1f).Column(x =>
                                {
                                    x.Item().Text("MUNICÍPIO / IBGE").Bold().FontSize(5.2f);
                                    x.Item().Text(toma.Endereco?.CodigoMunicipioIbge ?? "-").FontSize(7);
                                });
                                r.RelativeItem(1.0f).Column(x =>
                                {
                                    x.Item().Text("CEP").Bold().FontSize(5.2f);
                                    x.Item().Text(PdfFormatters.FormatarCep(toma.Endereco?.Cep)).FontSize(7);
                                });
                            });
                            sec.Item().PaddingTop(3).Row(r =>
                            {
                                var end = toma.Endereco;
                                var endToma = end is null ? "-" : $"{end.Logradouro}, {end.Numero}, {end.Bairro}";
                                r.RelativeItem(2.7f).Column(x =>
                                {
                                    x.Item().Text("ENDEREÇO").Bold().FontSize(5.2f);
                                    x.Item().Text(endToma).FontSize(7);
                                });
                                r.RelativeItem(2.1f).Column(x =>
                                {
                                    x.Item().Text("E-MAIL").Bold().FontSize(5.2f);
                                    x.Item().Text(toma.Email ?? "-").FontSize(7);
                                });
                            });
                        }
                        else
                        {
                            sec.Item().AlignCenter().Text("TOMADOR DA OPERAÇÃO NÃO IDENTIFICADO NA NFS-E").Bold().FontSize(6.5f);
                        }
                    });

                    col.Item().Border(0.6f).Padding(2).AlignCenter()
                        .Text("INTERMEDIÁRIO DA OPERAÇÃO NÃO IDENTIFICADO NA NFS-E").Bold().FontSize(6.2f);

                    // ---- SERVIÇO PRESTADO ----
                    col.Item().Border(0.6f).Padding(4).Column(sec =>
                    {
                        sec.Item().Row(r =>
                        {
                            r.RelativeItem(1.2f).Text("SERVIÇO PRESTADO").Bold().FontSize(6.5f);
                            r.RelativeItem(1.5f).Column(x =>
                            {
                                x.Item().Text("CÓDIGO DE TRIBUTAÇÃO NACIONAL / MUNICIPAL").Bold().FontSize(5.2f);
                                x.Item().Text($"{servico?.CodigoTributarioNacional ?? "-"} / {servico?.CodigoTributarioMunicipal ?? "-"}").FontSize(7);
                            });
                            r.RelativeItem(1.0f).Column(x =>
                            {
                                x.Item().Text("CÓDIGO DA NBS").Bold().FontSize(5.2f);
                                x.Item().Text(servico?.CodigoNbs ?? "-").FontSize(7);
                            });
                            r.RelativeItem(1.1f).Column(x =>
                            {
                                x.Item().Text("LOCAL DA PRESTAÇÃO / PAÍS").Bold().FontSize(5.2f);
                                x.Item().Text(servico?.CodigoMunicipioPrestacao?.ToString() ?? tenant.CodigoMunicipioIbge ?? "-").FontSize(7);
                            });
                        });
                        sec.Item().PaddingTop(3).Column(x =>
                        {
                            x.Item().Text("DESCRIÇÃO DO SERVIÇO").Bold().FontSize(5.2f);
                            x.Item().Text(servico?.DescricaoServico ?? "-").FontSize(7);
                        });
                    });

                    // ---- TRIBUTAÇÃO MUNICIPAL (ISSQN) ----
                    col.Item().Border(0.6f).Padding(4).Column(sec =>
                    {
                        sec.Item().Row(r =>
                        {
                            r.RelativeItem(1.3f).Text("TRIBUTAÇÃO MUNICIPAL (ISSQN)").Bold().FontSize(6.5f);
                            r.RelativeItem(1.3f).Column(x =>
                            {
                                x.Item().Text("TIPO DE TRIBUTAÇÃO DO ISSQN").Bold().FontSize(5.2f);
                                x.Item().Text(PdfFormatters.RotuloTributacaoIssqn(valores?.TributacaoIssqn)).FontSize(7);
                            });
                            r.RelativeItem(1.4f).Column(x =>
                            {
                                x.Item().Text("MUNICÍPIO / UF / PAÍS DE INCIDÊNCIA").Bold().FontSize(5.2f);
                                x.Item().Text($"{tenant.NomeMunicipio ?? "-"} - {tenant.Uf}").FontSize(7);
                            });
                        });
                        sec.Item().PaddingTop(3).Row(r =>
                        {
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("BC ISSQN").Bold().FontSize(5.2f);
                                x.Item().Text($"R$ {bcIssqn:N2}").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("ALÍQUOTA APLICADA").Bold().FontSize(5.2f);
                                x.Item().Text(valores?.AliquotaIssqn is { } a ? $"{a:N3}%" : "-").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("RETENÇÃO DO ISSQN").Bold().FontSize(5.2f);
                                x.Item().Text(PdfFormatters.RotuloRetencaoIssqn(valores?.RetencaoIssqn)).FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("ISSQN APURADO").Bold().FontSize(5.2f);
                                x.Item().Text($"R$ {vIssqn:N2}").FontSize(7);
                            });
                        });
                    });

                    // ---- TRIBUTAÇÃO FEDERAL (EXCETO CBS) ----
                    col.Item().Border(0.6f).Padding(4).Column(sec =>
                    {
                        sec.Item().Row(r =>
                        {
                            r.RelativeItem(1.3f).Text("TRIBUTAÇÃO FEDERAL (EXCETO CBS)").Bold().FontSize(6.5f);
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("IRRF").Bold().FontSize(5.2f);
                                x.Item().Text($"{(fed?.ValorRetidoIrrf ?? 0):N2}").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("CONTRIB. PREVIDENCIÁRIA - RETIDA").Bold().FontSize(5.2f);
                                x.Item().Text($"{(fed?.ValorRetidoCpp ?? 0):N2}").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("CONTRIBUIÇÕES SOCIAIS – RETIDAS").Bold().FontSize(5.2f);
                                x.Item().Text($"{retSociais:N2}").FontSize(7);
                            });
                        });
                        sec.Item().PaddingTop(3).Row(r =>
                        {
                            r.RelativeItem(1.3f).Text("");
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("PIS - DÉBITO APURAÇÃO PRÓPRIA").Bold().FontSize(5.2f);
                                x.Item().Text(fed?.ValorPis is { } vp ? $"{vp:N2}" : "-").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("COFINS - DÉBITO APURAÇÃO PRÓPRIA").Bold().FontSize(5.2f);
                                x.Item().Text(fed?.ValorCofins is { } vc ? $"{vc:N2}" : "-").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("RETENÇÃO PIS / COFINS").Bold().FontSize(5.2f);
                                x.Item().Text(PdfFormatters.RotuloTipoRetencaoPisCofins(fed?.TipoRetencaoPisCofins)).FontSize(7);
                            });
                        });
                    });

                    // ---- TRIBUTAÇÃO IBS / CBS (DANFSe v2.0) ----
                    col.Item().Border(0.6f).Padding(4).Column(sec =>
                    {
                        sec.Item().Row(r =>
                        {
                            r.RelativeItem(1.3f).Text("TRIBUTAÇÃO IBS / CBS").Bold().FontSize(6.5f);
                            r.RelativeItem(1.2f).Column(x =>
                            {
                                x.Item().Text("CST / CCLASSTRIB").Bold().FontSize(5.2f);
                                x.Item().Text(ibsCbs is null ? "-" : $"{ibsCbs.GibbsCbs.Cst} / {ibsCbs.GibbsCbs.CClassTrib}").FontSize(7);
                            });
                            r.RelativeItem(2.3f).Column(x =>
                            {
                                x.Item().Text("INDICADOR DE OPERAÇÃO / MUNICÍPIO DE INCIDÊNCIA").Bold().FontSize(5.2f);
                                x.Item().Text(ibsCbs is null
                                    ? "-"
                                    : $"{ibsCbs.CodigoIndicadorOperacao} / {tenant.CodigoMunicipioIbge ?? "-"} / {tenant.NomeMunicipio ?? "-"} / {tenant.Uf}")
                                    .FontSize(7);
                            });
                        });
                        sec.Item().PaddingTop(3).Row(r =>
                        {
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("CRÉDITO PRESUMIDO").Bold().FontSize(5.2f);
                                x.Item().Text(ibsCbs?.GibbsCbs.CodigoCreditoPresumido ?? "-").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("IND. CONSUMIDOR FINAL").Bold().FontSize(5.2f);
                                x.Item().Text(ibsCbs is null ? "-" : (ibsCbs.IndicadorFinal ?? 1) == 1 ? "1 - Sim" : "0 - Não").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("IND. DESTINATÁRIO").Bold().FontSize(5.2f);
                                x.Item().Text(ibsCbs is null ? "-" : (ibsCbs.IndicadorDestinatario ?? 0).ToString()).FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("BASE DE CÁLCULO").Bold().FontSize(5.2f);
                                x.Item().Text($"R$ {bcIssqn:N2}").FontSize(7);
                            });
                        });
                    });

                    // ---- VALOR ----
                    col.Item().Border(0.6f).Padding(4).Column(sec =>
                    {
                        sec.Item().Row(r =>
                        {
                            r.RelativeItem(1.0f).Text("VALOR").Bold().FontSize(6.5f);
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("VALOR DA OPERAÇÃO / SERVIÇO").Bold().FontSize(5.2f);
                                x.Item().Text($"R$ {vServ:N2}").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("DESCONTO INCONDICIONADO").Bold().FontSize(5.2f);
                                x.Item().Text(vDescIncond > 0 ? $"R$ {vDescIncond:N2}" : "-").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("VALOR RECEBIDO").Bold().FontSize(5.2f);
                                x.Item().Text($"R$ {(valores?.ValorRecebido ?? vLiquido):N2}").FontSize(7);
                            });
                        });
                        sec.Item().PaddingTop(3).Row(r =>
                        {
                            r.RelativeItem(1.0f).Column(x =>
                            {
                                x.Item().Text("TOTAL DAS RETENÇÕES (ISSQN / FEDERAIS)").Bold().FontSize(5.2f);
                                x.Item().Text($"{totalRetencoes:N2}").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("VALOR LÍQUIDO DA NFS-E").Bold().FontSize(5.2f);
                                x.Item().Text($"{vLiquido:N2}").Bold().FontSize(7.5f);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("PROTOCOLO").Bold().FontSize(5.2f);
                                x.Item().Text(doc.ProtocoloAutorizacao ?? "-").FontSize(7);
                            });
                            r.RelativeItem().Column(x =>
                            {
                                x.Item().Text("AMBIENTE").Bold().FontSize(5.2f);
                                x.Item().Text(homologacao ? "Homologação" : "Produção").FontSize(7);
                            });
                        });
                    });

                    // ---- INFORMAÇÕES COMPLEMENTARES ----
                    col.Item().Border(0.6f).Padding(4).Column(x =>
                    {
                        x.Item().Text("INFORMAÇÕES COMPLEMENTARES").Bold().FontSize(5.5f);
                        if (!string.IsNullOrWhiteSpace(req?.InformacoesComplementares))
                            x.Item().PaddingTop(2).Text(req.InformacoesComplementares).FontSize(7);

                        if (subst is not null)
                        {
                            x.Item().PaddingTop(2).Text($"Substituição (motivo {subst.CMotivo}): {subst.XMotivo ?? "-"}").FontSize(7);
                        }

                        var tot = valores?.TotalTributos;
                        var tribTexto = tot is null
                            ? "Federais: -; Estaduais: -; Municipais: -;"
                            : $"Federais: {(tot.Federal ?? 0):N2}; Estaduais: {(tot.Estadual ?? 0):N2}; Municipais: {(tot.Municipal ?? 0):N2};";
                        x.Item().PaddingTop(2).Text($"Totais aproximados dos Tributos cfe. Lei nº 12.741/2012: {tribTexto}").FontSize(6.5f);

                        if (!string.IsNullOrEmpty(doc.MotivoStatus))
                            x.Item().PaddingTop(1).Text(doc.MotivoStatus).FontSize(6.5f);
                    });
                });

                // ---- Canhoto inferior (padrão DANFSe v2.0) ----
                page.Footer().Column(col =>
                {
                    col.Item().PaddingBottom(4).LineHorizontal(0.5f).LineDashPattern([3f, 3f]);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(2.0f);
                            c.RelativeColumn(2.8f);
                        });
                        t.Cell().Border(0.6f).Padding(3).Column(x =>
                        {
                            x.Item().Text("DATA CIENTIFICAÇÃO:").Bold().FontSize(5.2f);
                            x.Item().PaddingTop(6).Text(" ").FontSize(6);
                        });
                        t.Cell().Border(0.6f).Padding(3).Column(x =>
                        {
                            x.Item().Text("IDENTIFICAÇÃO E ASSINATURA").Bold().FontSize(5.2f);
                            x.Item().PaddingTop(6).Text(" ").FontSize(6);
                        });
                        t.Cell().Border(0.6f).Padding(3).Column(x =>
                        {
                            x.Item().Text("Nº NFSE / CHAVE NFSE").Bold().FontSize(5.2f);
                            x.Item().PaddingTop(2).Text(string.IsNullOrEmpty(chaveLimpa) ? (doc.Numero ?? 0).ToString() : chaveLimpa).FontSize(6.2f);
                        });
                    });
                });
            });
        });

        return document;
    }
}
