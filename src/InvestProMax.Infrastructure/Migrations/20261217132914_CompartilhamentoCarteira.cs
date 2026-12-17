using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InvestProMax.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CompartilhamentoCarteira : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompartilhamentosCarteira",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TitularUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConvidadoUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NivelPermissao = table.Column<int>(type: "int", nullable: false),
                    PermiteInvestimentos = table.Column<bool>(type: "bit", nullable: false),
                    PermiteContasAPagar = table.Column<bool>(type: "bit", nullable: false),
                    PermiteOpenFinance = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompartilhamentosCarteira", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompartilhamentosCarteira_Usuarios_ConvidadoUsuarioId",
                        column: x => x.ConvidadoUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CompartilhamentosCarteira_Usuarios_TitularUsuarioId",
                        column: x => x.TitularUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompartilhamentosCarteira_ConvidadoUsuarioId",
                table: "CompartilhamentosCarteira",
                column: "ConvidadoUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_CompartilhamentosCarteira_TitularUsuarioId_ConvidadoUsuarioId",
                table: "CompartilhamentosCarteira",
                columns: new[] { "TitularUsuarioId", "ConvidadoUsuarioId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompartilhamentosCarteira");
        }
    }
}
