using System.Text.Json;
using Fiscal.Core.Contracts;

namespace Fiscal.Pdf;

/// <summary>
/// Helpers de deserialização, agregação de tributos e formatação compartilhados
/// pelos documentos DANFE, DANFCe e DANFSe.
/// </summary>
public static class PdfFormatters
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    internal static EmissaoRequest? TryDeserialize(string payload)
    {
        try
        {
            return JsonSerializer.Deserialize<EmissaoRequest>(payload, JsonOpts);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Lê o NfseDpsRequest do payload — direto ou embrulhado em
    /// NfseDpsSubstituicaoRequest (detecta cMotivo), mesma regra do
    /// MapperDps.LerRequest. Retorna null se não for um DPS.</summary>
    internal static NfseDpsRequest? TryDeserializeDps(string payload)
    {
        try
        {
            using var json = JsonDocument.Parse(payload);
            var root = json.RootElement.Clone();
            if (root.TryGetProperty("cMotivo", out _))
                return root.Deserialize<NfseDpsSubstituicaoRequest>(JsonOpts)?.Dps;
            return root.Deserialize<NfseDpsRequest>(JsonOpts);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Formata chave de acesso em grupos de 4 dígitos; seguro para chaves ≠ 44 chars.</summary>
    public static string FormatarChave(string? chave) =>
        string.IsNullOrWhiteSpace(chave) ? "-" : string.Join(" ", Chunk(chave.Trim(), 4));

    public static string FormatarCnpj(string cnpj) =>
        cnpj.Length == 14 ? $"{cnpj[..2]}.{cnpj.Substring(2, 3)}.{cnpj.Substring(5, 3)}/{cnpj.Substring(8, 4)}-{cnpj[12..]}" : cnpj;

    public static string FormatarCnpjCpf(string valor) => valor.Length switch
    {
        14 => $"{valor[..2]}.{valor.Substring(2, 3)}.{valor.Substring(5, 3)}/{valor.Substring(8, 4)}-{valor[12..]}",
        11 => $"{valor[..3]}.{valor.Substring(3, 3)}.{valor.Substring(6, 3)}-{valor[9..]}",
        _ => valor,
    };

    public static string FormatarCep(string? cep) =>
        string.IsNullOrEmpty(cep) ? "-" : cep.Length == 8 ? $"{cep[..5]}-{cep[5..]}" : cep;

    internal static IEnumerable<string> Chunk(string valor, int tamanho)
    {
        for (var i = 0; i < valor.Length; i += tamanho)
            yield return valor.Substring(i, Math.Min(tamanho, valor.Length - i));
    }

    public static decimal SomaBaseIcms(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Icms?.BaseCalculo ?? 0) ?? 0;

    public static decimal SomaIcms(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Icms?.Valor ?? 0) ?? 0;

    public static decimal SomaBcSt(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Icms?.St?.BaseCalculoSt ?? 0) ?? 0;

    public static decimal SomaSt(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Icms?.St?.ValorSt ?? 0) ?? 0;

    public static decimal SomaIpi(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Ipi?.Valor ?? 0) ?? 0;

    public static decimal SomaIi(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Ii?.ValorIi ?? 0) ?? 0;

    public static decimal SomaPis(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Pis?.Valor ?? 0) ?? 0;

    public static decimal SomaCofins(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Cofins?.Valor ?? 0) ?? 0;

    public static decimal SomaFcp(EmissaoRequest? req) =>
        req?.Itens.Sum(i => (i.Impostos?.Icms?.ValorFcp ?? 0) + (i.Impostos?.Icms?.St?.ValorFcpSt ?? 0)) ?? 0;

    public static decimal SomaDesonerado(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Icms?.ValorDesonerado ?? 0) ?? 0;

    public static decimal SomaIbsEstadual(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.IbsCbs?.ValorIbsEstadual ?? 0) ?? 0;

    public static decimal SomaIbsMunicipal(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.IbsCbs?.ValorIbsMunicipal ?? 0) ?? 0;

    public static decimal SomaIbsTotal(EmissaoRequest? req) =>
        req?.Totais.ValorIbs ?? (SomaIbsEstadual(req) + SomaIbsMunicipal(req));

    public static decimal SomaCbs(EmissaoRequest? req) =>
        req?.Totais.ValorCbs ?? (req?.Itens.Sum(i => i.Impostos?.IbsCbs?.ValorCbs ?? 0) ?? 0);

    public static decimal SomaIs(EmissaoRequest? req) =>
        req?.Totais.ValorIs ?? (req?.Itens.Sum(i => i.Impostos?.Is?.Valor ?? 0) ?? 0);

    public static decimal SomaFcpRetidoSt(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Icms?.St?.ValorFcpStRetido ?? 0) ?? 0;

    public static decimal SomaDifalDestino(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Icms?.Difal?.ValorIcmsDestino ?? 0) ?? 0;

    public static decimal SomaFcpDestino(EmissaoRequest? req) =>
        req?.Itens.Sum(i => i.Impostos?.Icms?.Difal?.ValorFcpDestino ?? 0) ?? 0;

    internal static string RotuloCrtDanfe(short regime) => regime switch
    {
        1 => "1 - SIMPLES NACIONAL",
        2 => "2 - SIMPLES NACIONAL (EXCESSO SUBLIMITE)",
        3 => "3 - REGIME NORMAL",
        4 => "4 - MEI",
        _ => regime.ToString(),
    };

    internal static string RotuloTipoRegimeIbsCbs(short? tipo) => tipo switch
    {
        1 => "1 - SIMPLES COM OPÇÃO PELO REGIME REGULAR",
        2 => "2 - REGIME NORMAL (OPÇÃO PENDENTE SIMPLES S/ REGULAR)",
        3 => "3 - SIMPLES EXCESSO SUBLIMITE (OPÇÃO PENDENTE)",
        4 => "4 - REGIME NORMAL (OPÇÃO PENDENTE SIMPLES C/ REGULAR)",
        _ => "-",
    };

    internal static string RotuloTipoEmissorDps(int? tpEmit) => tpEmit switch
    {
        1 => "1 - Prestador",
        2 => "2 - Tomador",
        3 => "3 - Intermediário",
        _ => "1 - Prestador",
    };

    internal static string RotuloTipoRetencaoPisCofins(int? tipo) => tipo switch
    {
        1 => "1 - Retido",
        2 => "2 - Não retido",
        3 => "3 - Retido parcial",
        _ => tipo?.ToString() ?? "-",
    };

    internal static IEnumerable<string> CabecalhoItens()
    {
        yield return "CÓDIGO PRODUTO";
        yield return "DESCRIÇÃO DO PRODUTO / SERVIÇO";
        yield return "NCM/SH";
        yield return "O/CST";
        yield return "CFOP";
        yield return "UN";
        yield return "QUANT.";
        yield return "V. UNIT.";
        yield return "V. TOTAL";
        yield return "B.CÁLC. ICMS";
        yield return "V. ICMS";
        yield return "V. IPI";
        yield return "ALÍQ.\nICMS";
        yield return "ALÍQ.\nIPI";
    }

    internal static IEnumerable<string> ValoresItem(int _, ItemDto item)
    {
        var icms = item.Impostos?.Icms;
        var ipi = item.Impostos?.Ipi;
        var orig = icms?.Origem ?? 0;
        var cst = icms?.Cst ?? icms?.Csosn ?? "-";
        var origCst = cst == "-" ? "-" : $"{orig}/{cst}";

        yield return item.Codigo;
        yield return item.Descricao;
        yield return item.Ncm ?? "-";
        yield return origCst;
        yield return item.Cfop ?? "-";
        yield return item.Unidade ?? "UN";
        yield return item.Quantidade.ToString("N3");
        yield return item.ValorUnitario.ToString("N2");
        yield return item.ValorTotal.ToString("N2");
        yield return (icms?.BaseCalculo ?? 0).ToString("N2");
        yield return (icms?.Valor ?? 0).ToString("N2");
        yield return (ipi?.Valor ?? 0).ToString("N2");
        yield return icms?.Aliquota is { } aIcms ? $"{aIcms:N2}" : "0,00";
        yield return ipi?.Aliquota is { } aIpi ? $"{aIpi:N2}" : "0,00";
    }

    /// <summary>Formata número da NF-e no padrão MOC (000.000.000).</summary>
    internal static string FormatarNumeroNfe(long? numero) =>
        (numero ?? 0).ToString("000000000") is var s && s.Length == 9
            ? $"{s[..3]}.{s.Substring(3, 3)}.{s.Substring(6, 3)}"
            : (numero ?? 0).ToString();

    /// <summary>Descrição oficial da modalidade do frete (modFrete) para DANFE.</summary>
    internal static string NomeModalidadeFrete(string? modFrete, decimal? valorFrete)
    {
        var cod = modFrete ?? (valorFrete is > 0 ? "0" : "9");
        return cod switch
        {
            "0" => "0 - Emitente (CIF)",
            "1" => "1 - Destinatário (FOB)",
            "2" => "2 - Terceiros",
            "3" => "3 - Próprio Remetente",
            "4" => "4 - Próprio Destinatário",
            "9" => "9 - Sem Frete",
            _ => cod,
        };
    }

    /// <summary>Lê NfseDpsSubstituicaoRequest quando o payload é uma substituição.</summary>
    internal static NfseDpsSubstituicaoRequest? TryDeserializeDpsSubstituicao(string payload)
    {
        try
        {
            using var json = JsonDocument.Parse(payload);
            if (json.RootElement.TryGetProperty("cMotivo", out _))
                return json.RootElement.Deserialize<NfseDpsSubstituicaoRequest>(JsonOpts);
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string RotuloTributacaoIssqn(int? tipo) => tipo switch
    {
        1 => "1 - Tributável no município",
        2 => "2 - Imunidade",
        3 => "3 - Exportação",
        4 => "4 - Não incidência",
        _ => tipo?.ToString() ?? "-",
    };

    internal static string RotuloRetencaoIssqn(int? tipo) => tipo switch
    {
        1 => "1 - Não retido",
        2 => "2 - Retido pelo tomador",
        3 => "3 - Retido pelo intermediário",
        _ => tipo?.ToString() ?? "-",
    };

    internal static string RotuloRegimeTributario(short regime) => regime switch
    {
        1 => "Simples Nacional",
        2 => "Simples Nacional (Excesso Sublimite)",
        3 => "Regime Normal",
        4 => "MEI",
        _ => "-",
    };

    /// <summary>tPag (tabela SEFAZ) → nome amigável no cupom e DANFE.</summary>
    internal static string NomeFormaPagamento(string codigo) => codigo switch
    {
        "01" => "Dinheiro",
        "02" => "Cheque",
        "03" => "Cartão de crédito",
        "04" => "Cartão de débito",
        "05" => "Crédito loja",
        "10" => "Vale alimentação",
        "11" => "Vale refeição",
        "12" => "Vale presente",
        "13" => "Vale combustível",
        "14" => "Duplicata mercantil",
        "15" => "Boleto bancário",
        "16" => "Depósito bancário",
        "17" => "PIX",
        "18" => "Transferência / carteira digital",
        "19" => "Fidelidade / Cashback",
        "20" => "Pagamento instantâneo (outro)",
        "21" => "Pagamento posterior",
        "22" => "Crédito em loja",
        "90" => "Sem pagamento",
        _ => $"Forma {codigo}",
    };

    internal static IEnumerable<(string Titulo, string Valor)> ValoresNfse(NfseValoresDto? valores)
    {
        yield return ("VALOR DOS SERVIÇOS", (valores?.ValorServicos ?? 0).ToString("N2"));
        yield return ("DESCONTO INCONDICIONADO", (valores?.DescontoIncondicionado ?? 0).ToString("N2"));
        yield return ("VALOR RECEBIDO", valores?.ValorRecebido?.ToString("N2") ?? "-");
        yield return ("ALÍQUOTA ISSQN", valores?.AliquotaIssqn is { } aliq ? $"{aliq:N2}%" : "-");
        yield return ("TRIBUTAÇÃO ISSQN", RotuloTributacaoIssqn(valores?.TributacaoIssqn));
        yield return ("RETENÇÃO ISSQN", RotuloRetencaoIssqn(valores?.RetencaoIssqn));
        var fed = valores?.TributacaoFederal;
        yield return ("PIS / COFINS", fed is null ? "-" : $"{fed.ValorPis ?? 0:N2} / {fed.ValorCofins ?? 0:N2}");
        yield return ("RETENÇÕES FEDERAIS (IRRF / CSLL / CPP)",
            fed is null ? "-" : $"{fed.ValorRetidoIrrf ?? 0:N2} / {fed.ValorRetidoCsll ?? 0:N2} / {fed.ValorRetidoCpp ?? 0:N2}");
        var tot = valores?.TotalTributos;
        yield return ("TOTAL TRIBUTOS (FED / EST / MUN)",
            tot is null ? "-" : $"{tot.Federal ?? 0:N2} / {tot.Estadual ?? 0:N2} / {tot.Municipal ?? 0:N2}");
    }
}
