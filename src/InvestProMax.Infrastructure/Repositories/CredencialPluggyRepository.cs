using InvestProMax.Application.OpenFinance;
using InvestProMax.Domain.Entidades;
using InvestProMax.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InvestProMax.Infrastructure.Repositories;

public class CredencialPluggyRepository : ICredencialPluggyRepository
{
    private readonly InvestProMaxDbContext _db;
    private readonly SupabaseDbContext? _supabaseDb;
    private readonly LocalDbContext? _localDb;

    public CredencialPluggyRepository(
        InvestProMaxDbContext db,
        SupabaseDbContext? supabaseDb = null,
        LocalDbContext? localDb = null)
    {
        _db = db;
        _supabaseDb = supabaseDb;
        _localDb = localDb;
    }

    public Task<CredencialPluggy?> ObterPorUsuarioAsync(Guid usuarioId, CancellationToken ct = default) =>
        _db.CredenciaisPluggy.FirstOrDefaultAsync(c => c.UsuarioId == usuarioId, ct);

    public async Task AdicionarAsync(CredencialPluggy credencial, CancellationToken ct = default)
    {
        await _db.CredenciaisPluggy.AddAsync(credencial, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task AtualizarAsync(CredencialPluggy credencial, CancellationToken ct = default)
    {
        _db.CredenciaisPluggy.Update(credencial);
        await _db.SaveChangesAsync(ct);
    }

    public async Task RemoverAsync(CredencialPluggy credencial, CancellationToken ct = default)
    {
        _db.CredenciaisPluggy.Remove(credencial);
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
            await db.CredenciaisPluggy.Where(c => c.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
            return;
        }

        db.CredenciaisPluggy.RemoveRange(await db.CredenciaisPluggy.Where(c => c.UsuarioId == usuarioId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }
}
