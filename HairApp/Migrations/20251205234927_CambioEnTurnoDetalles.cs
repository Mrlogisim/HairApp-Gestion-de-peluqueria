using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HairApp.Migrations
{
    /// <inheritdoc />
    public partial class CambioEnTurnoDetalles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Peluqueros_Usuarios_UsuarioId",
                table: "Peluqueros");

            migrationBuilder.DropForeignKey(
                name: "FK_TurnoDetalles_Clientes_Id_Cliente",
                table: "TurnoDetalles");

            migrationBuilder.DropColumn(
                name: "CantidadInsumosRequerida",
                table: "Servicios");

            migrationBuilder.RenameColumn(
                name: "Id_Cliente",
                table: "TurnoDetalles",
                newName: "Id_Servicio");

            migrationBuilder.RenameIndex(
                name: "IX_TurnoDetalles_Id_Cliente",
                table: "TurnoDetalles",
                newName: "IX_TurnoDetalles_Id_Servicio");

            migrationBuilder.AlterColumn<int>(
                name: "UsuarioId",
                table: "Peluqueros",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Peluqueros_Usuarios_UsuarioId",
                table: "Peluqueros",
                column: "UsuarioId",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_TurnoDetalles_Clientes_Id_Servicio",
                table: "TurnoDetalles",
                column: "Id_Servicio",
                principalTable: "Clientes",
                principalColumn: "Id_cliente",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Peluqueros_Usuarios_UsuarioId",
                table: "Peluqueros");

            migrationBuilder.DropForeignKey(
                name: "FK_TurnoDetalles_Clientes_Id_Servicio",
                table: "TurnoDetalles");

            migrationBuilder.RenameColumn(
                name: "Id_Servicio",
                table: "TurnoDetalles",
                newName: "Id_Cliente");

            migrationBuilder.RenameIndex(
                name: "IX_TurnoDetalles_Id_Servicio",
                table: "TurnoDetalles",
                newName: "IX_TurnoDetalles_Id_Cliente");

            migrationBuilder.AddColumn<int>(
                name: "CantidadInsumosRequerida",
                table: "Servicios",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<int>(
                name: "UsuarioId",
                table: "Peluqueros",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddForeignKey(
                name: "FK_Peluqueros_Usuarios_UsuarioId",
                table: "Peluqueros",
                column: "UsuarioId",
                principalTable: "Usuarios",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TurnoDetalles_Clientes_Id_Cliente",
                table: "TurnoDetalles",
                column: "Id_Cliente",
                principalTable: "Clientes",
                principalColumn: "Id_cliente",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
