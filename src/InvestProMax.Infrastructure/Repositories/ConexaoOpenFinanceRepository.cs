using InvestProMax.Application.OpenFinance;
using InvestProMax.Domain.Entidades;
using InvestProMax.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InvestProMax.Infrastructure.Repositories;

public class ConexaoOpenFinanceRepository : IConexaoOpenFinanceRepository
{
    private readonly InvestProMaxDbContext _db;
    private readonly SupabaseDbContext? _supabaseDb;
    private readonly LocalDbContext? _localDb;

    public ConexaoOpenFinanceRepository(
        InvestProMaxDbContext db,
        SupabaseDbContext? supabaseDb = null,
        LocalDbContext? localDb = null)
    {
        _db = db;
        _supabaseDb = supabaseDb;
        _localDb = localDb;
    }

    public async Task<IReadOnlyList<ConexaoOpenFinance>> ListarPorUsuarioAsync(Guid usuarioId, CancellationToken ct = default) =>
        await _db.ConexoesOpenFinance
            .Where(c => c.UsuarioId == usuarioId)
            .OrderBy(c => c.CriadoEmUtc)
            .ToListAsync(ct);

    public Task<ConexaoOpenFinance?> ObterPorIdAsync(Guid id, Guid usuarioId, CancellationToken ct = default) =>
        _db.ConexoesOpenFinance.FirstOrDefaultAsync(c => c.Id == id && c.UsuarioId == usuarioId, ct);

    public Task<ConexaoOpenFinance?> ObterPorItemIdAsync(string itemId, Guid usuarioId, CancellationToken ct = default) =>
        _db.ConexoesOpenFinance.FirstOrDefaultAsync(c => c.ItemId == itemId && c.UsuarioId == usuarioId, ct);

    public async Task AdicionarAsync(ConexaoOpenFinance conexao, CancellationToken ct = default)
    {
        await _db.ConexoesOpenFinance.AddAsync(conexao, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task AtualizarAsync(ConexaoOpenFinance conexao, CancellationToken ct = default)
    {
        _db.ConexoesOpenFinance.Update(conexao);
        await _db.SaveChangesAsync(ct);
    }

    public async Task RemoverAsync(ConexaoOpenFinance conexao, CancellationToken ct = default)
    {
        _db.ConexoesOpenFinance.Remove(conexao);
        await _db.SaveChangesAsync(ct);
    }

    public async Task ZerarDoUsuarioAsync(Guid usuarioId, CancellationToken ct = default)
    {
        await ZerarNoContextoAsync(_db, usuarioId, ct);

        foreach (var secundario in new InvestProMaxDbContext?[] { _supabaseDb, _localDb })
        {
            if (secundario is null || ReferenceEquals(secundario, _db))
            {
                continue;
            }

            try
            {
                await ZerarNoContextoAsync(secundario, usuarioId, ct);
            }
            catch
            {
                // Falha na base secundária não interrompe a operação na base principal.
            }
        }
    }

    private static async Task ZerarNoContextoAsync(InvestProMaxDbContext db, Guid usuarioId, CancellationToken ct)
    {
        if (db.Database.IsRelational())
        {
            await db.ConexoesOpenFinance.Where(c => c.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
            return;
        }

        db.ConexoesOpenFinance.RemoveRange(await db.ConexoesOpenFinance.Where(c => c.UsuarioId == usuarioId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }
}
