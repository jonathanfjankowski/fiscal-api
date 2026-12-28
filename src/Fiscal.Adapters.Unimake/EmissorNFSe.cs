using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Fiscal.Core.Contracts;
using Fiscal.Core.Entities;
using Fiscal.Core.Enums;
using Fiscal.Core.Exceptions;
using Fiscal.Core.Interfaces;
using Microsoft.Extensions.Logging;
using Unimake.Business.DFe.Servicos;
using NACIONAL = Unimake.Business.DFe.Xml.NFSe.NACIONAL;
using NACIONALConsulta = Unimake.Business.DFe.Xml.NFSe.NACIONAL.Consulta;
using GerarNfseNacional = Unimake.Business.DFe.Servicos.NFSe.GerarNfse;
using ConsultarDpsNacional = Unimake.Business.DFe.Servicos.NFSe.ConsultarNfsePorRps;
using ConsultarNfseNacional = Unimake.Business.DFe.Servicos.NFSe.ConsultarNfse;

namespace Fiscal.Adapters.Unimake;

/// <summary>
/// Adapter real de NFS-e (padrão Nacional — DPS, layout 1.01) via Unimake.DFe.
/// A autorização é SÍNCRONA: DPS assinado → webservice "GerarNfse" (REST,
/// dpsXmlGZipB64) → NFSe autorizada ou lista de erros (Temp.Erros).
/// Sem recibo/lote — retry reenvia o mesmo DPS (Id determinístico: série +
/// número reservados são únicos por tenant).
/// Emissões pela rota legada (EmissaoRequest) só funcionam em sandbox — aqui
/// elas falham alto para não gravar documento com chave/protocolo fake.
/// </summary>
public class EmissorNFSe : IEmissorFiscal
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
    private readonly Microsoft.Extensions.Logging.ILogger<EmissorNFSe> _logger;

    public EmissorNFSe(Microsoft.Extensions.Logging.ILogger<EmissorNFSe> logger)
    {
        _logger = logger;
    }

    public Task<ResultadoEmissao> EmitirAsync(
        DocumentoFiscal documento,
        Tenant tenant,
        X509Certificate2 certificado,
        Ambiente ambiente,
        CancellationToken cancellationToken)
    {
        NfseDpsRequest request;
        MapperDps.InfoSubstituicao? substituicao;
        try
        {
            request = MapperDps.LerRequest(documento.PayloadEntrada);
            substituicao = MapperDps.LerSubstituicao(documento.PayloadEntrada);
        }
        catch (JsonException ex)
        {
            throw new ErroNaoRecuperavelException("PayloadEntrada não pôde ser deserializado como NfseDpsRequest: " + ex.Message, ex);
        }

        if (certificado is null)
            throw new ErroNaoRecuperavelException(
                "Emissão real de NFS-e exige certificado digital A1 ativo para o tenant.");

        var dps = MapperDps.Criar(documento, tenant, request, ambiente, substituicao);
        var xmlGerado = dps.GerarXML().OuterXml;

        var config = new Configuracao
        {
            TipoDFe = TipoDFe.NFSe,
            PadraoNFSe = PadraoNFSe.NACIONAL,
            Servico = Servico.NFSeGerarNfse,
            TipoAmbiente = ambiente == Ambiente.Producao ? TipoAmbiente.Producao : TipoAmbiente.Homologacao,
            SchemaVersao = "1.01",
            CertificadoDigital = certificado,
            // 1001058 = convenção da Unimake para o padrão Nacional (ADN) — sem
            // este código o Configuracoes.Load() sai sem definir a RequestURI e
            // o serviço estoura ArgumentNullException em Regex.Matches(null).
            CodigoMunicipio = 1001058,
        };

        try
        {
            using var servico = new GerarNfseNacional(dps.GerarXML(), config);
            RetornoUnimake.Executar(servico);

            var xmlAssinado = servico.ConteudoXMLAssinado?.OuterXml;
            var xmlRetorno = servico.RetornoWSString;

            // Autorizada síncrona: retorno com o objeto NFSe (chave de 50, "NFS...").
            if (servico.Result?.InfNFSe is { } inf)
            {
                return Task.FromResult(new ResultadoEmissao(
                    ResultadoEmissaoStatus.Autorizada,
                    ChaveAcesso: inf.Id,
                    ProtocoloAutorizacao: null,
                    XmlAssinado: xmlAssinado, XmlRetornoSefaz: xmlRetorno,
                    Motivo: null,
                    XmlGerado: xmlGerado));
            }

            // Rejeição: retorno Temp com a lista de erros (código + descrição).
            var temp = servico.ResultErro;
            if (temp is not null)
            {
                var motivos = new List<string>();
                if (temp.Erro is not null) motivos.Add($"{temp.Erro.Codigo}: {temp.Erro.Descricao}".Trim(' ', ':'));
                if (temp.Erros is not null) motivos.Add($"{temp.Erros.Codigo}: {temp.Erros.Descricao}".Trim(' ', ':'));
                motivos.RemoveAll(string.IsNullOrWhiteSpace);

                // Resposta genérica do ADN (código 0 / "sem detalhes"): anexa um
                // trecho do corpo bruto — normalmente credenciamento/autenticação.
                var motivo = motivos.Count > 0
                    ? "Rejeição SEFAZ Nacional: " + string.Join(" | ", motivos)
                    : "Rejeição SEFAZ Nacional sem detalhes.";
                if (motivos.Any(m => m.StartsWith("0:") || m.Contains("sem detalhes", StringComparison.OrdinalIgnoreCase)))
                {
                    var bruto = xmlRetorno?.Trim() ?? "";
                    if (bruto.Length > 300) bruto = bruto[..300] + "…";
                    if (bruto.Length > 0) motivo += $" [corpo bruto: {bruto}]";
                }

                return Task.FromResult(new ResultadoEmissao(
                    ResultadoEmissaoStatus.Rejeitada,
                    ChaveAcesso: temp.ChaveAcesso,
                    ProtocoloAutorizacao: null,
                    XmlAssinado: xmlAssinado, XmlRetornoSefaz: xmlRetorno,
                    Motivo: motivo,
                    XmlGerado: xmlGerado));
            }

            return Task.FromResult(new ResultadoEmissao(
                ResultadoEmissaoStatus.ErroTransmissao,
                ChaveAcesso: null, ProtocoloAutorizacao: null,
                XmlAssinado: null, XmlRetornoSefaz: xmlRetorno,
                Motivo: "Retorno da SEFAZ Nacional sem NFSe nem lista de erros.",
                XmlGerado: xmlGerado));
        }
        catch (ErroNaoRecuperavelException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Em erro ambíguo de rede/timeout, consulta a DPS no ADN antes de
            // retransmitir — evita duplicidade caso a NFS-e já tenha sido autorizada.
            var recuperada = TentarRecuperarPorDps(dps.InfDPS?.Id, certificado, ambiente, xmlGerado);
            if (recuperada is not null)
                return Task.FromResult(recuperada);

            // Erro de transmissão (rede/SEFAZ fora): o retry reenvia o mesmo DPS.
            _logger.LogError(ex, "Erro de transmissão na NFS-e {Id}.", documento.Id);
            return Task.FromResult(new ResultadoEmissao(
                ResultadoEmissaoStatus.ErroTransmissao,
                ChaveAcesso: null, ProtocoloAutorizacao: null,
                XmlAssinado: null, XmlRetornoSefaz: null,
                Motivo: $"Erro de transmissão: {ex.GetType().Name}: {ex.Message}",
                XmlGerado: xmlGerado));
        }
    }

    private ResultadoEmissao? TentarRecuperarPorDps(
        string? idDps, X509Certificate2 certificado, Ambiente ambiente, string xmlGerado)
    {
        if (string.IsNullOrWhiteSpace(idDps)) return null;
        try
        {
            var tipoAmb = ambiente == Ambiente.Producao ? TipoAmbiente.Producao : TipoAmbiente.Homologacao;
            var consDps = new NACIONALConsulta.DPS
            {
                Versao = "1.01",
                InfDPS = new NACIONALConsulta.InfDPS { Id = idDps },
            };
            var cfgDps = new Configuracao
            {
                TipoDFe = TipoDFe.NFSe,
                PadraoNFSe = PadraoNFSe.NACIONAL,
                Servico = Servico.NFSeConsultarNfsePorRps,
                TipoAmbiente = tipoAmb,
                SchemaVersao = "1.01",
                CertificadoDigital = certificado,
                CodigoMunicipio = 1001058,
            };

            using var srvDps = new ConsultarDpsNacional(consDps.GerarXML(), cfgDps);
            RetornoUnimake.Executar(srvDps);

            var chave = srvDps.Result?.ChaveAcesso;
            if (string.IsNullOrWhiteSpace(chave)) return null;

            // Consulta o XML completo da NFS-e pela chave recuperada.
            var consNfse = new NACIONALConsulta.NFSe
            {
                Versao = "1.01",
                InfNFSe = new NACIONALConsulta.InfNFSe { Id = chave },
            };
            var cfgNfse = new Configuracao
            {
                TipoDFe = TipoDFe.NFSe,
                PadraoNFSe = PadraoNFSe.NACIONAL,
                Servico = Servico.NFSeConsultarNfse,
                TipoAmbiente = tipoAmb,
                SchemaVersao = "1.01",
                CertificadoDigital = certificado,
                CodigoMunicipio = 1001058,
            };

            using var srvNfse = new ConsultarNfseNacional(consNfse.GerarXML(), cfgNfse);
            RetornoUnimake.Executar(srvNfse);

            var chaveFinal = srvNfse.Result?.InfNFSe?.Id ?? chave;
            _logger.LogInformation("NFS-e recuperada via consulta DPS ({IdDps}) → chave {Chave}.", idDps, chaveFinal);
            return new ResultadoEmissao(
                ResultadoEmissaoStatus.Autorizada,
                ChaveAcesso: chaveFinal,
                ProtocoloAutorizacao: null,
                XmlAssinado: null,
                XmlRetornoSefaz: srvNfse.RetornoWSString,
                Motivo: null,
                XmlGerado: xmlGerado);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Consulta de recuperação por DPS ({IdDps}) não encontrou NFS-e autorizada.", idDps);
            return null;
        }
    }
}
