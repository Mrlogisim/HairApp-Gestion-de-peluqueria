using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace HairApp.Migrations
{
    /// <inheritdoc />
    public partial class ActualizacionModeloOficial2026 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Clientes_Usuarios_UsuarioId",
                table: "Clientes");

            migrationBuilder.DropForeignKey(
                name: "FK_Peluqueros_Usuarios_UsuarioId",
                table: "Peluqueros");

            migrationBuilder.DropForeignKey(
                name: "FK_ServicioInsumo_Insumo_Id_Insumo",
                table: "ServicioInsumo");

            migrationBuilder.DropForeignKey(
                name: "FK_ServicioInsumo_Servicios_Id_Servicio",
                table: "ServicioInsumo");

            migrationBuilder.DropForeignKey(
                name: "FK_TurnoDetalles_Clientes_Id_Servicio",
                table: "TurnoDetalles");

            migrationBuilder.DropForeignKey(
                name: "FK_TurnoDetalles_Peluqueros_Id_Peluquero",
                table: "TurnoDetalles");

            migrationBuilder.DropForeignKey(
                name: "FK_TurnoDetalles_Turnos_Id_Turno",
                table: "TurnoDetalles");

            migrationBuilder.DropForeignKey(
                name: "FK_Usuarios_Roles_IdRol",
                table: "Usuarios");

            migrationBuilder.DropIndex(
                name: "IX_Usuarios_IdRol",
                table: "Usuarios");

            migrationBuilder.AlterColumn<string>(
                name: "UserName",
                table: "Usuarios",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Telefono",
                table: "Usuarios",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AlterColumn<string>(
                name: "NormalizedUserName",
                table: "Usuarios",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "NormalizedEmail",
                table: "Usuarios",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Nombre",
                table: "Usuarios",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50);

            migrationBuilder.AlterColumn<string>(
                name: "Estado",
                table: "Usuarios",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(bool),
                oldType: "boolean");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Usuarios",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Apellido",
                table: "Usuarios",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50);

            migrationBuilder.AddColumn<string>(
                name: "dni",
                table: "Usuarios",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fotoPerfil",
                table: "Usuarios",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TipoInsumo",
                columns: table => new
                {
                    id_tipoInsumo = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    marca = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    unidad_medida = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    contenido_neto = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    stock_minimo = table.Column<int>(type: "integer", nullable: false),
                    estado_tipoInsumo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TipoInsumo", x => x.id_tipoInsumo);
                });

            // ------------------------------------------------------------------
            // Transformación de datos existentes (Opción 1 aprobada):
            // 1) Migra cuentas AspNetUsers -> Usuarios conservando PasswordHash.
            // 2) Crea registros mínimos en Usuarios para Clientes existentes.
            // 3) Migra catálogo plano Insumo -> TipoInsumo conservando IDs para ServicioInsumo.
            // ------------------------------------------------------------------
            migrationBuilder.Sql(@"
DO $$
DECLARE
    v_rol_cliente_id integer;
    v_cliente record;
    v_nuevo_usuario_id integer;
BEGIN
    SELECT ""Id"" INTO v_rol_cliente_id FROM ""Roles"" WHERE ""NormalizedName"" = 'CLIENTE' LIMIT 1;
    IF v_rol_cliente_id IS NULL THEN
        INSERT INTO ""Roles"" (""Name"", ""NormalizedName"", ""Descripcion"", ""ConcurrencyStamp"")
        VALUES ('Cliente', 'CLIENTE', 'Clientes del salón', md5(random()::text || clock_timestamp()::text))
        RETURNING ""Id"" INTO v_rol_cliente_id;
    END IF;

    -- 1. Migrar cuentas de AspNetUsers hacia Usuarios (conservando PasswordHash y tokens de seguridad)
    INSERT INTO ""Usuarios"" (
        ""Nombre"", ""Apellido"", ""Telefono"", ""dni"", ""fotoPerfil"", ""Estado"", ""IdRol"",
        ""UserName"", ""NormalizedUserName"", ""Email"", ""NormalizedEmail"", ""EmailConfirmed"",
        ""PasswordHash"", ""SecurityStamp"", ""ConcurrencyStamp"", ""PhoneNumber"",
        ""PhoneNumberConfirmed"", ""TwoFactorEnabled"", ""LockoutEnd"", ""LockoutEnabled"", ""AccessFailedCount""
    )
    SELECT
        COALESCE(NULLIF(left(split_part(a.""UserName"", '@', 1), 100), ''), 'Usuario'),
        '',
        left(a.""PhoneNumber"", 30),
        NULL,
        NULL,
        'Activo',
        v_rol_cliente_id,
        a.""UserName"",
        a.""NormalizedUserName"",
        a.""Email"",
        a.""NormalizedEmail"",
        a.""EmailConfirmed"",
        a.""PasswordHash"",
        a.""SecurityStamp"",
        a.""ConcurrencyStamp"",
        a.""PhoneNumber"",
        a.""PhoneNumberConfirmed"",
        a.""TwoFactorEnabled"",
        a.""LockoutEnd"",
        a.""LockoutEnabled"",
        a.""AccessFailedCount""
    FROM ""AspNetUsers"" a
    WHERE NOT EXISTS (
        SELECT 1 FROM ""Usuarios"" u WHERE u.""NormalizedUserName"" = a.""NormalizedUserName""
    );

    -- 2. Crear Usuario mínimo (sin credenciales web) para cada Cliente existente sin UsuarioId
    FOR v_cliente IN
        SELECT ""Id_cliente"", ""Nombre"", ""Apellido"", ""DNI"", ""Telefono"", ""Email""
        FROM ""Clientes""
        WHERE ""UsuarioId"" IS NULL
    LOOP
        INSERT INTO ""Usuarios"" (
            ""Nombre"", ""Apellido"", ""Telefono"", ""dni"", ""fotoPerfil"", ""Estado"", ""IdRol"",
            ""UserName"", ""NormalizedUserName"", ""Email"", ""NormalizedEmail"", ""EmailConfirmed"",
            ""PasswordHash"", ""SecurityStamp"", ""ConcurrencyStamp"", ""PhoneNumber"",
            ""PhoneNumberConfirmed"", ""TwoFactorEnabled"", ""LockoutEnd"", ""LockoutEnabled"", ""AccessFailedCount""
        )
        VALUES (
            COALESCE(NULLIF(left(v_cliente.""Nombre"", 100), ''), 'Cliente'),
            COALESCE(left(v_cliente.""Apellido"", 100), ''),
            left(v_cliente.""Telefono"", 30),
            NULLIF(left(v_cliente.""DNI"", 20), ''),
            NULL,
            'Activo',
            v_rol_cliente_id,
            NULL,
            NULL,
            left(v_cliente.""Email"", 256),
            upper(left(v_cliente.""Email"", 256)),
            false,
            NULL,
            md5(random()::text || clock_timestamp()::text),
            md5(random()::text || clock_timestamp()::text),
            v_cliente.""Telefono"",
            false,
            false,
            NULL,
            false,
            0
        )
        RETURNING ""Id"" INTO v_nuevo_usuario_id;

        UPDATE ""Clientes""
        SET ""UsuarioId"" = v_nuevo_usuario_id
        WHERE ""Id_cliente"" = v_cliente.""Id_cliente"";
    END LOOP;

    -- 3. Migrar productos del antiguo catálogo plano Insumo hacia TipoInsumo (conservando IDs para ServicioInsumo)
    INSERT INTO ""TipoInsumo"" (""id_tipoInsumo"", ""nombre"", ""marca"", ""unidad_medida"", ""contenido_neto"", ""stock_minimo"", ""estado_tipoInsumo"")
    SELECT
        i.""id_insumo"",
        left(i.""nombre"", 150),
        NULL,
        left(i.""unidad_medida"", 20),
        1.000,
        i.""stock_minimo"",
        'Activo'
    FROM ""Insumo"" i
    ON CONFLICT (""id_tipoInsumo"") DO NOTHING;

    PERFORM setval(
        pg_get_serial_sequence('""TipoInsumo""', 'id_tipoInsumo'),
        COALESCE((SELECT MAX(""id_tipoInsumo"") FROM ""TipoInsumo""), 1),
        true
    );

    -- Limpiar referencias huérfanas si existieran y vaciar Insumo para recibir envases físicos por lote
    DELETE FROM ""ServicioInsumo"" WHERE ""Id_Insumo"" NOT IN (SELECT ""id_tipoInsumo"" FROM ""TipoInsumo"");
    DELETE FROM ""Insumo"";
END $$;
");

            migrationBuilder.DropTable(
                name: "AspNetRoleClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserLogins");

            migrationBuilder.DropTable(
                name: "AspNetUserRoles");

            migrationBuilder.DropTable(
                name: "AspNetUserTokens");

            migrationBuilder.DropTable(
                name: "TurnoClientes");

            migrationBuilder.DropTable(
                name: "AspNetRoles");

            migrationBuilder.DropTable(
                name: "AspNetUsers");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ServicioInsumo",
                table: "ServicioInsumo");

            migrationBuilder.DropIndex(
                name: "IX_ServicioInsumo_Id_Insumo",
                table: "ServicioInsumo");

            migrationBuilder.DropColumn(
                name: "Activo",
                table: "Peluqueros");

            migrationBuilder.DropColumn(
                name: "Apellido",
                table: "Peluqueros");

            migrationBuilder.DropColumn(
                name: "Nombre",
                table: "Peluqueros");

            migrationBuilder.DropColumn(
                name: "Telefono",
                table: "Peluqueros");

            migrationBuilder.DropColumn(
                name: "cantidad",
                table: "Insumo");

            migrationBuilder.DropColumn(
                name: "descripcion",
                table: "Insumo");

            migrationBuilder.DropColumn(
                name: "fecha_ultima_reposicion",
                table: "Insumo");

            migrationBuilder.DropColumn(
                name: "fecha_vencimiento",
                table: "Insumo");

            migrationBuilder.DropColumn(
                name: "nombre",
                table: "Insumo");

            migrationBuilder.DropColumn(
                name: "unidad_medida",
                table: "Insumo");

            migrationBuilder.DropColumn(
                name: "Apellido",
                table: "Clientes");

            migrationBuilder.DropColumn(
                name: "DNI",
                table: "Clientes");

            migrationBuilder.DropColumn(
                name: "Email",
                table: "Clientes");

            migrationBuilder.DropColumn(
                name: "Nombre",
                table: "Clientes");

            migrationBuilder.DropColumn(
                name: "Telefono",
                table: "Clientes");

            migrationBuilder.RenameColumn(
                name: "Id_Servicio",
                table: "ServicioInsumo",
                newName: "id_servicio");

            migrationBuilder.RenameColumn(
                name: "Id_Insumo",
                table: "ServicioInsumo",
                newName: "id_tipoInsumo");

            migrationBuilder.DropColumn(
                name: "Email",
                table: "Peluqueros");

            migrationBuilder.DropColumn(
                name: "stock_minimo",
                table: "Insumo");

            migrationBuilder.AlterColumn<TimeOnly>(
                name: "Hora_Inicio",
                table: "Turnos",
                type: "time without time zone",
                nullable: false,
                oldClrType: typeof(TimeSpan),
                oldType: "interval");

            migrationBuilder.AlterColumn<TimeOnly>(
                name: "Hora_Fin",
                table: "Turnos",
                type: "time without time zone",
                nullable: false,
                oldClrType: typeof(TimeSpan),
                oldType: "interval");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "Fecha",
                table: "Turnos",
                type: "date",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone");

            migrationBuilder.AlterColumn<string>(
                name: "Estado",
                table: "Turnos",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<int>(
                name: "id_cliente",
                table: "Turnos",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "observacion",
                table: "Turnos",
                type: "text",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "Id_Peluquero",
                table: "TurnoDetalles",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer")
                .OldAnnotation("Relational:ColumnOrder", 2);

            migrationBuilder.AlterColumn<int>(
                name: "Id_Servicio",
                table: "TurnoDetalles",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer")
                .OldAnnotation("Relational:ColumnOrder", 1);

            migrationBuilder.AlterColumn<int>(
                name: "Id_Turno",
                table: "TurnoDetalles",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer")
                .OldAnnotation("Relational:ColumnOrder", 0);

            migrationBuilder.AlterColumn<decimal>(
                name: "Precio",
                table: "Servicios",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric");

            migrationBuilder.AddColumn<string>(
                name: "estado",
                table: "Servicios",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Activo");

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_estimada",
                table: "ServicioInsumo",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AlterColumn<string>(
                name: "NormalizedName",
                table: "Roles",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Roles",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Descripcion",
                table: "Roles",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "Descripcion",
                table: "Permisos",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.AddColumn<string>(
                name: "descripcion",
                table: "Peluqueros",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "comision",
                table: "Peluqueros",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_contratacion",
                table: "Peluqueros",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "id_lote",
                table: "Insumo",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_restante",
                table: "Insumo",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "estado",
                table: "Insumo",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Activo");

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_apertura",
                table: "Insumo",
                type: "date",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "UsuarioId",
                table: "Clientes",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_nacimiento",
                table: "Clientes",
                type: "date",
                nullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_ServicioInsumo",
                table: "ServicioInsumo",
                columns: new[] { "id_tipoInsumo", "id_servicio" });

            migrationBuilder.CreateTable(
                name: "AgendaPeluquero",
                columns: table => new
                {
                    id_agenda = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_peluquero = table.Column<int>(type: "integer", nullable: false),
                    fecha_desde = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgendaPeluquero", x => x.id_agenda);
                    table.ForeignKey(
                        name: "FK_AgendaPeluquero_Peluqueros_id_peluquero",
                        column: x => x.id_peluquero,
                        principalTable: "Peluqueros",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Auditoria",
                columns: table => new
                {
                    id_auditoria = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_usuario = table.Column<int>(type: "integer", nullable: true),
                    fechaHora = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    tipoAccion = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    entidadAfectada = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    resultado = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    descripcion = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Auditoria", x => x.id_auditoria);
                    table.ForeignKey(
                        name: "FK_Auditoria_Usuarios_id_usuario",
                        column: x => x.id_usuario,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Compra",
                columns: table => new
                {
                    id_compra = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    fecha_compra = table.Column<DateOnly>(type: "date", nullable: false),
                    comprobante = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    proveedor = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Compra", x => x.id_compra);
                });

            migrationBuilder.CreateTable(
                name: "MovimientoInventario",
                columns: table => new
                {
                    id_movimiento = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_insumo = table.Column<int>(type: "integer", nullable: false),
                    id_usuario = table.Column<int>(type: "integer", nullable: false),
                    fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    tipo_movimiento = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    motivo = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimientoInventario", x => x.id_movimiento);
                    table.ForeignKey(
                        name: "FK_MovimientoInventario_Insumo_id_insumo",
                        column: x => x.id_insumo,
                        principalTable: "Insumo",
                        principalColumn: "id_insumo",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimientoInventario_Usuarios_id_usuario",
                        column: x => x.id_usuario,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Promocion",
                columns: table => new
                {
                    id_promocion = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    descripcion = table.Column<string>(type: "text", nullable: true),
                    tipo_descuento = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    fecha_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_fin = table.Column<DateOnly>(type: "date", nullable: false),
                    estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Promocion", x => x.id_promocion);
                });

            migrationBuilder.CreateTable(
                name: "Reseña",
                columns: table => new
                {
                    id_reseña = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_turno = table.Column<int>(type: "integer", nullable: false),
                    calificacion = table.Column<short>(type: "smallint", nullable: false),
                    comentario = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reseña", x => x.id_reseña);
                    table.ForeignKey(
                        name: "FK_Reseña_Turnos_id_turno",
                        column: x => x.id_turno,
                        principalTable: "Turnos",
                        principalColumn: "Id_Turno",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RolClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RoleId = table.Column<int>(type: "integer", nullable: false),
                    ClaimType = table.Column<string>(type: "text", nullable: true),
                    ClaimValue = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RolClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RolClaims_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TipoEquipamiento",
                columns: table => new
                {
                    id_tipoEquipamiento = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    descripcion = table.Column<string>(type: "text", nullable: true),
                    estado_tipoEquipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TipoEquipamiento", x => x.id_tipoEquipamiento);
                });

            migrationBuilder.CreateTable(
                name: "UsuarioClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    ClaimType = table.Column<string>(type: "text", nullable: true),
                    ClaimValue = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsuarioClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UsuarioClaims_Usuarios_UserId",
                        column: x => x.UserId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UsuarioLogins",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ProviderKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "text", nullable: true),
                    UserId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsuarioLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_UsuarioLogins_Usuarios_UserId",
                        column: x => x.UserId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UsuarioRoles",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    RoleId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsuarioRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_UsuarioRoles_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UsuarioRoles_Usuarios_UserId",
                        column: x => x.UserId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UsuarioTokens",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    LoginProvider = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsuarioTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_UsuarioTokens_Usuarios_UserId",
                        column: x => x.UserId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VentaTurno",
                columns: table => new
                {
                    id_venta_turno = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_turno = table.Column<int>(type: "integer", nullable: false),
                    comprobante = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    seña = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    fecha_hora = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VentaTurno", x => x.id_venta_turno);
                    table.ForeignKey(
                        name: "FK_VentaTurno_Turnos_id_turno",
                        column: x => x.id_turno,
                        principalTable: "Turnos",
                        principalColumn: "Id_Turno",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExcepcionHorario",
                columns: table => new
                {
                    id_excepcion = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_agenda = table.Column<int>(type: "integer", nullable: false),
                    fecha_desde = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    fecha_hasta = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    motivo = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExcepcionHorario", x => x.id_excepcion);
                    table.ForeignKey(
                        name: "FK_ExcepcionHorario_AgendaPeluquero_id_agenda",
                        column: x => x.id_agenda,
                        principalTable: "AgendaPeluquero",
                        principalColumn: "id_agenda",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HorarioSemanalDetalle",
                columns: table => new
                {
                    id_horario_detalle = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_agenda = table.Column<int>(type: "integer", nullable: false),
                    tipo_turno = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    dia_semana = table.Column<short>(type: "smallint", nullable: false),
                    hora_inicio = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    hora_fin = table.Column<TimeOnly>(type: "time without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HorarioSemanalDetalle", x => x.id_horario_detalle);
                    table.ForeignKey(
                        name: "FK_HorarioSemanalDetalle_AgendaPeluquero_id_agenda",
                        column: x => x.id_agenda,
                        principalTable: "AgendaPeluquero",
                        principalColumn: "id_agenda",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClientePromocion",
                columns: table => new
                {
                    id_cliente_promocion = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_promocion = table.Column<int>(type: "integer", nullable: false),
                    id_cliente = table.Column<int>(type: "integer", nullable: false),
                    id_turno = table.Column<int>(type: "integer", nullable: true),
                    estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    anio_beneficio = table.Column<int>(type: "integer", nullable: false),
                    fecha_asignacion = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClientePromocion", x => x.id_cliente_promocion);
                    table.ForeignKey(
                        name: "FK_ClientePromocion_Clientes_id_cliente",
                        column: x => x.id_cliente,
                        principalTable: "Clientes",
                        principalColumn: "Id_cliente",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClientePromocion_Promocion_id_promocion",
                        column: x => x.id_promocion,
                        principalTable: "Promocion",
                        principalColumn: "id_promocion",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClientePromocion_Turnos_id_turno",
                        column: x => x.id_turno,
                        principalTable: "Turnos",
                        principalColumn: "Id_Turno",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PromoServicio",
                columns: table => new
                {
                    id_servicio = table.Column<int>(type: "integer", nullable: false),
                    id_promocion = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromoServicio", x => new { x.id_servicio, x.id_promocion });
                    table.ForeignKey(
                        name: "FK_PromoServicio_Promocion_id_promocion",
                        column: x => x.id_promocion,
                        principalTable: "Promocion",
                        principalColumn: "id_promocion",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromoServicio_Servicios_id_servicio",
                        column: x => x.id_servicio,
                        principalTable: "Servicios",
                        principalColumn: "Id_servicio",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Equipamiento",
                columns: table => new
                {
                    id_equipamiento = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_tipoEquipamiento = table.Column<int>(type: "integer", nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    marca = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    nro_serie = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cantidad = table.Column<int>(type: "integer", nullable: false),
                    estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipamiento", x => x.id_equipamiento);
                    table.ForeignKey(
                        name: "FK_Equipamiento_TipoEquipamiento_id_tipoEquipamiento",
                        column: x => x.id_tipoEquipamiento,
                        principalTable: "TipoEquipamiento",
                        principalColumn: "id_tipoEquipamiento",
                        onDelete: ReferentialAction.Restrict);
                });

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

            migrationBuilder.CreateTable(
                name: "LoteInsumo",
                columns: table => new
                {
                    id_lote = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_tipoInsumo = table.Column<int>(type: "integer", nullable: false),
                    id_compra = table.Column<int>(type: "integer", nullable: true),
                    nro_lote = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    fecha_ingreso = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_vencimiento = table.Column<DateOnly>(type: "date", nullable: true),
                    cantidad_envases = table.Column<int>(type: "integer", nullable: false),
                    costo_unitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoteInsumo", x => x.id_lote);
                    table.ForeignKey(
                        name: "FK_LoteInsumo_Compra_id_compra",
                        column: x => x.id_compra,
                        principalTable: "Compra",
                        principalColumn: "id_compra",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoteInsumo_TipoInsumo_id_tipoInsumo",
                        column: x => x.id_tipoInsumo,
                        principalTable: "TipoInsumo",
                        principalColumn: "id_tipoInsumo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VentaDetalle",
                columns: table => new
                {
                    id_venta_detalle = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    id_servicio = table.Column<int>(type: "integer", nullable: false),
                    id_venta_turno = table.Column<int>(type: "integer", nullable: false),
                    cantidad = table.Column<int>(type: "integer", nullable: false),
                    precio_unitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VentaDetalle", x => x.id_venta_detalle);
                    table.ForeignKey(
                        name: "FK_VentaDetalle_Servicios_id_servicio",
                        column: x => x.id_servicio,
                        principalTable: "Servicios",
                        principalColumn: "Id_servicio",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VentaDetalle_VentaTurno_id_venta_turno",
                        column: x => x.id_venta_turno,
                        principalTable: "VentaTurno",
                        principalColumn: "id_venta_turno",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_IdRol",
                table: "Usuarios",
                column: "IdRol");

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_NormalizedEmail",
                table: "Usuarios",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "UX_Usuarios_NormalizedUserName",
                table: "Usuarios",
                column: "NormalizedUserName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Turnos_id_cliente",
                table: "Turnos",
                column: "id_cliente");

            migrationBuilder.CreateIndex(
                name: "IX_ServicioInsumo_id_servicio",
                table: "ServicioInsumo",
                column: "id_servicio");

            migrationBuilder.CreateIndex(
                name: "UX_Roles_NormalizedName",
                table: "Roles",
                column: "NormalizedName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Insumo_id_lote",
                table: "Insumo",
                column: "id_lote");

            migrationBuilder.CreateIndex(
                name: "IX_AgendaPeluquero_id_peluquero",
                table: "AgendaPeluquero",
                column: "id_peluquero");

            migrationBuilder.CreateIndex(
                name: "IX_Auditoria_id_usuario",
                table: "Auditoria",
                column: "id_usuario");

            migrationBuilder.CreateIndex(
                name: "IX_ClientePromocion_id_cliente",
                table: "ClientePromocion",
                column: "id_cliente");

            migrationBuilder.CreateIndex(
                name: "IX_ClientePromocion_id_promocion",
                table: "ClientePromocion",
                column: "id_promocion");

            migrationBuilder.CreateIndex(
                name: "IX_ClientePromocion_id_turno",
                table: "ClientePromocion",
                column: "id_turno");

            migrationBuilder.CreateIndex(
                name: "IX_Equipamiento_id_tipoEquipamiento",
                table: "Equipamiento",
                column: "id_tipoEquipamiento");

            migrationBuilder.CreateIndex(
                name: "IX_ExcepcionHorario_id_agenda",
                table: "ExcepcionHorario",
                column: "id_agenda");

            migrationBuilder.CreateIndex(
                name: "IX_HorarioSemanalDetalle_id_agenda",
                table: "HorarioSemanalDetalle",
                column: "id_agenda");

            migrationBuilder.CreateIndex(
                name: "IX_LoteInsumo_id_compra",
                table: "LoteInsumo",
                column: "id_compra");

            migrationBuilder.CreateIndex(
                name: "IX_LoteInsumo_id_tipoInsumo",
                table: "LoteInsumo",
                column: "id_tipoInsumo");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientoInventario_id_insumo",
                table: "MovimientoInventario",
                column: "id_insumo");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientoInventario_id_usuario",
                table: "MovimientoInventario",
                column: "id_usuario");

            migrationBuilder.CreateIndex(
                name: "IX_PromoServicio_id_promocion",
                table: "PromoServicio",
                column: "id_promocion");

            migrationBuilder.CreateIndex(
                name: "IX_Reseña_id_turno",
                table: "Reseña",
                column: "id_turno");

            migrationBuilder.CreateIndex(
                name: "IX_RolClaims_RoleId",
                table: "RolClaims",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_ServicioTipoEquipamiento_id_tipoEquipamiento",
                table: "ServicioTipoEquipamiento",
                column: "id_tipoEquipamiento");

            migrationBuilder.CreateIndex(
                name: "IX_UsuarioClaims_UserId",
                table: "UsuarioClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UsuarioLogins_UserId",
                table: "UsuarioLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UsuarioRoles_RoleId",
                table: "UsuarioRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_VentaDetalle_id_servicio",
                table: "VentaDetalle",
                column: "id_servicio");

            migrationBuilder.CreateIndex(
                name: "IX_VentaDetalle_id_venta_turno",
                table: "VentaDetalle",
                column: "id_venta_turno");

            migrationBuilder.CreateIndex(
                name: "IX_VentaTurno_id_turno",
                table: "VentaTurno",
                column: "id_turno");

            migrationBuilder.AddForeignKey(
                name: "FK_Clientes_Usuarios_UsuarioId",
                table: "Clientes",
                column: "UsuarioId",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Insumo_LoteInsumo_id_lote",
                table: "Insumo",
                column: "id_lote",
                principalTable: "LoteInsumo",
                principalColumn: "id_lote",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Peluqueros_Usuarios_UsuarioId",
                table: "Peluqueros",
                column: "UsuarioId",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ServicioInsumo_Servicios_id_servicio",
                table: "ServicioInsumo",
                column: "id_servicio",
                principalTable: "Servicios",
                principalColumn: "Id_servicio",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ServicioInsumo_TipoInsumo_id_tipoInsumo",
                table: "ServicioInsumo",
                column: "id_tipoInsumo",
                principalTable: "TipoInsumo",
                principalColumn: "id_tipoInsumo",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TurnoDetalles_Peluqueros_Id_Peluquero",
                table: "TurnoDetalles",
                column: "Id_Peluquero",
                principalTable: "Peluqueros",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TurnoDetalles_Servicios_Id_Servicio",
                table: "TurnoDetalles",
                column: "Id_Servicio",
                principalTable: "Servicios",
                principalColumn: "Id_servicio",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TurnoDetalles_Turnos_Id_Turno",
                table: "TurnoDetalles",
                column: "Id_Turno",
                principalTable: "Turnos",
                principalColumn: "Id_Turno",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Turnos_Clientes_id_cliente",
                table: "Turnos",
                column: "id_cliente",
                principalTable: "Clientes",
                principalColumn: "Id_cliente",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Usuarios_Roles_IdRol",
                table: "Usuarios",
                column: "IdRol",
                principalTable: "Roles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Clientes_Usuarios_UsuarioId",
                table: "Clientes");

            migrationBuilder.DropForeignKey(
                name: "FK_Insumo_LoteInsumo_id_lote",
                table: "Insumo");

            migrationBuilder.DropForeignKey(
                name: "FK_Peluqueros_Usuarios_UsuarioId",
                table: "Peluqueros");

            migrationBuilder.DropForeignKey(
                name: "FK_ServicioInsumo_Servicios_id_servicio",
                table: "ServicioInsumo");

            migrationBuilder.DropForeignKey(
                name: "FK_ServicioInsumo_TipoInsumo_id_tipoInsumo",
                table: "ServicioInsumo");

            migrationBuilder.DropForeignKey(
                name: "FK_TurnoDetalles_Peluqueros_Id_Peluquero",
                table: "TurnoDetalles");

            migrationBuilder.DropForeignKey(
                name: "FK_TurnoDetalles_Servicios_Id_Servicio",
                table: "TurnoDetalles");

            migrationBuilder.DropForeignKey(
                name: "FK_TurnoDetalles_Turnos_Id_Turno",
                table: "TurnoDetalles");

            migrationBuilder.DropForeignKey(
                name: "FK_Turnos_Clientes_id_cliente",
                table: "Turnos");

            migrationBuilder.DropForeignKey(
                name: "FK_Usuarios_Roles_IdRol",
                table: "Usuarios");

            migrationBuilder.DropTable(
                name: "Auditoria");

            migrationBuilder.DropTable(
                name: "ClientePromocion");

            migrationBuilder.DropTable(
                name: "Equipamiento");

            migrationBuilder.DropTable(
                name: "ExcepcionHorario");

            migrationBuilder.DropTable(
                name: "HorarioSemanalDetalle");

            migrationBuilder.DropTable(
                name: "LoteInsumo");

            migrationBuilder.DropTable(
                name: "MovimientoInventario");

            migrationBuilder.DropTable(
                name: "PromoServicio");

            migrationBuilder.DropTable(
                name: "Reseña");

            migrationBuilder.DropTable(
                name: "RolClaims");

            migrationBuilder.DropTable(
                name: "ServicioTipoEquipamiento");

            migrationBuilder.DropTable(
                name: "UsuarioClaims");

            migrationBuilder.DropTable(
                name: "UsuarioLogins");

            migrationBuilder.DropTable(
                name: "UsuarioRoles");

            migrationBuilder.DropTable(
                name: "UsuarioTokens");

            migrationBuilder.DropTable(
                name: "VentaDetalle");

            migrationBuilder.DropTable(
                name: "AgendaPeluquero");

            migrationBuilder.DropTable(
                name: "Compra");

            migrationBuilder.DropTable(
                name: "TipoInsumo");

            migrationBuilder.DropTable(
                name: "Promocion");

            migrationBuilder.DropTable(
                name: "TipoEquipamiento");

            migrationBuilder.DropTable(
                name: "VentaTurno");

            migrationBuilder.DropIndex(
                name: "IX_Usuarios_IdRol",
                table: "Usuarios");

            migrationBuilder.DropIndex(
                name: "IX_Usuarios_NormalizedEmail",
                table: "Usuarios");

            migrationBuilder.DropIndex(
                name: "UX_Usuarios_NormalizedUserName",
                table: "Usuarios");

            migrationBuilder.DropIndex(
                name: "IX_Turnos_id_cliente",
                table: "Turnos");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ServicioInsumo",
                table: "ServicioInsumo");

            migrationBuilder.DropIndex(
                name: "IX_ServicioInsumo_id_servicio",
                table: "ServicioInsumo");

            migrationBuilder.DropIndex(
                name: "UX_Roles_NormalizedName",
                table: "Roles");

            migrationBuilder.DropIndex(
                name: "IX_Insumo_id_lote",
                table: "Insumo");

            migrationBuilder.DropColumn(
                name: "dni",
                table: "Usuarios");

            migrationBuilder.DropColumn(
                name: "fotoPerfil",
                table: "Usuarios");

            migrationBuilder.DropColumn(
                name: "id_cliente",
                table: "Turnos");

            migrationBuilder.DropColumn(
                name: "observacion",
                table: "Turnos");

            migrationBuilder.DropColumn(
                name: "estado",
                table: "Servicios");

            migrationBuilder.DropColumn(
                name: "cantidad_estimada",
                table: "ServicioInsumo");

            migrationBuilder.DropColumn(
                name: "comision",
                table: "Peluqueros");

            migrationBuilder.DropColumn(
                name: "fecha_contratacion",
                table: "Peluqueros");

            migrationBuilder.DropColumn(
                name: "cantidad_restante",
                table: "Insumo");

            migrationBuilder.DropColumn(
                name: "estado",
                table: "Insumo");

            migrationBuilder.DropColumn(
                name: "fecha_apertura",
                table: "Insumo");

            migrationBuilder.DropColumn(
                name: "fecha_nacimiento",
                table: "Clientes");

            migrationBuilder.RenameColumn(
                name: "id_servicio",
                table: "ServicioInsumo",
                newName: "Id_Servicio");

            migrationBuilder.RenameColumn(
                name: "id_tipoInsumo",
                table: "ServicioInsumo",
                newName: "Id_Insumo");

            migrationBuilder.DropColumn(
                name: "descripcion",
                table: "Peluqueros");

            migrationBuilder.DropColumn(
                name: "id_lote",
                table: "Insumo");

            migrationBuilder.AddColumn<string>(
                name: "Email",
                table: "Peluqueros",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "stock_minimo",
                table: "Insumo",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<string>(
                name: "UserName",
                table: "Usuarios",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Telefono",
                table: "Usuarios",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "NormalizedUserName",
                table: "Usuarios",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "NormalizedEmail",
                table: "Usuarios",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Nombre",
                table: "Usuarios",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<bool>(
                name: "Estado",
                table: "Usuarios",
                type: "boolean",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30);

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Usuarios",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Apellido",
                table: "Usuarios",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<TimeSpan>(
                name: "Hora_Inicio",
                table: "Turnos",
                type: "interval",
                nullable: false,
                oldClrType: typeof(TimeOnly),
                oldType: "time without time zone");

            migrationBuilder.AlterColumn<TimeSpan>(
                name: "Hora_Fin",
                table: "Turnos",
                type: "interval",
                nullable: false,
                oldClrType: typeof(TimeOnly),
                oldType: "time without time zone");

            migrationBuilder.AlterColumn<DateTime>(
                name: "Fecha",
                table: "Turnos",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.AlterColumn<string>(
                name: "Estado",
                table: "Turnos",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30);

            migrationBuilder.AlterColumn<int>(
                name: "Id_Peluquero",
                table: "TurnoDetalles",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer")
                .Annotation("Relational:ColumnOrder", 2);

            migrationBuilder.AlterColumn<int>(
                name: "Id_Servicio",
                table: "TurnoDetalles",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer")
                .Annotation("Relational:ColumnOrder", 1);

            migrationBuilder.AlterColumn<int>(
                name: "Id_Turno",
                table: "TurnoDetalles",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer")
                .Annotation("Relational:ColumnOrder", 0);

            migrationBuilder.AlterColumn<decimal>(
                name: "Precio",
                table: "Servicios",
                type: "numeric",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,2)",
                oldPrecision: 14,
                oldScale: 2);

            migrationBuilder.AlterColumn<string>(
                name: "NormalizedName",
                table: "Roles",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Roles",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Descripcion",
                table: "Roles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Descripcion",
                table: "Permisos",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Activo",
                table: "Peluqueros",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Apellido",
                table: "Peluqueros",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Nombre",
                table: "Peluqueros",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Telefono",
                table: "Peluqueros",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "cantidad",
                table: "Insumo",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "descripcion",
                table: "Insumo",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "fecha_ultima_reposicion",
                table: "Insumo",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "fecha_vencimiento",
                table: "Insumo",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nombre",
                table: "Insumo",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "unidad_medida",
                table: "Insumo",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<int>(
                name: "UsuarioId",
                table: "Clientes",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<string>(
                name: "Apellido",
                table: "Clientes",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "DNI",
                table: "Clientes",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Email",
                table: "Clientes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Nombre",
                table: "Clientes",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Telefono",
                table: "Clientes",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ServicioInsumo",
                table: "ServicioInsumo",
                columns: new[] { "Id_Servicio", "Id_Insumo" });

            migrationBuilder.CreateTable(
                name: "AspNetRoles",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "text", nullable: true),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    NormalizedName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUsers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "integer", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "text", nullable: true),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    EmailConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    LockoutEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    NormalizedEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    NormalizedUserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    PasswordHash = table.Column<string>(type: "text", nullable: true),
                    PhoneNumber = table.Column<string>(type: "text", nullable: true),
                    PhoneNumberConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    SecurityStamp = table.Column<string>(type: "text", nullable: true),
                    TwoFactorEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    UserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUsers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TurnoClientes",
                columns: table => new
                {
                    Id_cliente = table.Column<int>(type: "integer", nullable: false),
                    Id_turno = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TurnoClientes", x => new { x.Id_cliente, x.Id_turno });
                    table.ForeignKey(
                        name: "FK_TurnoClientes_Clientes_Id_cliente",
                        column: x => x.Id_cliente,
                        principalTable: "Clientes",
                        principalColumn: "Id_cliente",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TurnoClientes_Turnos_Id_turno",
                        column: x => x.Id_turno,
                        principalTable: "Turnos",
                        principalColumn: "Id_Turno",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetRoleClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClaimType = table.Column<string>(type: "text", nullable: true),
                    ClaimValue = table.Column<string>(type: "text", nullable: true),
                    RoleId = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClaimType = table.Column<string>(type: "text", nullable: true),
                    ClaimValue = table.Column<string>(type: "text", nullable: true),
                    UserId = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserLogins",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ProviderKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "text", nullable: true),
                    UserId = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserRoles",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "text", nullable: false),
                    RoleId = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserTokens",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "text", nullable: false),
                    LoginProvider = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_IdRol",
                table: "Usuarios",
                column: "IdRol",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServicioInsumo_Id_Insumo",
                table: "ServicioInsumo",
                column: "Id_Insumo");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoleClaims_RoleId",
                table: "AspNetRoleClaims",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "RoleNameIndex",
                table: "AspNetRoles",
                column: "NormalizedName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId",
                table: "AspNetUserClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserLogins_UserId",
                table: "AspNetUserLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserRoles_RoleId",
                table: "AspNetUserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                table: "AspNetUsers",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                table: "AspNetUsers",
                column: "NormalizedUserName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TurnoClientes_Id_turno",
                table: "TurnoClientes",
                column: "Id_turno");

            migrationBuilder.AddForeignKey(
                name: "FK_Clientes_Usuarios_UsuarioId",
                table: "Clientes",
                column: "UsuarioId",
                principalTable: "Usuarios",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Peluqueros_Usuarios_UsuarioId",
                table: "Peluqueros",
                column: "UsuarioId",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ServicioInsumo_Insumo_Id_Insumo",
                table: "ServicioInsumo",
                column: "Id_Insumo",
                principalTable: "Insumo",
                principalColumn: "id_insumo",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ServicioInsumo_Servicios_Id_Servicio",
                table: "ServicioInsumo",
                column: "Id_Servicio",
                principalTable: "Servicios",
                principalColumn: "Id_servicio",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_TurnoDetalles_Clientes_Id_Servicio",
                table: "TurnoDetalles",
                column: "Id_Servicio",
                principalTable: "Clientes",
                principalColumn: "Id_cliente",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_TurnoDetalles_Peluqueros_Id_Peluquero",
                table: "TurnoDetalles",
                column: "Id_Peluquero",
                principalTable: "Peluqueros",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_TurnoDetalles_Turnos_Id_Turno",
                table: "TurnoDetalles",
                column: "Id_Turno",
                principalTable: "Turnos",
                principalColumn: "Id_Turno",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Usuarios_Roles_IdRol",
                table: "Usuarios",
                column: "IdRol",
                principalTable: "Roles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
