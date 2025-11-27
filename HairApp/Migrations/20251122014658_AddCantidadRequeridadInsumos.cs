using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HairApp.Migrations
{
    /// <inheritdoc />
    public partial class AddCantidadRequeridadInsumos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CantidadInsumosRequerida",
                table: "Servicios",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CantidadInsumosRequerida",
                table: "Servicios");
        }
    }
}
