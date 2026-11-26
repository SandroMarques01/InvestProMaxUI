using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using InvestProMax.Domain.Enums;

namespace InvestProMax.Application.Configuracao;

public static class HashDeLinhaImportada
{
    private static readonly CultureInfo CulturaPtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Hash SHA-256 (hex, 64 caracteres) dos valores brutos de uma linha do extrato B3, usado
    /// como chave de deduplicação (regra 5) — ver observação em Transacao.OrigemImportacaoHash
    /// sobre por que não dá para usar Quantidade/ValorUnitario da Transacao já criada.
    /// Usa explicitamente a cultura pt-BR para garantir o mesmo hash entre Windows e Linux/Docker.
    /// </summary>
    public static string CalcularParaLinhaB3(LinhaExtratoB3 linha)
    {
        var texto = string.Join('|',
            linha.EntradaSaida.Trim(),
            linha.Data.ToString("O"),
            linha.Movimentacao.Trim(),
            linha.Produto.Trim(),
            linha.Quantidade.ToString("G29", CulturaPtBr),
            linha.PrecoUnitario?.ToString("G29", CulturaPtBr) ?? "",
            linha.ValorOperacao.ToString("G29", CulturaPtBr));

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(texto));
        return Convert.ToHexString(bytes);
    }

    /// <summary>
    /// Chave canônica de dividendo para cruzar deduplicação entre a planilha de Proventos a Receber
    /// e o extrato de Movimentação da B3 (onde razão social, caixa do evento e preço unitário variam).
    /// </summary>
    public static string CalcularChaveCanonicaDividendo(
        string codigoPapel,
        DateOnly data,
        TipoDividendo tipoDividendo,
        decimal quantidade,
        decimal valorRecebido)
    {
        var codigoNormalizado = InferenciaPapel.NormalizarCodigo(codigoPapel).ToUpperInvariant();
        var qtdNormalizada = Math.Round(quantidade, 6, MidpointRounding.AwayFromZero).ToString("0.######", CulturaPtBr);
        var valorNormalizado = Math.Round(valorRecebido, 6, MidpointRounding.AwayFromZero).ToString("0.######", CulturaPtBr);

        var texto = string.Join('|',
            "DIV",
            codigoNormalizado,
            data.ToString("O"),
            ((int)tipoDividendo).ToString(CultureInfo.InvariantCulture),
            qtdNormalizada,
            valorNormalizado);

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(texto));
        return Convert.ToHexString(bytes);
    }
}
