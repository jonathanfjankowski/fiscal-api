using Fiscal.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiscal.Persistence.Migrations
{
    /// <summary>
    /// Cooldown da Distribuição DFe (NT 2014.002): após cStat 137 (sem novos DF-e)
    /// ou cStat 656 (consumo indevido), aguarda 1h antes de nova consulta à RFB.
    /// </summary>
    [DbContext(typeof(FiscalDbContext))]
    [Migration("20261218000000_NsuProximaConsultaEm")]
    public partial class NsuProximaConsultaEm : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "proxima_consulta_em",
                table: "ultimo_nsu",
                type: "timestamp with time zone",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "proxima_consulta_em",
                table: "ultimo_nsu");
        }
    }
}
