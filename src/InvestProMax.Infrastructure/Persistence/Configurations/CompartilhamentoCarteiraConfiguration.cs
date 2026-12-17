using InvestProMax.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InvestProMax.Infrastructure.Persistence.Configurations;

public class CompartilhamentoCarteiraConfiguration : IEntityTypeConfiguration<CompartilhamentoCarteira>
{
    public void Configure(EntityTypeBuilder<CompartilhamentoCarteira> builder)
    {
        builder.ToTable("CompartilhamentosCarteira");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.NivelPermissao).IsRequired();
        builder.Property(c => c.PermiteInvestimentos).IsRequired();
        builder.Property(c => c.PermiteContasAPagar).IsRequired();
        builder.Property(c => c.PermiteOpenFinance).IsRequired();
        builder.Property(c => c.CriadoEmUtc).IsRequired();
        builder.Property(c => c.AtualizadoEmUtc).IsRequired();

        builder.HasIndex(c => new { c.TitularUsuarioId, c.ConvidadoUsuarioId }).IsUnique();
        builder.HasIndex(c => c.ConvidadoUsuarioId);

        // Restrict em ambas as FKs evita múltiplos caminhos de deleção em cascata no SQL Server.
        builder.HasOne(c => c.Titular)
            .WithMany(u => u.CompartilhamentosConcedidos)
            .HasForeignKey(c => c.TitularUsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.Convidado)
            .WithMany(u => u.CompartilhamentosRecebidos)
            .HasForeignKey(c => c.ConvidadoUsuarioId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
