using System.Globalization;
using ClosedXML.Excel;
using InvestProMax.Application.Configuracao;

namespace InvestProMax.Infrastructure.Excel;

/// <summary>
/// Lê o extrato de movimentação da B3 (regra 5). Espera os cabeçalhos do relatório real
/// exportado pela Área do Investidor: Entrada/Saída, Data, Movimentação, Produto, Quantidade,
/// Preço unitário, Valor da Operação (a coluna Instituição, se presente, é ignorada). A busca
/// de coluna é por nome de cabeçalho, não por posição, então a ordem das colunas não importa.
/// </summary>
public class ClosedXmlExtratoB3Reader : IExtratoB3Reader
{
    private static readonly CultureInfo CulturaPtBr = CultureInfo.GetCultureInfo("pt-BR");

    public IReadOnlyList<LinhaExtratoB3> Ler(Stream planilha)
    {
        using var workbook = new XLWorkbook(planilha);
        var ws = workbook.Worksheet(1);
        var colunas = LeitorDePlanilha.MapearCabecalhos(ws.Row(1));

        if (colunas.ContainsKey("Previsão de pagamento")
            || (colunas.ContainsKey("Tipo de Evento") && !colunas.ContainsKey("Entrada/Saída")))
        {
            return LerProventosAReceber(ws, colunas);
        }

        return LerExtratoMovimentacao(ws, colunas);
    }

    private static IReadOnlyList<LinhaExtratoB3> LerExtratoMovimentacao(IXLWorksheet ws, Dictionary<string, int> colunas)
    {
        var colEntradaSaida = LeitorDePlanilha.ColunaObrigatoria(colunas, "Entrada/Saída");
        var colData = LeitorDePlanilha.ColunaObrigatoria(colunas, "Data");
        var colMovimentacao = LeitorDePlanilha.ColunaObrigatoria(colunas, "Movimentação");
        var colProduto = LeitorDePlanilha.ColunaObrigatoria(colunas, "Produto");
        var colQuantidade = LeitorDePlanilha.ColunaObrigatoria(colunas, "Quantidade");
        var colPrecoUnitario = LeitorDePlanilha.ColunaOpcional(colunas, "Preço unitário");
        var colValorOperacao = LeitorDePlanilha.ColunaObrigatoria(colunas, "Valor da Operação");

        var linhas = new List<LinhaExtratoB3>();
        var ultimaLinha = ws.LastRowUsed()?.RowNumber() ?? 1;

        for (var linha = 2; linha <= ultimaLinha; linha++)
        {
            var row = ws.Row(linha);
            if (row.IsEmpty())
            {
                continue;
            }

            var quantidade = LeitorDePlanilha.LerDecimalOpcional(row.Cell(colQuantidade), CulturaPtBr) ?? 0m;
            var precoUnitario = colPrecoUnitario is null ? null : LeitorDePlanilha.LerDecimalOpcional(row.Cell(colPrecoUnitario.Value), CulturaPtBr);
            var valorOperacao = LeitorDePlanilha.LerDecimalOpcional(row.Cell(colValorOperacao), CulturaPtBr) ?? 0m;

            linhas.Add(new LinhaExtratoB3(
                EntradaSaida: row.Cell(colEntradaSaida).GetString().Trim(),
                Data: LeitorDePlanilha.LerData(row.Cell(colData), CulturaPtBr),
                Movimentacao: row.Cell(colMovimentacao).GetString().Trim(),
                Produto: row.Cell(colProduto).GetString().Trim(),
                Quantidade: quantidade,
                PrecoUnitario: precoUnitario,
                ValorOperacao: valorOperacao));
        }

        return linhas;
    }

    private static IReadOnlyList<LinhaExtratoB3> LerProventosAReceber(IXLWorksheet ws, Dictionary<string, int> colunas)
    {
        var colProduto = LeitorDePlanilha.ColunaObrigatoria(colunas, "Produto");
        var colTipo = LeitorDePlanilha.ColunaOpcional(colunas, "Tipo");
        var colTipoEvento = LeitorDePlanilha.ColunaObrigatoria(colunas, "Tipo de Evento");
        var colPrevisaoPagamento = LeitorDePlanilha.ColunaObrigatoria(colunas, "Previsão de pagamento");
        var colQuantidade = LeitorDePlanilha.ColunaObrigatoria(colunas, "Quantidade");
        var colPrecoUnitario = LeitorDePlanilha.ColunaOpcional(colunas, "Preço unitário");
        var colValorLiquido = LeitorDePlanilha.ColunaObrigatoria(colunas, "Valor líquido");

        var linhas = new List<LinhaExtratoB3>();
        var ultimaLinha = ws.LastRowUsed()?.RowNumber() ?? 1;

        for (var linha = 2; linha <= ultimaLinha; linha++)
        {
            var row = ws.Row(linha);
            if (row.IsEmpty())
            {
                continue;
            }

            var produto = row.Cell(colProduto).GetString().Trim();
            if (string.IsNullOrWhiteSpace(produto))
            {
                continue;
            }

            var tipoEvento = row.Cell(colTipoEvento).GetString().Trim();
            var tipoAtivo = colTipo is null ? null : row.Cell(colTipo.Value).GetString().Trim();
            var quantidade = LeitorDePlanilha.LerDecimalOpcional(row.Cell(colQuantidade), CulturaPtBr) ?? 0m;
            var precoUnitario = colPrecoUnitario is null ? null : LeitorDePlanilha.LerDecimalOpcional(row.Cell(colPrecoUnitario.Value), CulturaPtBr);
            var valorLiquido = LeitorDePlanilha.LerDecimalOpcional(row.Cell(colValorLiquido), CulturaPtBr) ?? 0m;

            if (!LeitorDePlanilha.TentarLerData(row.Cell(colPrevisaoPagamento), CulturaPtBr, out var data))
            {
                data = DateOnly.MinValue;
                tipoEvento = "Sem Previsão de Pagamento";
            }

            linhas.Add(new LinhaExtratoB3(
                EntradaSaida: "Credito",
                Data: data,
                Movimentacao: tipoEvento,
                Produto: produto,
                Quantidade: quantidade,
                PrecoUnitario: precoUnitario,
                ValorOperacao: valorLiquido,
                OrigemProventosAReceber: true,
                TipoAtivoPlanilha: string.IsNullOrWhiteSpace(tipoAtivo) ? null : tipoAtivo));
        }

        return linhas;
    }
}
