using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HairApp.Migrations
{
    /// <inheritdoc />
    public partial class ActualizarVentaDetalle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cantidad",
                table: "VentaDetalle");

            migrationBuilder.DropColumn(
                name: "subtotal",
                table: "VentaDetalle");

            migrationBuilder.RenameColumn(
                name: "precio_unitario",
                table: "VentaDetalle",
                newName: "precio_servicio");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "precio_servicio",
                table: "VentaDetalle",
                newName: "precio_unitario");

            migrationBuilder.AddColumn<int>(
                name: "cantidad",
                table: "VentaDetalle",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "subtotal",
                table: "VentaDetalle",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }
    }
}
