using InvestProMax.Application.Compartilhamento;
using InvestProMax.Domain.Entidades;
using InvestProMax.Domain.Enums;
using InvestProMax.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InvestProMax.Infrastructure.Repositories;

public sealed class CompartilhamentoCarteiraRepository : ICompartilhamentoCarteiraRepository
{
    private readonly InvestProMaxDbContext _db;

    public CompartilhamentoCarteiraRepository(InvestProMaxDbContext db) => _db = db;

    public Task<CompartilhamentoCarteira?> ObterPorIdAsync(Guid id, CancellationToken ct = default) =>
        _db.CompartilhamentosCarteira
            .Include(c => c.Titular)
            .Include(c => c.Convidado)
            .FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<CompartilhamentoCarteira?> ObterPorParAsync(
        Guid titularUsuarioId,
        Guid convidadoUsuarioId,
        CancellationToken ct = default) =>
        _db.CompartilhamentosCarteira
            .Include(c => c.Titular)
            .Include(c => c.Convidado)
            .FirstOrDefaultAsync(
                c => c.TitularUsuarioId == titularUsuarioId && c.ConvidadoUsuarioId == convidadoUsuarioId,
                ct);

    public Task<CompartilhamentoCarteira?> ObterAtivoPorParAsync(
        Guid titularUsuarioId,
        Guid convidadoUsuarioId,
        CancellationToken ct = default) =>
        _db.CompartilhamentosCarteira
            .AsNoTracking()
            .FirstOrDefaultAsync(
                c => c.TitularUsuarioId == titularUsuarioId
                    && c.ConvidadoUsuarioId == convidadoUsuarioId
                    && c.Titular.Ativo && c.Titular.StatusCadastro == StatusCadastroUsuario.Aprovado
                    && c.Convidado.Ativo && c.Convidado.StatusCadastro == StatusCadastroUsuario.Aprovado,
                ct);

    public async Task<IReadOnlyList<CompartilhamentoCarteira>> ListarConcedidosAsync(
        Guid titularUsuarioId,
        CancellationToken ct = default) =>
        await _db.CompartilhamentosCarteira
            .Include(c => c.Convidado)
            .Where(c => c.TitularUsuarioId == titularUsuarioId)
            .OrderBy(c => c.Convidado.Nome)
            .ThenBy(c => c.CriadoEmUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<CompartilhamentoCarteira>> ListarRecebidosAsync(
        Guid convidadoUsuarioId,
        CancellationToken ct = default) =>
        await _db.CompartilhamentosCarteira
            .Include(c => c.Titular)
            .Where(c => c.ConvidadoUsuarioId == convidadoUsuarioId
                && c.Titular.Ativo
                && c.Titular.StatusCadastro == StatusCadastroUsuario.Aprovado)
            .OrderBy(c => c.Titular.Nome)
            .ThenBy(c => c.CriadoEmUtc)
            .ToListAsync(ct);

    public async Task AdicionarAsync(CompartilhamentoCarteira entity, CancellationToken ct = default)
    {
        await _db.CompartilhamentosCarteira.AddAsync(entity, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task AtualizarAsync(CompartilhamentoCarteira entity, CancellationToken ct = default)
    {
        _db.CompartilhamentosCarteira.Update(entity);
        await _db.SaveChangesAsync(ct);
    }

    public async Task RemoverAsync(CompartilhamentoCarteira entity, CancellationToken ct = default)
    {
        _db.CompartilhamentosCarteira.Remove(entity);
        await _db.SaveChangesAsync(ct);
    }
}
