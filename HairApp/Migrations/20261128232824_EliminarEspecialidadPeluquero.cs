using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HairApp.Migrations
{
    /// <inheritdoc />
    public partial class EliminarEspecialidadPeluquero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Especialidad",
                table: "Peluqueros");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Especialidad",
                table: "Peluqueros",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }
    }
}
