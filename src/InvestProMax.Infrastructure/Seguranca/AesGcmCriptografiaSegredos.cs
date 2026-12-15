using System.Security.Cryptography;
using System.Text;
using InvestProMax.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace InvestProMax.Infrastructure.Seguranca;

public sealed class AesGcmCriptografiaSegredos : ICriptografiaSegredos
{
    private const string PrefixoVersao = "v1:";
    private const int TamanhoChaveBytes = 32;
    private const int TamanhoNonceBytes = 12;
    private const int TamanhoTagBytes = 16;

    private readonly byte[]? _chave;

    public AesGcmCriptografiaSegredos(IOptions<OpenFinanceOptions> options)
    {
        var raw = options.Value.ChaveCriptografia;
        if (string.IsNullOrWhiteSpace(raw))
        {
            _chave = null;
            return;
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(raw.Trim());
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException(
                "OpenFinance:ChaveCriptografia precisa ser base64 válido de exatamente 32 bytes (AES-256).", ex);
        }

        if (bytes.Length != TamanhoChaveBytes)
        {
            throw new InvalidOperationException(
                "OpenFinance:ChaveCriptografia precisa ser base64 de exatamente 32 bytes (AES-256).");
        }

        _chave = bytes;
    }

    public bool EstaConfigurada => _chave is not null;

    public string Criptografar(string textoPlano)
    {
        if (_chave is null)
        {
            throw new InvalidOperationException("OpenFinance:ChaveCriptografia não configurada.");
        }

        var textoBytes = Encoding.UTF8.GetBytes(textoPlano);
        var nonce = RandomNumberGenerator.GetBytes(TamanhoNonceBytes);
        var pacote = new byte[TamanhoNonceBytes + TamanhoTagBytes + textoBytes.Length];

        Buffer.BlockCopy(nonce, 0, pacote, 0, TamanhoNonceBytes);

        var tagSpan = pacote.AsSpan(TamanhoNonceBytes, TamanhoTagBytes);
        var cipherSpan = pacote.AsSpan(TamanhoNonceBytes + TamanhoTagBytes, textoBytes.Length);

        using var aes = new AesGcm(_chave, TamanhoTagBytes);
        aes.Encrypt(nonce, textoBytes, cipherSpan, tagSpan);

        return PrefixoVersao + Convert.ToBase64String(pacote);
    }

    public string Descriptografar(string textoCifrado)
    {
        if (_chave is null)
        {
            throw new InvalidOperationException("OpenFinance:ChaveCriptografia não configurada.");
        }

        if (string.IsNullOrWhiteSpace(textoCifrado) || !textoCifrado.StartsWith(PrefixoVersao, StringComparison.Ordinal))
        {
            throw new CryptographicException("Formato de segredo criptografado inválido.");
        }

        byte[] pacote;
        try
        {
            pacote = Convert.FromBase64String(textoCifrado[PrefixoVersao.Length..]);
        }
        catch (FormatException ex)
        {
            throw new CryptographicException("Conteúdo base64 de segredo criptografado inválido.", ex);
        }

        if (pacote.Length < TamanhoNonceBytes + TamanhoTagBytes)
        {
            throw new CryptographicException("Payload de segredo criptografado incompleto.");
        }

        var nonce = pacote.AsSpan(0, TamanhoNonceBytes);
        var tag = pacote.AsSpan(TamanhoNonceBytes, TamanhoTagBytes);
        var cipher = pacote.AsSpan(TamanhoNonceBytes + TamanhoTagBytes);
        var textoBytes = new byte[cipher.Length];

        using var aes = new AesGcm(_chave, TamanhoTagBytes);
        aes.Decrypt(nonce, cipher, tag, textoBytes);

        return Encoding.UTF8.GetString(textoBytes);
    }
}
