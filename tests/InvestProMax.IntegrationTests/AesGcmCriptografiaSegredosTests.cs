using System.Security.Cryptography;
using FluentAssertions;
using InvestProMax.Infrastructure.Seguranca;
using Microsoft.Extensions.Options;
using Xunit;

namespace InvestProMax.IntegrationTests;

public class AesGcmCriptografiaSegredosTests
{
    private static string GerarChaveBase64() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static AesGcmCriptografiaSegredos Criar(string chaveBase64) =>
        new(Options.Create(new OpenFinanceOptions { ChaveCriptografia = chaveBase64 }));

    [Fact]
    public void Roundtrip_deve_criptografar_e_descriptografar_corretamente()
    {
        var crypto = Criar(GerarChaveBase64());
        const string segredo = "pluggy_sk_teste_secreto_123456";

        var cifrado = crypto.Criptografar(segredo);

        cifrado.Should().StartWith("v1:");
        cifrado.Should().NotContain(segredo);
        crypto.Descriptografar(cifrado).Should().Be(segredo);
    }

    [Fact]
    public void Dois_cifrados_para_o_mesmo_texto_devem_ser_diferentes_por_causa_do_nonce()
    {
        var crypto = Criar(GerarChaveBase64());
        const string segredo = "pluggy_sk_mesmo_texto";

        var c1 = crypto.Criptografar(segredo);
        var c2 = crypto.Criptografar(segredo);

        c1.Should().NotBe(c2);
        crypto.Descriptografar(c1).Should().Be(segredo);
        crypto.Descriptografar(c2).Should().Be(segredo);
    }

    [Fact]
    public void Payload_adulterado_deve_lancar_cryptographic_exception()
    {
        var crypto = Criar(GerarChaveBase64());
        var cifrado = crypto.Criptografar("pluggy_sk_integridade");

        var bytes = Convert.FromBase64String(cifrado["v1:".Length..]);
        bytes[^1] ^= 0xFF;
        var adulterado = "v1:" + Convert.ToBase64String(bytes);

        var acao = () => crypto.Descriptografar(adulterado);
        acao.Should().Throw<CryptographicException>();
    }

    [Fact]
    public void Chave_diferente_deve_lancar_cryptographic_exception()
    {
        var c1 = Criar(GerarChaveBase64());
        var c2 = Criar(GerarChaveBase64());

        var cifrado = c1.Criptografar("pluggy_sk_outra_chave");

        var acao = () => c2.Descriptografar(cifrado);
        acao.Should().Throw<CryptographicException>();
    }

    [Fact]
    public void Chave_de_tamanho_errado_deve_lancar_excecao_no_construtor()
    {
        var chaveCurta = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));

        var acao = () => Criar(chaveCurta);
        acao.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Chave_vazia_deixa_esta_configurada_falso()
    {
        var crypto = Criar(string.Empty);

        crypto.EstaConfigurada.Should().BeFalse();
        var acao = () => crypto.Criptografar("abc");
        acao.Should().Throw<InvalidOperationException>();
    }
}
