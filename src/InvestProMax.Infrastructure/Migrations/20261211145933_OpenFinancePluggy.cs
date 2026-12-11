using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InvestProMax.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OpenFinancePluggy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConexoesOpenFinance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ItemId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ConnectorId = table.Column<int>(type: "int", nullable: false),
                    ConectorNome = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    ApelidoInstituicao = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    ImagemUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CorPrimaria = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ExecutionStatus = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    UltimaSincronizacaoUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConsentimentoExpiraEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConexoesOpenFinance", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConexoesOpenFinance_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConexoesOpenFinance_UsuarioId_ItemId",
                table: "ConexoesOpenFinance",
                columns: new[] { "UsuarioId", "ItemId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConexoesOpenFinance");
        }
    }
}
