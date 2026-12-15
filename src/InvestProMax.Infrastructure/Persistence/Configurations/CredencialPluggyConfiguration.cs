using InvestProMax.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InvestProMax.Infrastructure.Persistence.Configurations;

public class CredencialPluggyConfiguration : IEntityTypeConfiguration<CredencialPluggy>
{
    public void Configure(EntityTypeBuilder<CredencialPluggy> builder)
    {
        builder.ToTable("CredenciaisPluggy");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.ClientId).IsRequired().HasMaxLength(100);
        builder.Property(c => c.ClientSecretCriptografado).IsRequired().HasMaxLength(1000);

        builder.HasIndex(c => c.UsuarioId).IsUnique();

        builder.HasOne(c => c.Usuario)
            .WithOne(u => u.CredencialPluggy)
            .HasForeignKey<CredencialPluggy>(c => c.UsuarioId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
