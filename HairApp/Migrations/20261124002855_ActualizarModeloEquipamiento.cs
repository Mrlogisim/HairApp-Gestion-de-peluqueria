using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HairApp.Migrations
{
    /// <inheritdoc />
    public partial class ActualizarModeloEquipamiento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Crear nuevas tablas intermedias antes de eliminar estructuras anteriores.
            migrationBuilder.CreateTable(
                name: "DetalleEquipamiento",
                columns: table => new
                {
                    id_tipoEquipamiento = table.Column<int>(type: "integer", nullable: false),
                    id_equipamiento = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DetalleEquipamiento", x => new { x.id_tipoEquipamiento, x.id_equipamiento });
                    table.ForeignKey(
                        name: "FK_DetalleEquipamiento_Equipamiento_id_equipamiento",
                        column: x => x.id_equipamiento,
                        principalTable: "Equipamiento",
                        principalColumn: "id_equipamiento",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DetalleEquipamiento_TipoEquipamiento_id_tipoEquipamiento",
                        column: x => x.id_tipoEquipamiento,
                        principalTable: "TipoEquipamiento",
                        principalColumn: "id_tipoEquipamiento",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ServicioEquipamiento",
                columns: table => new
                {
                    id_servicio = table.Column<int>(type: "integer", nullable: false),
                    id_equipamiento = table.Column<int>(type: "integer", nullable: false),
                    cantidad_requerida = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServicioEquipamiento", x => new { x.id_servicio, x.id_equipamiento });
                    table.ForeignKey(
                        name: "FK_ServicioEquipamiento_Equipamiento_id_equipamiento",
                        column: x => x.id_equipamiento,
                        principalTable: "Equipamiento",
                        principalColumn: "id_equipamiento",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServicioEquipamiento_Servicios_id_servicio",
                        column: x => x.id_servicio,
                        principalTable: "Servicios",
                        principalColumn: "Id_servicio",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DetalleEquipamiento_id_equipamiento",
                table: "DetalleEquipamiento",
                column: "id_equipamiento");

            migrationBuilder.CreateIndex(
                name: "IX_ServicioEquipamiento_id_equipamiento",
                table: "ServicioEquipamiento",
                column: "id_equipamiento");

            // 2. Migrar de forma segura las clasificaciones existentes de Equipamiento hacia DetalleEquipamiento.
            migrationBuilder.Sql(@"
INSERT INTO ""DetalleEquipamiento"" (""id_tipoEquipamiento"", ""id_equipamiento"")
SELECT ""id_tipoEquipamiento"", ""id_equipamiento""
FROM ""Equipamiento""
WHERE ""id_tipoEquipamiento"" IS NOT NULL
ON CONFLICT (""id_tipoEquipamiento"", ""id_equipamiento"") DO NOTHING;");

            // 3. Proteger datos preexistentes en ServicioTipoEquipamiento:
            //    no asignar equipamientos concretos arbitrariamente ni descartar filas silenciosamente.
            migrationBuilder.Sql(@"
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM ""ServicioTipoEquipamiento"" LIMIT 1) THEN
        RAISE EXCEPTION 'La tabla ""ServicioTipoEquipamiento"" contiene registros preexistentes que no pueden migrarse automáticamente a ""ServicioEquipamiento"" sin decisión explícita. Preserve o transforme esos datos antes de continuar.';
    END IF;
END $$;");

            // 4. Eliminar la FK directa anterior de Equipamiento y la tabla obsoleta (solo si está vacía).
            migrationBuilder.DropForeignKey(
                name: "FK_Equipamiento_TipoEquipamiento_id_tipoEquipamiento",
                table: "Equipamiento");

            migrationBuilder.DropTable(
                name: "ServicioTipoEquipamiento");

            migrationBuilder.DropIndex(
                name: "IX_Equipamiento_id_tipoEquipamiento",
                table: "Equipamiento");

            migrationBuilder.DropColumn(
                name: "id_tipoEquipamiento",
                table: "Equipamiento");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DetalleEquipamiento");

            migrationBuilder.DropTable(
                name: "ServicioEquipamiento");

            migrationBuilder.AddColumn<int>(
                name: "id_tipoEquipamiento",
                table: "Equipamiento",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ServicioTipoEquipamiento",
                columns: table => new
                {
                    id_servicio = table.Column<int>(type: "integer", nullable: false),
                    id_tipoEquipamiento = table.Column<int>(type: "integer", nullable: false),
                    cantidad_requerida = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServicioTipoEquipamiento", x => new { x.id_servicio, x.id_tipoEquipamiento });
                    table.ForeignKey(
                        name: "FK_ServicioTipoEquipamiento_Servicios_id_servicio",
                        column: x => x.id_servicio,
                        principalTable: "Servicios",
                        principalColumn: "Id_servicio",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServicioTipoEquipamiento_TipoEquipamiento_id_tipoEquipamien~",
                        column: x => x.id_tipoEquipamiento,
                        principalTable: "TipoEquipamiento",
                        principalColumn: "id_tipoEquipamiento",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Equipamiento_id_tipoEquipamiento",
                table: "Equipamiento",
                column: "id_tipoEquipamiento");

            migrationBuilder.CreateIndex(
                name: "IX_ServicioTipoEquipamiento_id_tipoEquipamiento",
                table: "ServicioTipoEquipamiento",
                column: "id_tipoEquipamiento");

            migrationBuilder.AddForeignKey(
                name: "FK_Equipamiento_TipoEquipamiento_id_tipoEquipamiento",
                table: "Equipamiento",
                column: "id_tipoEquipamiento",
                principalTable: "TipoEquipamiento",
                principalColumn: "id_tipoEquipamiento",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
