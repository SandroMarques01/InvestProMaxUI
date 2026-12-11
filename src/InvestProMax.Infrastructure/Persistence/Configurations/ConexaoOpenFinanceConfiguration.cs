using InvestProMax.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InvestProMax.Infrastructure.Persistence.Configurations;

public class ConexaoOpenFinanceConfiguration : IEntityTypeConfiguration<ConexaoOpenFinance>
{
    public void Configure(EntityTypeBuilder<ConexaoOpenFinance> builder)
    {
        builder.ToTable("ConexoesOpenFinance");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.ItemId).IsRequired().HasMaxLength(100);
        builder.Property(c => c.ConectorNome).IsRequired().HasMaxLength(150);
        builder.Property(c => c.ApelidoInstituicao).HasMaxLength(120);
        builder.Property(c => c.ImagemUrl).HasMaxLength(500);
        builder.Property(c => c.CorPrimaria).HasMaxLength(20);
        builder.Property(c => c.Status).IsRequired().HasMaxLength(50);
        builder.Property(c => c.ExecutionStatus).HasMaxLength(60);

        builder.HasIndex(c => new { c.UsuarioId, c.ItemId }).IsUnique();

        builder.HasOne(c => c.Usuario)
            .WithMany(u => u.ConexoesOpenFinance)
            .HasForeignKey(c => c.UsuarioId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
