using System.Reflection;
using System.Security.Claims;
using HairApp.Controllers;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using HairApp.Security;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HairApp.Tests
{
    public class InventarioDatabaseFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_inventario;Username=postgres;Password=postgres;Include Error Detail=true";

        public const string DevReadOnlyConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_db;Username=postgres;Password=postgres";

        public int AdminUserId { get; private set; }
        public int AdminRoleId { get; private set; }

        private ServiceProvider? _testProvider;

        public ApplicationDbContext CreateTestContext()
        {
            if (TestConnectionString.Contains("Database=HairApp_db", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Seguridad: las pruebas de escritura no deben apuntar a HairApp_db.");

            if (_testProvider == null)
            {
                var services = new ServiceCollection();
                services.AddLogging();
                services.AddDbContext<ApplicationDbContext>(opt => opt.UseNpgsql(TestConnectionString));
                // Misma longitud de claves Identity (128) que AddDefaultIdentity en Program.cs
                services.AddIdentityCore<Usuario>(o => o.Stores.MaxLengthForKeys = 128)
                    .AddRoles<Rol>()
                    .AddEntityFrameworkStores<ApplicationDbContext>();
                _testProvider = services.BuildServiceProvider();
            }

            var scope = _testProvider.CreateScope();
            return scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        }

        public ApplicationDbContext CreateDevReadOnlyContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(DevReadOnlyConnectionString)
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
                .Options;
            return new ApplicationDbContext(options);
        }

        public async Task InitializeAsync()
        {
            await using var context = CreateTestContext();
            await context.Database.EnsureDeletedAsync();
            await context.Database.MigrateAsync();

            var rolAdmin = new Rol
            {
                Name = NombresRol.Administrador,
                NormalizedName = NombresRol.Administrador.ToUpperInvariant(),
                Descripcion = "Administrador de pruebas",
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };
            context.Roles.Add(rolAdmin);
            await context.SaveChangesAsync();
            AdminRoleId = rolAdmin.Id;

            var adminUser = new Usuario
            {
                Nombre = "Admin",
                Apellido = "Pruebas",
                UserName = "admin.test@hairapp.local",
                NormalizedUserName = "ADMIN.TEST@HAIRAPP.LOCAL",
                Email = "admin.test@hairapp.local",
                NormalizedEmail = "ADMIN.TEST@HAIRAPP.LOCAL",
                Estado = EstadosRegistro.Activo,
                IdRol = AdminRoleId,
                SecurityStamp = Guid.NewGuid().ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };
            context.Usuarios.Add(adminUser);
            await context.SaveChangesAsync();
            AdminUserId = adminUser.Id;
        }

        public async Task DisposeAsync()
        {
            await using (var context = CreateTestContext())
            {
                await context.Database.EnsureDeletedAsync();
            }
            if (_testProvider != null)
            {
                await _testProvider.DisposeAsync();
            }
        }
    }

    public class InventarioIntegrationTests : IClassFixture<InventarioDatabaseFixture>
    {
        private readonly InventarioDatabaseFixture _fixture;

        public InventarioIntegrationTests(InventarioDatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task Escenario1_TipoInsumo_RegistrarModificarDuplicidadYBajaLogica()
        {
            await using var ctx = _fixture.CreateTestContext();
            var auditoria = new AuditoriaService(ctx);
            var svc = new TipoInsumoService(ctx, auditoria);

            var alta = await svc.CrearConAuditoriaAsync(new TipoInsumo
            {
                Nombre = "Tinte Profesional 7.1",
                Marca = "Loreal",
                UnidadMedida = "g",
                ContenidoNeto = 60m,
                StockMinimo = 5,
                EstadoTipoInsumo = EstadosRegistro.Activo
            }, _fixture.AdminUserId);

            Assert.True(alta.Succeeded, alta.Message);
            Assert.NotNull(alta.Data);

            // Validación de duplicidad (mismo nombre, marca y contenido neto)
            var duplicado = await svc.CrearConAuditoriaAsync(new TipoInsumo
            {
                Nombre = "  tinte profesional 7.1 ",
                Marca = "LOREAL",
                UnidadMedida = "g",
                ContenidoNeto = 60m,
                StockMinimo = 3
            }, _fixture.AdminUserId);

            Assert.False(duplicado.Succeeded);
            Assert.Contains("Ya existe un producto registrado", duplicado.Message);

            // Modificación válida
            var mod = await svc.ActualizarConAuditoriaAsync(new TipoInsumo
            {
                IdTipoInsumo = alta.Data!.IdTipoInsumo,
                Nombre = "Tinte Profesional 7.1 Ceniza",
                Marca = "Loreal",
                UnidadMedida = "g",
                ContenidoNeto = 60m,
                StockMinimo = 8,
                EstadoTipoInsumo = EstadosRegistro.Activo
            }, _fixture.AdminUserId);

            Assert.True(mod.Succeeded, mod.Message);
            Assert.Equal(8, mod.Data!.StockMinimo);

            // Baja lógica
            var baja = await svc.CambiarEstadoAsync(alta.Data.IdTipoInsumo, EstadosRegistro.Inactivo, _fixture.AdminUserId);
            Assert.True(baja.Succeeded, baja.Message);

            var enBd = await ctx.TiposInsumo.AsNoTracking().FirstAsync(t => t.IdTipoInsumo == alta.Data.IdTipoInsumo);
            Assert.Equal(EstadosRegistro.Inactivo, enBd.EstadoTipoInsumo);

            var auditorias = await ctx.Auditorias.AsNoTracking()
                .Where(a => a.EntidadAfectada == "TipoInsumo" && a.IdUsuario == _fixture.AdminUserId)
                .ToListAsync();
            Assert.Contains(auditorias, a => a.TipoAccion == "Alta");
            Assert.Contains(auditorias, a => a.TipoAccion == "Modificacion");
            Assert.Contains(auditorias, a => a.TipoAccion == "Baja");
        }

        [Fact]
        public async Task Escenario2_Consultar21TiposMigrados_SoloLecturaEnHairAppDb()
        {
            await using var devCtx = _fixture.CreateDevReadOnlyContext();
            var svc = new TipoInsumoService(devCtx, new AuditoriaService(devCtx));

            var activos = await svc.ObtenerActivosAsync();
            var listado = await svc.BuscarAsync(new TipoInsumoFiltroDto
            {
                Estado = EstadosRegistro.Activo,
                CantidadPorPagina = 50
            });

            Assert.Equal(21, activos.Count);
            Assert.Equal(21, listado.TotalCount);
            Assert.Contains(activos, t => t.Nombre == "Shampoo Neutro 5L");
        }

        [Fact]
        public async Task Escenario3_LoteInsumo_RegistrarCompraYLoteDe12_Genera12InsumosYMovimientos()
        {
            await using var ctx = _fixture.CreateTestContext();
            var auditoria = new AuditoriaService(ctx);
            var tipoSvc = new TipoInsumoService(ctx, auditoria);
            var invSvc = new InventarioService(ctx, auditoria);

            var tipoRes = await tipoSvc.CrearConAuditoriaAsync(new TipoInsumo
            {
                Nombre = "Shampoo Keratina 1L",
                Marca = "Alfaparf",
                UnidadMedida = "ml",
                ContenidoNeto = 1000m,
                StockMinimo = 3
            }, _fixture.AdminUserId);
            Assert.True(tipoRes.Succeeded);
            var tipo = tipoRes.Data!;

            var hoy = DateOnly.FromDateTime(DateTime.Today);

            // No debe permitir lote vencido
            var vencidoRes = await invSvc.RegistrarIngresoLoteAsync(new RegistrarLoteDto
            {
                IdTipoInsumo = tipo.IdTipoInsumo,
                FechaCompra = hoy,
                Proveedor = "Distribuidora Norte",
                FechaIngreso = hoy,
                FechaVencimiento = hoy.AddDays(-1),
                CantidadEnvases = 12,
                CostoUnitario = 1500m
            }, _fixture.AdminUserId);
            Assert.False(vencidoRes.Succeeded);

            // Registro válido de compra + lote de 12 envases
            var loteRes = await invSvc.RegistrarIngresoLoteAsync(new RegistrarLoteDto
            {
                IdTipoInsumo = tipo.IdTipoInsumo,
                FechaCompra = hoy,
                Proveedor = "Distribuidora Norte",
                Comprobante = "FC-A-000123",
                NroLote = "LOT-2026-12",
                FechaIngreso = hoy,
                FechaVencimiento = hoy.AddMonths(12),
                CantidadEnvases = 12,
                CostoUnitario = 1500m
            }, _fixture.AdminUserId);

            Assert.True(loteRes.Succeeded, loteRes.Message);
            var lote = loteRes.Data!;
            Assert.True(lote.IdCompra > 0);
            Assert.Equal(12, lote.CantidadEnvases);

            var insumosDelLote = await ctx.Insumos.AsNoTracking()
                .Where(i => i.IdLote == lote.IdLote)
                .ToListAsync();
            Assert.Equal(12, insumosDelLote.Count);
            Assert.All(insumosDelLote, ins =>
            {
                Assert.Equal(EstadosInsumo.Cerrado, ins.Estado);
                Assert.Equal(1000m, ins.CantidadRestante);
                Assert.Null(ins.FechaApertura);
            });

            var idsInsumos = insumosDelLote.Select(i => i.IdInsumo).ToList();
            var movsIngreso = await ctx.MovimientosInventario.AsNoTracking()
                .Where(m => idsInsumos.Contains(m.IdInsumo) && m.TipoMovimiento == TiposMovimientoInventario.Ingreso)
                .ToListAsync();
            Assert.Equal(12, movsIngreso.Count);

            var existencias = await invSvc.ConsultarExistenciasAsync(search: "Keratina");
            var ex = Assert.Single(existencias);
            Assert.Equal(12, ex.EnvasesDisponibles);
            Assert.Equal(12, ex.EnvasesCerrados);
            Assert.Equal(12000m, ex.CantidadTotalRestante);
            Assert.False(ex.BajoStock);
        }

        [Fact]
        public async Task Escenario4_InsumoIndividual_DarAlta_CreaCompraLoteCantidad1EInsumo()
        {
            await using var ctx = _fixture.CreateTestContext();
            var auditoria = new AuditoriaService(ctx);
            var tipoSvc = new TipoInsumoService(ctx, auditoria);
            var invSvc = new InventarioService(ctx, auditoria);

            var tipoRes = await tipoSvc.CrearConAuditoriaAsync(new TipoInsumo
            {
                Nombre = "Ampolla Nutritiva",
                Marca = "Kérastase",
                UnidadMedida = "ml",
                ContenidoNeto = 20m,
                StockMinimo = 2
            }, _fixture.AdminUserId);
            var tipo = tipoRes.Data!;
            var hoy = DateOnly.FromDateTime(DateTime.Today);

            var altaRes = await invSvc.DarAltaInsumoIndividualAsync(new AltaInsumoIndividualDto
            {
                IdTipoInsumo = tipo.IdTipoInsumo,
                CantidadRestante = 20m,
                Estado = EstadosInsumo.Cerrado,
                NroLote = "IND-001",
                FechaCompra = hoy,
                FechaIngreso = hoy,
                FechaVencimiento = hoy.AddMonths(6),
                CostoUnitario = 2400m,
                Proveedor = "Casa Central",
                Comprobante = "TK-9981"
            }, _fixture.AdminUserId);

            Assert.True(altaRes.Succeeded, altaRes.Message);
            var insumo = altaRes.Data!;

            var lote = await ctx.LotesInsumo.AsNoTracking()
                .Include(l => l.Compra)
                .FirstOrDefaultAsync(l => l.IdLote == insumo.IdLote);
            Assert.NotNull(lote);
            Assert.Equal(1, lote!.CantidadEnvases);
            Assert.Equal(tipo.IdTipoInsumo, lote.IdTipoInsumo);
            Assert.NotNull(lote.Compra);
            Assert.Equal(2400m, lote.Compra!.Total);
            Assert.Equal("Casa Central", lote.Compra.Proveedor);

            var mov = await ctx.MovimientosInventario.AsNoTracking()
                .FirstOrDefaultAsync(m => m.IdInsumo == insumo.IdInsumo);
            Assert.NotNull(mov);
            Assert.Equal(TiposMovimientoInventario.Ingreso, mov!.TipoMovimiento);
            Assert.Equal(20m, mov.Cantidad);
        }

        [Fact]
        public async Task Escenario5_Movimientos_ConsumoAjustesYBaja_ActualizaCantidadYRechazaInvalidos()
        {
            await using var ctx = _fixture.CreateTestContext();
            var auditoria = new AuditoriaService(ctx);
            var tipoSvc = new TipoInsumoService(ctx, auditoria);
            var invSvc = new InventarioService(ctx, auditoria);

            var tipo = (await tipoSvc.CrearConAuditoriaAsync(new TipoInsumo
            {
                Nombre = "Oxidante 20 Vol",
                Marca = "Silkey",
                UnidadMedida = "ml",
                ContenidoNeto = 500m,
                StockMinimo = 1
            }, _fixture.AdminUserId)).Data!;

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var insumo = (await invSvc.DarAltaInsumoIndividualAsync(new AltaInsumoIndividualDto
            {
                IdTipoInsumo = tipo.IdTipoInsumo,
                CantidadRestante = 500m,
                FechaCompra = hoy,
                FechaIngreso = hoy,
                CostoUnitario = 900m
            }, _fixture.AdminUserId)).Data!;

            // Consumo válido de 150 ml
            var c1 = await invSvc.RegistrarMovimientoAsync(new RegistrarMovimientoDto
            {
                IdInsumo = insumo.IdInsumo,
                TipoMovimiento = TiposMovimientoInventario.Consumo,
                Cantidad = 150m,
                Motivo = "Coloración turno"
            }, _fixture.AdminUserId);
            Assert.True(c1.Succeeded, c1.Message);

            var enBd = await ctx.Insumos.AsNoTracking().FirstAsync(i => i.IdInsumo == insumo.IdInsumo);
            Assert.Equal(350m, enBd.CantidadRestante);
            Assert.Equal(EstadosInsumo.Abierto, enBd.Estado);
            Assert.NotNull(enBd.FechaApertura);

            // Rechazar consumo superior a existencias y cantidad negativa
            var cExceso = await invSvc.RegistrarMovimientoAsync(new RegistrarMovimientoDto
            {
                IdInsumo = insumo.IdInsumo,
                TipoMovimiento = TiposMovimientoInventario.Consumo,
                Cantidad = 400m
            }, _fixture.AdminUserId);
            Assert.False(cExceso.Succeeded);

            var cNegativo = await invSvc.RegistrarMovimientoAsync(new RegistrarMovimientoDto
            {
                IdInsumo = insumo.IdInsumo,
                TipoMovimiento = TiposMovimientoInventario.Consumo,
                Cantidad = -25m
            }, _fixture.AdminUserId);
            Assert.False(cNegativo.Succeeded);

            // Ajuste positivo (+50) y ajuste negativo (-100)
            var ajPos = await invSvc.RegistrarMovimientoAsync(new RegistrarMovimientoDto
            {
                IdInsumo = insumo.IdInsumo,
                TipoMovimiento = TiposMovimientoInventario.AjustePositivo,
                Cantidad = 50m,
                Motivo = "Corrección de medición"
            }, _fixture.AdminUserId);
            Assert.True(ajPos.Succeeded, ajPos.Message);

            var ajNeg = await invSvc.RegistrarMovimientoAsync(new RegistrarMovimientoDto
            {
                IdInsumo = insumo.IdInsumo,
                TipoMovimiento = TiposMovimientoInventario.AjusteNegativo,
                Cantidad = 100m,
                Motivo = "Derrame accidental"
            }, _fixture.AdminUserId);
            Assert.True(ajNeg.Succeeded, ajNeg.Message);

            // Consumo del saldo restante (300 ml) -> debe pasar a Agotado
            var cFinal = await invSvc.RegistrarMovimientoAsync(new RegistrarMovimientoDto
            {
                IdInsumo = insumo.IdInsumo,
                TipoMovimiento = TiposMovimientoInventario.Consumo,
                Cantidad = 300m,
                Motivo = "Consumo total"
            }, _fixture.AdminUserId);
            Assert.True(cFinal.Succeeded, cFinal.Message);

            enBd = await ctx.Insumos.AsNoTracking().FirstAsync(i => i.IdInsumo == insumo.IdInsumo);
            Assert.Equal(0m, enBd.CantidadRestante);
            Assert.Equal(EstadosInsumo.Agotado, enBd.Estado);

            // Baja lógica sobre otro envase
            var otro = (await invSvc.DarAltaInsumoIndividualAsync(new AltaInsumoIndividualDto
            {
                IdTipoInsumo = tipo.IdTipoInsumo,
                CantidadRestante = 500m,
                FechaCompra = hoy,
                FechaIngreso = hoy,
                CostoUnitario = 900m
            }, _fixture.AdminUserId)).Data!;

            var baja = await invSvc.DarDeBajaInsumoAsync(otro.IdInsumo, "Envase roto", _fixture.AdminUserId);
            Assert.True(baja.Succeeded, baja.Message);

            var otroBd = await ctx.Insumos.AsNoTracking().FirstAsync(i => i.IdInsumo == otro.IdInsumo);
            Assert.Equal(0m, otroBd.CantidadRestante);
            Assert.Equal(EstadosInsumo.Inactivo, otroBd.Estado);
        }

        [Fact]
        public async Task Escenario6_TransaccionesCompuestas_ErrorRevierteTodosLosCambios()
        {
            await using var ctx = _fixture.CreateTestContext();
            var auditoria = new AuditoriaService(ctx);
            var tipoSvc = new TipoInsumoService(ctx, auditoria);
            var invSvc = new InventarioService(ctx, auditoria);

            var tipo = (await tipoSvc.CrearConAuditoriaAsync(new TipoInsumo
            {
                Nombre = "Producto Rollback Test",
                Marca = "TestBrand",
                UnidadMedida = "ml",
                ContenidoNeto = 250m,
                StockMinimo = 1
            }, _fixture.AdminUserId)).Data!;

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var comprasAntes = await ctx.Compras.CountAsync();
            var lotesAntes = await ctx.LotesInsumo.CountAsync();
            var insumosAntes = await ctx.Insumos.CountAsync();
            var movsAntes = await ctx.MovimientosInventario.CountAsync();

            // 1. Fallo por FK inválida de usuario (999999) durante ingreso de lote:
            // Compra, LoteInsumo e Insumo ya insertados antes del movimiento deben revertirse por rollback.
            var failLote = await invSvc.RegistrarIngresoLoteAsync(new RegistrarLoteDto
            {
                IdTipoInsumo = tipo.IdTipoInsumo,
                FechaCompra = hoy,
                FechaIngreso = hoy,
                CantidadEnvases = 5,
                CostoUnitario = 500m
            }, idUsuario: 999999);

            Assert.False(failLote.Succeeded);
            Assert.Equal(comprasAntes, await ctx.Compras.CountAsync());
            Assert.Equal(lotesAntes, await ctx.LotesInsumo.CountAsync());
            Assert.Equal(insumosAntes, await ctx.Insumos.CountAsync());
            Assert.Equal(movsAntes, await ctx.MovimientosInventario.CountAsync());

            // 2. Fallo por FK inválida durante alta individual
            var failIndiv = await invSvc.DarAltaInsumoIndividualAsync(new AltaInsumoIndividualDto
            {
                IdTipoInsumo = tipo.IdTipoInsumo,
                CantidadRestante = 250m,
                FechaCompra = hoy,
                FechaIngreso = hoy,
                CostoUnitario = 500m
            }, idUsuario: 999999);

            Assert.False(failIndiv.Succeeded);
            Assert.Equal(comprasAntes, await ctx.Compras.CountAsync());
            Assert.Equal(lotesAntes, await ctx.LotesInsumo.CountAsync());
            Assert.Equal(insumosAntes, await ctx.Insumos.CountAsync());
            Assert.Equal(movsAntes, await ctx.MovimientosInventario.CountAsync());

            // 3. Fallo durante movimiento: el saldo del insumo no debe quedar descontado si falla el movimiento/auditoría
            var okIndiv = await invSvc.DarAltaInsumoIndividualAsync(new AltaInsumoIndividualDto
            {
                IdTipoInsumo = tipo.IdTipoInsumo,
                CantidadRestante = 250m,
                FechaCompra = hoy,
                FechaIngreso = hoy,
                CostoUnitario = 500m
            }, _fixture.AdminUserId);
            Assert.True(okIndiv.Succeeded);
            var idIns = okIndiv.Data!.IdInsumo;
            var movsTrasAlta = await ctx.MovimientosInventario.CountAsync();

            var failMov = await invSvc.RegistrarMovimientoAsync(new RegistrarMovimientoDto
            {
                IdInsumo = idIns,
                TipoMovimiento = TiposMovimientoInventario.Consumo,
                Cantidad = 100m,
                Motivo = "Consumo fallido"
            }, idUsuario: 999999);

            Assert.False(failMov.Succeeded);
            Assert.Equal(movsTrasAlta, await ctx.MovimientosInventario.CountAsync());
            var insBd = await ctx.Insumos.AsNoTracking().FirstAsync(i => i.IdInsumo == idIns);
            Assert.Equal(250m, insBd.CantidadRestante);
            Assert.Equal(EstadosInsumo.Cerrado, insBd.Estado);
        }

        [Fact]
        public async Task Escenario7_Permisos_OperacionesAdministrativasRequierenAdministradorOPermisoInventario()
        {
            // 1. Verificar atributo [Authorize(Policy = "GestionInventario")] en InsumosController
            var authorizeAttr = typeof(InsumosController).GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(authorizeAttr);
            Assert.Equal(PermisosSistema.PolicyGestionInventario, authorizeAttr!.Policy);

            await using var ctx = _fixture.CreateTestContext();

            // Configurar Identity real en memoria DI apuntando a HairApp_test_inventario para probar PermisoService
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<ApplicationDbContext>(opt => opt.UseNpgsql(InventarioDatabaseFixture.TestConnectionString));
            services.AddIdentityCore<Usuario>(o => o.Stores.MaxLengthForKeys = 128)
                .AddRoles<Rol>()
                .AddEntityFrameworkStores<ApplicationDbContext>();
            services.AddScoped<PermisoService>();

            await using var sp = services.BuildServiceProvider();
            using var scope = sp.CreateScope();
            var scopedCtx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var permisoSvc = scope.ServiceProvider.GetRequiredService<PermisoService>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<Rol>>();

            // Obtener o crear rol Cliente (sin permisos; puede venir creado de la migración 2026) y Recepcionista (con permiso GestionarInventario)
            var rolSvc = new RolService(roleManager);
            var rolCliente = await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente");
            Assert.True(rolCliente.Id > 0);
            Assert.True(_fixture.AdminRoleId > 0);

            await permisoSvc.AsegurarPermisoEnRolAsync(
                NombresRol.Recepcionista,
                PermisosSistema.GestionarInventario,
                "Gestión integral de inventario");

            var rolRecepcionista = await roleManager.FindByNameAsync(NombresRol.Recepcionista);
            Assert.NotNull(rolRecepcionista);
            Assert.True(rolRecepcionista!.Id > 0);

            var uCliente = new Usuario
            {
                Nombre = "Cli",
                Apellido = "SinPermiso",
                UserName = "cli.perm@hairapp.local",
                NormalizedUserName = "CLI.PERM@HAIRAPP.LOCAL",
                Estado = EstadosRegistro.Activo,
                IdRol = rolCliente.Id,
                SecurityStamp = Guid.NewGuid().ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };
            var uRecep = new Usuario
            {
                Nombre = "Recep",
                Apellido = "ConPermiso",
                UserName = "rec.perm@hairapp.local",
                NormalizedUserName = "REC.PERM@HAIRAPP.LOCAL",
                Estado = EstadosRegistro.Activo,
                IdRol = rolRecepcionista!.Id,
                SecurityStamp = Guid.NewGuid().ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };
            var uAdminInactivo = new Usuario
            {
                Nombre = "Admin",
                Apellido = "Inactivo",
                UserName = "adm.inact@hairapp.local",
                NormalizedUserName = "ADM.INACT@HAIRAPP.LOCAL",
                Estado = EstadosRegistro.Inactivo,
                IdRol = _fixture.AdminRoleId,
                SecurityStamp = Guid.NewGuid().ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };
            scopedCtx.Usuarios.AddRange(uCliente, uRecep, uAdminInactivo);
            await scopedCtx.SaveChangesAsync();

            var handler = new GestionInventarioHandler(ctx);
            var req = new GestionInventarioRequirement();

            // Anónimo -> Denegado
            var ctxAnon = new AuthorizationHandlerContext([req], new ClaimsPrincipal(new ClaimsIdentity()), null);
            await handler.HandleAsync(ctxAnon);
            Assert.False(ctxAnon.HasSucceeded);

            // Cliente autenticado -> Denegado
            var principalCliente = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, uCliente.Id.ToString())], "TestAuth"));
            var ctxCliente = new AuthorizationHandlerContext([req], principalCliente, null);
            await handler.HandleAsync(ctxCliente);
            Assert.False(ctxCliente.HasSucceeded);

            // Administrador inactivo -> Denegado
            var principalInactivo = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, uAdminInactivo.Id.ToString())], "TestAuth"));
            var ctxInactivo = new AuthorizationHandlerContext([req], principalInactivo, null);
            await handler.HandleAsync(ctxInactivo);
            Assert.False(ctxInactivo.HasSucceeded);

            // Administrador activo -> Permitido
            var principalAdmin = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, _fixture.AdminUserId.ToString())], "TestAuth"));
            var ctxAdmin = new AuthorizationHandlerContext([req], principalAdmin, null);
            await handler.HandleAsync(ctxAdmin);
            Assert.True(ctxAdmin.HasSucceeded);

            // Recepcionista con permiso GestionarInventario en RolPermisos -> Permitido
            var principalRecep = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, uRecep.Id.ToString())], "TestAuth"));
            var ctxRecep = new AuthorizationHandlerContext([req], principalRecep, null);
            await handler.HandleAsync(ctxRecep);
            Assert.True(ctxRecep.HasSucceeded);
        }
    }
}
