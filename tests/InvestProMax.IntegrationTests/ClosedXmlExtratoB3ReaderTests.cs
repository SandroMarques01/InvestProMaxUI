using FluentAssertions;
using InvestProMax.Infrastructure.Excel;
using Xunit;

namespace InvestProMax.IntegrationTests;

public class ClosedXmlExtratoB3ReaderTests
{
    [Fact]
    public void Ler_PlanilhaComTracosEHifens_ConverteCorretamente()
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var ws = workbook.AddWorksheet("Extrato");
        ws.Cell(1, 1).Value = "Entrada/Saída";
        ws.Cell(1, 2).Value = "Data";
        ws.Cell(1, 3).Value = "Movimentação";
        ws.Cell(1, 4).Value = "Produto";
        ws.Cell(1, 5).Value = "Quantidade";
        ws.Cell(1, 6).Value = "Preço unitário";
        ws.Cell(1, 7).Value = "Valor da Operação";

        ws.Cell(2, 1).Value = "Credito";
        ws.Cell(2, 2).Value = "15/05/2026";
        ws.Cell(2, 3).Value = "Rendimento";
        ws.Cell(2, 4).Value = "HGLG11 - CSHG LOGISTICA FII";
        ws.Cell(2, 5).Value = "-";
        ws.Cell(2, 6).Value = "-";
        ws.Cell(2, 7).Value = "150,75";

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        ms.Position = 0;

        var reader = new ClosedXmlExtratoB3Reader();
        var resultado = reader.Ler(ms);

        resultado.Should().HaveCount(1);
        resultado[0].Quantidade.Should().Be(0m);
        resultado[0].PrecoUnitario.Should().BeNull();
        resultado[0].ValorOperacao.Should().Be(150.75m);
        resultado[0].Data.Should().Be(new DateOnly(2026, 5, 15));
    }

    [Fact]
    public void Ler_ArquivoReal_Movimentacao20_SeExistir()
    {
        const string caminho = @"C:\MinhasFinancas\excel\movimentacao20.xlsx";
        if (!File.Exists(caminho))
        {
            return;
        }

        var reader = new ClosedXmlExtratoB3Reader();
        using var stream = File.OpenRead(caminho);
        var linhas = reader.Ler(stream);

        linhas.Should().NotBeNull();
        linhas.Should().NotBeEmpty();
    }

    [Fact]
    public void Ler_PlanilhaProventosAReceber_ExtraiLinhasEIgnoraRodapeTotal()
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var ws = workbook.AddWorksheet("Proventos a Receber");
        ws.Cell(1, 1).Value = "Produto";
        ws.Cell(1, 2).Value = "Tipo";
        ws.Cell(1, 3).Value = "Tipo de Evento";
        ws.Cell(1, 4).Value = "Previsão de pagamento";
        ws.Cell(1, 5).Value = "Instituição";
        ws.Cell(1, 6).Value = "Conta";
        ws.Cell(1, 7).Value = "Quantidade";
        ws.Cell(1, 8).Value = "Preço unitário";
        ws.Cell(1, 9).Value = "Valor líquido";

        ws.Cell(2, 1).Value = "TAEE11 - TRANSMISSORA ALIANÇA DE ENERGIA ELÉTRICA S.A.";
        ws.Cell(2, 2).Value = "UNIT";
        ws.Cell(2, 3).Value = "Reembolso - DIVIDENDO";
        ws.Cell(2, 4).Value = "26/11/2026";
        ws.Cell(2, 7).Value = "-";
        ws.Cell(2, 8).Value = "0,24";
        ws.Cell(2, 9).Value = "9,63";

        ws.Cell(3, 1).Value = "ALUP11 - ALUPAR INVESTIMENTOS S/A";
        ws.Cell(3, 2).Value = "UNIT";
        ws.Cell(3, 3).Value = "DIVIDENDO";
        ws.Cell(3, 4).Value = "04/01/2027";
        ws.Cell(3, 7).Value = 55;
        ws.Cell(3, 8).Value = "0,21";
        ws.Cell(3, 9).Value = "11,55";

        ws.Cell(4, 1).Value = "";
        ws.Cell(4, 8).Value = "Total líquido";
        ws.Cell(4, 9).Value = "21,18";

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        ms.Position = 0;

        var reader = new ClosedXmlExtratoB3Reader();
        var resultado = reader.Ler(ms);

        resultado.Should().HaveCount(2);
        resultado.Should().OnlyContain(l => l.OrigemProventosAReceber);

        resultado[0].Produto.Should().StartWith("TAEE11");
        resultado[0].TipoAtivoPlanilha.Should().Be("UNIT");
        resultado[0].Movimentacao.Should().Be("Reembolso - DIVIDENDO");
        resultado[0].Quantidade.Should().Be(0m);

        resultado[1].Produto.Should().StartWith("ALUP11");
        resultado[1].Data.Should().Be(new DateOnly(2027, 1, 4));
        resultado[1].Movimentacao.Should().Be("DIVIDENDO");
        resultado[1].Quantidade.Should().Be(55m);
        resultado[1].ValorOperacao.Should().Be(11.55m);
    }

    [Fact]
    public void Ler_ArquivoReal_ProventosAReceber_SeExistir()
    {
        const string caminho = @"C:\MinhasFinancas\excel\proventos-a-receber-2026-11-25.xlsx";
        if (!File.Exists(caminho))
        {
            return;
        }

        var reader = new ClosedXmlExtratoB3Reader();
        using var stream = File.OpenRead(caminho);
        var linhas = reader.Ler(stream);

        linhas.Should().HaveCount(13);
        linhas.Should().OnlyContain(l => l.OrigemProventosAReceber && !string.IsNullOrWhiteSpace(l.Produto));

        var alup = linhas.Should().ContainSingle(l => l.Produto.StartsWith("ALUP11")).Subject;
        alup.Data.Should().Be(new DateOnly(2027, 1, 4));
        alup.Movimentacao.Should().Be("DIVIDENDO");
        alup.TipoAtivoPlanilha.Should().Be("UNIT");
        alup.Quantidade.Should().Be(55m);
        alup.ValorOperacao.Should().Be(11.55m);
    }
}
