namespace InvestProMax.Application.Common.Interfaces;

public interface ICriptografiaSegredos
{
    bool EstaConfigurada { get; }
    string Criptografar(string textoPlano);
    string Descriptografar(string textoCifrado);
}
