using Fiscal.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiscal.Persistence.Migrations
{
    /// <summary>Logotipo do tenant (PNG/JPEG) para impressão no DANFE/DANFCe/DANFSe.</summary>
    [DbContext(typeof(FiscalDbContext))]
    [Migration("20261228000000_TenantLogo")]
    public partial class TenantLogo : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "logo",
                table: "tenants",
                type: "bytea",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "logo",
                table: "tenants");
        }
    }
}
