using System.Net;
using System.Text.RegularExpressions;
using HairApp.Controllers;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using HairApp.Security;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HairApp.Tests
{
    public class EquipamientoDatabaseFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_equipamiento;Username=postgres;Password=postgres;Include Error Detail=true";

        public int AdminUserId { get; private set; }
        public int AdminRoleId { get; private set; }

        private ServiceProvider? _provider;

        public ApplicationDbContext CreateTestContext()
        {
            if (TestConnectionString.Contains("Database=HairApp_db", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Seguridad: las pruebas de escritura no deben apuntar a HairApp_db.");

            if (_provider == null)
            {
                var services = new ServiceCollection();
                services.AddLogging();
                services.AddDbContext<ApplicationDbContext>(opt => opt.UseNpgsql(TestConnectionString));
                services.AddIdentityCore<Usuario>(o => o.Stores.MaxLengthForKeys = 128)
                    .AddRoles<Rol>()
                    .AddEntityFrameworkStores<ApplicationDbContext>();
                _provider = services.BuildServiceProvider();
            }

            var scope = _provider.CreateScope();
            return scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        }

        public async Task InitializeAsync()
        {
            await using var ctx = CreateTestContext();
            await ctx.Database.EnsureDeletedAsync();
            await ctx.Database.MigrateAsync();

            var rolAdmin = new Rol
            {
                Name = NombresRol.Administrador,
                NormalizedName = NombresRol.Administrador.ToUpperInvariant(),
                Descripcion = "Administrador pruebas equipamiento",
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };
            ctx.Roles.Add(rolAdmin);
            await ctx.SaveChangesAsync();
            AdminRoleId = rolAdmin.Id;

            var adminUser = new Usuario
            {
                Nombre = "Admin",
                Apellido = "Equipamiento",
                UserName = "admin.equipamiento@hairapp.local",
                NormalizedUserName = "ADMIN.EQUIPAMIENTO@HAIRAPP.LOCAL",
                Email = "admin.equipamiento@hairapp.local",
                NormalizedEmail = "ADMIN.EQUIPAMIENTO@HAIRAPP.LOCAL",
                Estado = EstadosRegistro.Activo,
                IdRol = AdminRoleId,
                SecurityStamp = Guid.NewGuid().ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };
            ctx.Usuarios.Add(adminUser);
            await ctx.SaveChangesAsync();
            AdminUserId = adminUser.Id;
        }

        public async Task DisposeAsync()
        {
            await using (var ctx = CreateTestContext())
            {
                await ctx.Database.EnsureDeletedAsync();
            }

            if (_provider != null)
            {
                await _provider.DisposeAsync();
            }
        }
    }

    public class EquipamientoIntegrationTests : IClassFixture<EquipamientoDatabaseFixture>
    {
        private readonly EquipamientoDatabaseFixture _fixture;

        public EquipamientoIntegrationTests(EquipamientoDatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        private static TipoEquipamientoService CrearTipoSvc(ApplicationDbContext ctx) =>
            new(ctx, new AuditoriaService(ctx));

        private static EquipamientoService CrearEqSvc(ApplicationDbContext ctx) =>
            new(ctx, new AuditoriaService(ctx));

        [Fact]
        public async Task Prueba01_TipoEquipamiento_CrudDuplicidadDetalleYEliminacionConConservacion()
        {
            await using var ctx = _fixture.CreateTestContext();
            var tipoSvc = CrearTipoSvc(ctx);
            var eqSvc = CrearEqSvc(ctx);
            var srvSvc = new ServicioService(ctx);

            // 1. Validación obligatoria y estado inválido
            var vacio = await tipoSvc.CrearAsync(new TipoEquipamientoCrearDto { Nombre = "   " }, _fixture.AdminUserId);
            Assert.False(vacio.Succeeded);

            var estadoInvalido = await tipoSvc.CrearAsync(new TipoEquipamientoCrearDto
            {
                Nombre = "Cat Inválida",
                EstadoTipoEquipo = "Suspendido"
            }, _fixture.AdminUserId);
            Assert.False(estadoInvalido.Succeeded);

            // 2. Registro correcto sin equipamientos + normalización de espacios
            var cat1Res = await tipoSvc.CrearAsync(new TipoEquipamientoCrearDto
            {
                Nombre = "  Asientos   de   Salón  ",
                Descripcion = "Sillones y sillas hidráulicas",
                EstadoTipoEquipo = EstadosRegistro.Activo
            }, _fixture.AdminUserId);
            Assert.True(cat1Res.Succeeded);
            Assert.Equal("Asientos de Salón", cat1Res.Data!.Nombre);

            var cat2Res = await tipoSvc.CrearAsync(new TipoEquipamientoCrearDto
            {
                Nombre = "Mobiliario",
                Descripcion = "Muebles de salón"
            }, _fixture.AdminUserId);
            Assert.True(cat2Res.Succeeded);

            var catLibreRes = await tipoSvc.CrearAsync(new TipoEquipamientoCrearDto
            {
                Nombre = "Categoría Temporal Sin Uso"
            }, _fixture.AdminUserId);
            Assert.True(catLibreRes.Succeeded);

            // 3. Rechazo de duplicado equivalente (espacios + case)
            var dupRes = await tipoSvc.CrearAsync(new TipoEquipamientoCrearDto
            {
                Nombre = "asientos de salón"
            }, _fixture.AdminUserId);
            Assert.False(dupRes.Succeeded);

            // 4. Equipamiento clasificado en cat1 y cat2 + vinculado a servicio
            var eqRes = await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Sillón Hidráulico P01",
                Marca = "Dompel",
                Cantidad = 2,
                Estado = EstadosEquipamiento.Activo,
                TiposEquipamientoIds = [cat1Res.Data.IdTipoEquipamiento, cat2Res.Data!.IdTipoEquipamiento]
            }, _fixture.AdminUserId);
            Assert.True(eqRes.Succeeded);

            var srvRes = await srvSvc.CrearConAsociacionesAsync(
                new Servicio
                {
                    Nombre = "Corte Ejecutivo P01",
                    Precio = 15000m,
                    Duracion = 40,
                    Descripcion = "Corte completo"
                },
                null,
                [new ServicioEquipamientoInputVm { IdEquipamiento = eqRes.Data!.IdEquipamiento, CantidadRequerida = 1 }]);
            Assert.True(srvRes.Succeeded);

            // 5. Modificar categoría conservando asociaciones
            var modRes = await tipoSvc.ModificarAsync(new TipoEquipamientoEditarDto
            {
                IdTipoEquipamiento = cat1Res.Data.IdTipoEquipamiento,
                Nombre = "Asientos Salón Editado",
                Descripcion = "Actualizada",
                EstadoTipoEquipo = EstadosRegistro.Activo
            }, _fixture.AdminUserId);
            Assert.True(modRes.Succeeded);

            // 6. Listado y detalle de solo lectura
            var listado = await tipoSvc.BuscarAsync(new TipoEquipamientoFiltroDto { Search = "Editado", Estado = "Todos" });
            Assert.Single(listado.Items);
            Assert.Equal(1, listado.Items[0].CantidadEquipamientos);

            var detalle = await tipoSvc.ObtenerDetalleAsync(cat1Res.Data.IdTipoEquipamiento);
            Assert.NotNull(detalle);
            Assert.Single(detalle!.Equipamientos);
            Assert.Equal("Sillón Hidráulico P01", detalle.Equipamientos[0].Nombre);

            // 7. Eliminación sin asociaciones
            var delLibre = await tipoSvc.EliminarAsync(catLibreRes.Data!.IdTipoEquipamiento, _fixture.AdminUserId);
            Assert.True(delLibre.Succeeded);
            Assert.False(await ctx.TiposEquipamiento.AnyAsync(t => t.IdTipoEquipamiento == catLibreRes.Data.IdTipoEquipamiento));

            // 8. Eliminación de cat1 CON asociaciones: desvincula DetalleEquipamiento pero conserva Equipamiento, cat2 y ServicioEquipamiento
            var delCat1 = await tipoSvc.EliminarAsync(cat1Res.Data.IdTipoEquipamiento, _fixture.AdminUserId);
            Assert.True(delCat1.Succeeded);

            Assert.False(await ctx.TiposEquipamiento.AnyAsync(t => t.IdTipoEquipamiento == cat1Res.Data.IdTipoEquipamiento));
            Assert.False(await ctx.DetallesEquipamiento.AnyAsync(d => d.IdTipoEquipamiento == cat1Res.Data.IdTipoEquipamiento));
            Assert.True(await ctx.Equipamientos.AnyAsync(e => e.IdEquipamiento == eqRes.Data.IdEquipamiento));
            Assert.True(await ctx.DetallesEquipamiento.AnyAsync(d =>
                d.IdTipoEquipamiento == cat2Res.Data.IdTipoEquipamiento && d.IdEquipamiento == eqRes.Data.IdEquipamiento));
            Assert.True(await ctx.ServicioEquipamientos.AnyAsync(se =>
                se.IdServicio == srvRes.Data!.Id_servicio && se.IdEquipamiento == eqRes.Data.IdEquipamiento));

            // Auditoría registrada
            var auds = await ctx.Auditorias.Where(a => a.EntidadAfectada == "TipoEquipamiento").ToListAsync();
            Assert.Contains(auds, a => a.TipoAccion == "Alta");
            Assert.Contains(auds, a => a.TipoAccion == "Modificacion");
            Assert.Contains(auds, a => a.TipoAccion == "Baja");
        }

        [Fact]
        public async Task Prueba02_Equipamiento_ClasificacionMultipleSerialYValidaciones()
        {
            await using var ctx = _fixture.CreateTestContext();
            var tipoSvc = CrearTipoSvc(ctx);
            var eqSvc = CrearEqSvc(ctx);
            var srvSvc = new ServicioService(ctx);

            var cElectrico = (await tipoSvc.CrearAsync(new TipoEquipamientoCrearDto { Nombre = "Eléctricos P02" }, _fixture.AdminUserId)).Data!;
            var cCorte = (await tipoSvc.CrearAsync(new TipoEquipamientoCrearDto { Nombre = "Corte P02" }, _fixture.AdminUserId)).Data!;
            var cEstilismo = (await tipoSvc.CrearAsync(new TipoEquipamientoCrearDto { Nombre = "Estilismo P02" }, _fixture.AdminUserId)).Data!;

            // 1. Registro sin categorías (permitido)
            var sinCat = await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Capa Protectora P02",
                Marca = "SalonPro",
                Cantidad = 5,
                Estado = EstadosEquipamiento.Activo
            }, _fixture.AdminUserId);
            Assert.True(sinCat.Succeeded);
            var idSinCat = sinCat.Data!.IdEquipamiento;
            Assert.Empty(await ctx.DetallesEquipamiento.Where(d => d.IdEquipamiento == idSinCat).ToListAsync());

            // 2. Cantidad <= 0 rechazada
            var cantCero = await eqSvc.CrearAsync(new EquipamientoCrearDto { Nombre = "Invalido", Cantidad = 0 }, _fixture.AdminUserId);
            Assert.False(cantCero.Succeeded);
            var cantNeg = await eqSvc.CrearAsync(new EquipamientoCrearDto { Nombre = "Invalido", Cantidad = -3 }, _fixture.AdminUserId);
            Assert.False(cantNeg.Succeeded);

            // 3. NroSerie con Cantidad > 1 rechazado
            var serialCant2 = await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Secador Pro",
                Marca = "Gama",
                NroSerie = "SEC-P02-001",
                Cantidad = 2
            }, _fixture.AdminUserId);
            Assert.False(serialCant2.Succeeded);
            Assert.Equal(EquipamientoService.MensajeSerialCantidadUno, serialCant2.Message);

            // 4. Registro con 1 categoría y NroSerie + Cantidad = 1
            var conUnaCat = await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Secador Pro",
                Marca = "Gama",
                NroSerie = "SEC-P02-001",
                Cantidad = 1,
                TiposEquipamientoIds = [cElectrico.IdTipoEquipamiento]
            }, _fixture.AdminUserId);
            Assert.True(conUnaCat.Succeeded);

            // 5. Rechazo de NroSerie duplicado (case-insensitive)
            var serialDup = await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Secador Otro",
                NroSerie = "sec-p02-001",
                Cantidad = 1
            }, _fixture.AdminUserId);
            Assert.False(serialDup.Succeeded);
            Assert.Equal(EquipamientoService.MensajeSerialDuplicado, serialDup.Message);

            // 6. Registro con múltiples categorías y prevención de IDs repetidos
            var multiCat = await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Tijera Microdentada P02",
                Marca = "Jaguar",
                Cantidad = 3,
                TiposEquipamientoIds = [cCorte.IdTipoEquipamiento, cEstilismo.IdTipoEquipamiento, cCorte.IdTipoEquipamiento]
            }, _fixture.AdminUserId);
            Assert.True(multiCat.Succeeded);
            var idMulti = multiCat.Data!.IdEquipamiento;
            var detallesMulti = await ctx.DetallesEquipamiento
                .Where(d => d.IdEquipamiento == idMulti)
                .ToListAsync();
            Assert.Equal(2, detallesMulti.Count);

            // Asociar multiCat a un servicio y luego editar sus datos/categorías verificando que ServicioEquipamiento no se pierda
            var srv = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte Precision P02", Precio = 12000m, Duracion = 30, Descripcion = "Desc" },
                null,
                [new ServicioEquipamientoInputVm { IdEquipamiento = idMulti, CantidadRequerida = 2 }])).Data!;

            // 7. Modificar datos + categorías sin duplicar equipamiento ni perder ServicioEquipamiento
            var editRes = await eqSvc.ModificarAsync(new EquipamientoEditarDto
            {
                IdEquipamiento = idMulti,
                Nombre = "Tijera Microdentada Pro P02",
                Marca = "Jaguar",
                Cantidad = 4,
                Estado = EstadosEquipamiento.EnMantenimiento,
                TiposEquipamientoIds = [cElectrico.IdTipoEquipamiento, cEstilismo.IdTipoEquipamiento]
            }, _fixture.AdminUserId);
            Assert.True(editRes.Succeeded);

            var detActualizados = await ctx.DetallesEquipamiento
                .Where(d => d.IdEquipamiento == idMulti)
                .Select(d => d.IdTipoEquipamiento)
                .ToListAsync();
            Assert.Equal(2, detActualizados.Count);
            Assert.Contains(cElectrico.IdTipoEquipamiento, detActualizados);
            Assert.Contains(cEstilismo.IdTipoEquipamiento, detActualizados);
            Assert.DoesNotContain(cCorte.IdTipoEquipamiento, detActualizados);

            // ServicioEquipamiento intacto tras modificar el equipamiento
            Assert.True(await ctx.ServicioEquipamientos.AnyAsync(se =>
                se.IdServicio == srv.Id_servicio && se.IdEquipamiento == idMulti && se.CantidadRequerida == 2));

            // 8. Filtros: sin categoría vs por categoría
            var filtroSinCat = await eqSvc.BuscarAsync(new EquipamientoFiltroDto { SoloSinCategoria = true, Estado = "Todos" });
            Assert.Contains(filtroSinCat.Items, i => i.IdEquipamiento == idSinCat);
            Assert.DoesNotContain(filtroSinCat.Items, i => i.IdEquipamiento == conUnaCat.Data!.IdEquipamiento);

            // 9. Detalle y cambio de estado (desactivar / reactivar / eliminar sin servicios)
            var detConUna = await eqSvc.ObtenerDetalleAsync(conUnaCat.Data!.IdEquipamiento);
            Assert.NotNull(detConUna);
            Assert.Single(detConUna!.Categorias);

            Assert.True((await eqSvc.DesactivarAsync(conUnaCat.Data.IdEquipamiento, _fixture.AdminUserId)).Succeeded);
            Assert.Equal(EstadosEquipamiento.Inactivo, (await ctx.Equipamientos.AsNoTracking().FirstAsync(e => e.IdEquipamiento == conUnaCat.Data.IdEquipamiento)).Estado);

            Assert.True((await eqSvc.ReactivarAsync(conUnaCat.Data.IdEquipamiento, _fixture.AdminUserId)).Succeeded);
            Assert.Equal(EstadosEquipamiento.Activo, (await ctx.Equipamientos.AsNoTracking().FirstAsync(e => e.IdEquipamiento == conUnaCat.Data.IdEquipamiento)).Estado);

            Assert.True((await eqSvc.EliminarAsync(idSinCat, _fixture.AdminUserId)).Succeeded);
            Assert.False(await ctx.Equipamientos.AnyAsync(e => e.IdEquipamiento == idSinCat));
        }

        [Fact]
        public async Task Prueba03_ReglasPorTurnos_EscenariosABCYConsistenciaServicio()
        {
            await using var ctx = _fixture.CreateTestContext();
            var tipoSvc = CrearTipoSvc(ctx);
            var eqSvc = CrearEqSvc(ctx);
            var srvSvc = new ServicioService(ctx);

            var cat = (await tipoSvc.CrearAsync(new TipoEquipamientoCrearDto { Nombre = "Turnos Cat P03" }, _fixture.AdminUserId)).Data!;

            // Escenario A: sin servicios -> desactivar y eliminar permitidos
            var eqA = (await eqSvc.CrearAsync(new EquipamientoCrearDto { Nombre = "Eq A Libre", Cantidad = 1 }, _fixture.AdminUserId)).Data!;
            Assert.True((await eqSvc.DesactivarAsync(eqA.IdEquipamiento, _fixture.AdminUserId)).Succeeded);
            Assert.True((await eqSvc.EliminarAsync(eqA.IdEquipamiento, _fixture.AdminUserId)).Succeeded);

            // Escenario B: asociado a servicio SIN turnos -> eliminar permitido, servicio y categoría conservados
            var eqB = (await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Eq B Sin Turnos",
                Cantidad = 2,
                TiposEquipamientoIds = [cat.IdTipoEquipamiento]
            }, _fixture.AdminUserId)).Data!;
            var srvSinTurnos = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Servicio Sin Turnos P03", Precio = 9000m, Duracion = 25, Descripcion = "Desc" },
                null,
                [new ServicioEquipamientoInputVm { IdEquipamiento = eqB.IdEquipamiento, CantidadRequerida = 1 }])).Data!;

            var resumenB = await eqSvc.ObtenerResumenEliminacionAsync(eqB.IdEquipamiento);
            Assert.NotNull(resumenB);
            Assert.False(resumenB!.TieneTurnosAsociados);
            Assert.True(resumenB.PuedeEliminarODesactivar);
            Assert.Contains("Servicio Sin Turnos P03", resumenB.NombresServicios);

            Assert.True((await eqSvc.EliminarAsync(eqB.IdEquipamiento, _fixture.AdminUserId)).Succeeded);
            Assert.False(await ctx.Equipamientos.AnyAsync(e => e.IdEquipamiento == eqB.IdEquipamiento));
            Assert.True(await ctx.Servicios.AnyAsync(s => s.Id_servicio == srvSinTurnos.Id_servicio));
            Assert.True(await ctx.TiposEquipamiento.AnyAsync(t => t.IdTipoEquipamiento == cat.IdTipoEquipamiento));

            // Escenario C: asociado a servicio CON turnos (Turno + TurnoDetalles)
            var eqC = (await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Eq C Con Turnos",
                Marca = "Wahl",
                Cantidad = 2,
                TiposEquipamientoIds = [cat.IdTipoEquipamiento]
            }, _fixture.AdminUserId)).Data!;
            var srvConTurnos = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Servicio Con Turnos P03", Precio = 18000m, Duracion = 45, Descripcion = "Desc" },
                null,
                [new ServicioEquipamientoInputVm { IdEquipamiento = eqC.IdEquipamiento, CantidadRequerida = 1 }])).Data!;

            // Crear datos mínimos de Turno y TurnoDetalles reales en la BD de pruebas
            var rolCliente = await ctx.Roles.FirstOrDefaultAsync(r => r.NormalizedName == "CLIENTE");
            if (rolCliente == null)
            {
                rolCliente = new Rol { Name = NombresRol.Cliente, NormalizedName = "CLIENTE", ConcurrencyStamp = Guid.NewGuid().ToString() };
                ctx.Roles.Add(rolCliente);
            }
            var rolPel = await ctx.Roles.FirstOrDefaultAsync(r => r.NormalizedName == "PELUQUERO");
            if (rolPel == null)
            {
                rolPel = new Rol { Name = NombresRol.Peluquero, NormalizedName = "PELUQUERO", ConcurrencyStamp = Guid.NewGuid().ToString() };
                ctx.Roles.Add(rolPel);
            }
            await ctx.SaveChangesAsync();

            var uCli = new Usuario { Nombre = "Cli", Apellido = "T", UserName = "cli.t@h.local", NormalizedUserName = "CLI.T@H.LOCAL", Estado = EstadosRegistro.Activo, IdRol = rolCliente.Id };
            var uPel = new Usuario { Nombre = "Pel", Apellido = "T", UserName = "pel.t@h.local", NormalizedUserName = "PEL.T@H.LOCAL", Estado = EstadosRegistro.Activo, IdRol = rolPel.Id };
            ctx.Usuarios.AddRange(uCli, uPel);
            await ctx.SaveChangesAsync();

            var cli = new Cliente { IdUsuario = uCli.Id };
            var pel = new Peluquero { IdUsuario = uPel.Id, Comision = 30m };
            ctx.Clientes.Add(cli);
            ctx.Peluqueros.Add(pel);
            await ctx.SaveChangesAsync();

            var turno = new Turno
            {
                IdCliente = cli.Id,
                Fecha = DateOnly.FromDateTime(DateTime.Today.AddDays(1)),
                Hora_Inicio = new TimeOnly(10, 0),
                Hora_Fin = new TimeOnly(10, 45),
                Estado = "Reservado"
            };
            ctx.Turnos.Add(turno);
            await ctx.SaveChangesAsync();

            ctx.TurnoDetalles.Add(new TurnoDetalles
            {
                Id_Turno = turno.Id_Turno,
                Id_Servicio = srvConTurnos.Id_servicio,
                Id_Peluquero = pel.Id
            });
            await ctx.SaveChangesAsync();

            // 1. Resumen bloquea eliminación/desactivación
            var resumenC = await eqSvc.ObtenerResumenEliminacionAsync(eqC.IdEquipamiento);
            Assert.NotNull(resumenC);
            Assert.True(resumenC!.TieneTurnosAsociados);
            Assert.False(resumenC.PuedeEliminarODesactivar);
            Assert.Equal(EquipamientoService.MensajeBloqueoPorTurnos, resumenC.MensajeAdvertencia);

            // 2. Eliminar rechazado sin cambios parciales
            var delC = await eqSvc.EliminarAsync(eqC.IdEquipamiento, _fixture.AdminUserId);
            Assert.False(delC.Succeeded);
            Assert.Equal(EquipamientoService.MensajeBloqueoPorTurnos, delC.Message);

            // 3. Desactivar rechazado sin cambios parciales
            var desC = await eqSvc.DesactivarAsync(eqC.IdEquipamiento, _fixture.AdminUserId);
            Assert.False(desC.Succeeded);
            Assert.Equal(EquipamientoService.MensajeBloqueoPorTurnos, desC.Message);

            // 4. Modificar hacia Inactivo / Eliminado rechazado sin modificar nombre ni categorías
            var modInactivo = await eqSvc.ModificarAsync(new EquipamientoEditarDto
            {
                IdEquipamiento = eqC.IdEquipamiento,
                Nombre = "Nombre No Debe Guardarse",
                Marca = "Wahl",
                Cantidad = 99,
                Estado = EstadosEquipamiento.Inactivo,
                TiposEquipamientoIds = []
            }, _fixture.AdminUserId);
            Assert.False(modInactivo.Succeeded);
            Assert.Equal(EquipamientoService.MensajeBloqueoPorTurnos, modInactivo.Message);

            var modEliminado = await eqSvc.ModificarAsync(new EquipamientoEditarDto
            {
                IdEquipamiento = eqC.IdEquipamiento,
                Nombre = eqC.Nombre,
                Marca = eqC.Marca,
                Cantidad = eqC.Cantidad,
                Estado = EstadosEquipamiento.Eliminado,
                TiposEquipamientoIds = [cat.IdTipoEquipamiento]
            }, _fixture.AdminUserId);
            Assert.False(modEliminado.Succeeded);
            Assert.Equal(EquipamientoService.MensajeBloqueoPorTurnos, modEliminado.Message);

            // 5. Intentar evadir la regla desvinculando el equipamiento desde el servicio con turnos -> rechazado (§7.4)
            var desvincularDesdeServicio = await srvSvc.ActualizarEquipamientosAsync(
                srvConTurnos.Id_servicio,
                new List<ServicioEquipamientoInputVm>());
            Assert.False(desvincularDesdeServicio.Succeeded);

            // Verificar cero cambios parciales en BD
            var eqCBd = await ctx.Equipamientos.AsNoTracking().FirstAsync(e => e.IdEquipamiento == eqC.IdEquipamiento);
            Assert.Equal("Eq C Con Turnos", eqCBd.Nombre);
            Assert.Equal(2, eqCBd.Cantidad);
            Assert.Equal(EstadosEquipamiento.Activo, eqCBd.Estado);
            Assert.True(await ctx.DetallesEquipamiento.AnyAsync(d => d.IdEquipamiento == eqC.IdEquipamiento));
            Assert.True(await ctx.ServicioEquipamientos.AnyAsync(se => se.IdEquipamiento == eqC.IdEquipamiento && se.IdServicio == srvConTurnos.Id_servicio));

            // 6. Pero editar datos manteniendo Estado Activo / En mantenimiento sí está permitido
            var modActivoOk = await eqSvc.ModificarAsync(new EquipamientoEditarDto
            {
                IdEquipamiento = eqC.IdEquipamiento,
                Nombre = "Eq C Con Turnos Editado",
                Marca = "Wahl",
                Cantidad = 3,
                Estado = EstadosEquipamiento.EnMantenimiento,
                TiposEquipamientoIds = [cat.IdTipoEquipamiento]
            }, _fixture.AdminUserId);
            Assert.True(modActivoOk.Succeeded);
        }

        [Fact]
        public async Task Prueba04_ServicioEquipamiento_AsociacionEdicionYPreservacionDeInsumos()
        {
            await using var ctx = _fixture.CreateTestContext();
            var eqSvc = CrearEqSvc(ctx);
            var srvSvc = new ServicioService(ctx);

            var eq1 = (await eqSvc.CrearAsync(new EquipamientoCrearDto { Nombre = "Tijera Corte P04", Cantidad = 3 }, _fixture.AdminUserId)).Data!;
            var eq2 = (await eqSvc.CrearAsync(new EquipamientoCrearDto { Nombre = "Tijera Pulir P04", Cantidad = 1 }, _fixture.AdminUserId)).Data!;
            var eqInactivo = (await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Plancha Inactiva P04",
                Cantidad = 1,
                Estado = EstadosEquipamiento.Inactivo
            }, _fixture.AdminUserId)).Data!;

            var tipoInsumo = new TipoInsumo
            {
                Nombre = "Shampoo P04",
                UnidadMedida = "ml",
                ContenidoNeto = 1000m,
                StockMinimo = 2,
                EstadoTipoInsumo = EstadosRegistro.Activo
            };
            ctx.TiposInsumo.Add(tipoInsumo);
            await ctx.SaveChangesAsync();

            // 1. Servicio sin equipamientos (permitido)
            var srvSinEq = await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Lavado Simple P04", Precio = 4000m, Duracion = 15, Descripcion = "Desc" },
                [tipoInsumo.IdTipoInsumo],
                null);
            Assert.True(srvSinEq.Succeeded);
            Assert.Empty(await srvSvc.ObtenerEquipamientosDeServicioAsync(srvSinEq.Data!.Id_servicio));

            // Ajustar manualmente Cantidad_Estimada en ServicioInsumo para verificar que editar equipamientos no lo sobrescribe
            var recInsumo = await ctx.ServicioInsumo.FirstAsync(si =>
                si.Id_Servicio == srvSinEq.Data.Id_servicio && si.Id_TipoInsumo == tipoInsumo.IdTipoInsumo);
            recInsumo.Cantidad_Estimada = 35m;
            await ctx.SaveChangesAsync();

            // 2. Servicio con múltiples equipamientos y cantidad_requerida
            var srvMulti = await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte + Peinado P04", Precio = 16000m, Duracion = 50, Descripcion = "Desc" },
                [tipoInsumo.IdTipoInsumo],
                [
                    new ServicioEquipamientoInputVm { IdEquipamiento = eq1.IdEquipamiento, CantidadRequerida = 2 },
                    new ServicioEquipamientoInputVm { IdEquipamiento = eq2.IdEquipamiento, CantidadRequerida = 1 }
                ]);
            Assert.True(srvMulti.Succeeded);
            var eqsMulti = await srvSvc.ObtenerEquipamientosDeServicioAsync(srvMulti.Data!.Id_servicio);
            Assert.Equal(2, eqsMulti.Count);
            Assert.Equal(2, eqsMulti.First(x => x.IdEquipamiento == eq1.IdEquipamiento).CantidadRequerida);

            // 3. Modificar cantidades y verificar conservación de ServicioInsumo
            var actSoloEq = await srvSvc.ActualizarEquipamientosAsync(
                srvSinEq.Data.Id_servicio,
                [new ServicioEquipamientoInputVm { IdEquipamiento = eq1.IdEquipamiento, CantidadRequerida = 3 }]);
            Assert.True(actSoloEq.Succeeded);

            var insumoTrasEq = await ctx.ServicioInsumo.AsNoTracking().FirstAsync(si =>
                si.Id_Servicio == srvSinEq.Data.Id_servicio && si.Id_TipoInsumo == tipoInsumo.IdTipoInsumo);
            Assert.Equal(35m, insumoTrasEq.Cantidad_Estimada);

            var actConTodo = await srvSvc.ActualizarConAsociacionesAsync(
                srvSinEq.Data,
                [tipoInsumo.IdTipoInsumo],
                [new ServicioEquipamientoInputVm { IdEquipamiento = eq1.IdEquipamiento, CantidadRequerida = 1 }]);
            Assert.True(actConTodo.Succeeded);
            var insumoTrasTodo = await ctx.ServicioInsumo.AsNoTracking().FirstAsync(si =>
                si.Id_Servicio == srvSinEq.Data.Id_servicio && si.Id_TipoInsumo == tipoInsumo.IdTipoInsumo);
            Assert.Equal(35m, insumoTrasTodo.Cantidad_Estimada);

            // 4. Rechazo de duplicados, cantidad <= 0, inexistentes y equipo inactivo
            Assert.False((await srvSvc.ActualizarEquipamientosAsync(srvMulti.Data.Id_servicio,
                [
                    new ServicioEquipamientoInputVm { IdEquipamiento = eq1.IdEquipamiento, CantidadRequerida = 1 },
                    new ServicioEquipamientoInputVm { IdEquipamiento = eq1.IdEquipamiento, CantidadRequerida = 2 }
                ])).Succeeded);

            Assert.False((await srvSvc.ActualizarEquipamientosAsync(srvMulti.Data.Id_servicio,
                [new ServicioEquipamientoInputVm { IdEquipamiento = eq1.IdEquipamiento, CantidadRequerida = 0 }])).Succeeded);

            Assert.False((await srvSvc.ActualizarEquipamientosAsync(srvMulti.Data.Id_servicio,
                [new ServicioEquipamientoInputVm { IdEquipamiento = 999999, CantidadRequerida = 1 }])).Succeeded);

            Assert.False((await srvSvc.ActualizarEquipamientosAsync(srvMulti.Data.Id_servicio,
                [new ServicioEquipamientoInputVm { IdEquipamiento = eqInactivo.IdEquipamiento, CantidadRequerida = 1 }])).Succeeded);

            // 5. Eliminar legalmente eq2 (sin turnos) limpia ServicioEquipamiento manteniendo srvMulti e insumos
            Assert.True((await eqSvc.EliminarAsync(eq2.IdEquipamiento, _fixture.AdminUserId)).Succeeded);
            Assert.False(await ctx.ServicioEquipamientos.AnyAsync(se => se.IdEquipamiento == eq2.IdEquipamiento));
            Assert.True(await ctx.ServicioEquipamientos.AnyAsync(se =>
                se.IdServicio == srvMulti.Data.Id_servicio && se.IdEquipamiento == eq1.IdEquipamiento));
        }

        [Fact]
        public async Task Prueba05_SeguridadHttpReal_PoliticaGestionInventarioEnControladores()
        {
            await using var ctx = _fixture.CreateTestContext();

            // Localizar la carpeta HairApp real para que MVC/Razor encuentre vistas e Identity UI
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            string? hairAppDir = null;
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "HairApp", "HairApp.csproj");
                if (File.Exists(candidate))
                {
                    hairAppDir = Path.Combine(dir.FullName, "HairApp");
                    break;
                }
                dir = dir.Parent;
            }
            Assert.NotNull(hairAppDir);

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = hairAppDir!,
                ApplicationName = typeof(EquipamientosController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            builder.Services.AddDbContext<ApplicationDbContext>(opt =>
                opt.UseNpgsql(EquipamientoDatabaseFixture.TestConnectionString));
            builder.Services.AddDefaultIdentity<Usuario>(o => o.SignIn.RequireConfirmedAccount = false)
                .AddRoles<Rol>()
                .AddEntityFrameworkStores<ApplicationDbContext>();
            builder.Services.ConfigureApplicationCookie(o =>
            {
                o.LoginPath = "/Identity/Account/Login";
                o.AccessDeniedPath = "/Identity/Account/AccessDenied";
            });
            builder.Services.AddAuthorization(o =>
            {
                o.AddPolicy(PermisosSistema.PolicyGestionInventario, policy =>
                    policy.Requirements.Add(new GestionInventarioRequirement()));
            });
            builder.Services.AddScoped<IAuthorizationHandler, GestionInventarioHandler>();
            builder.Services.AddScoped<RolService>();
            builder.Services.AddScoped<PermisoService>();
            builder.Services.AddScoped<AuditoriaService>();
            builder.Services.AddScoped<TipoEquipamientoService>();
            builder.Services.AddScoped<EquipamientoService>();
            builder.Services.AddScoped<ServicioService>();
            builder.Services.AddScoped<TipoInsumoService>();
            builder.Services.AddControllersWithViews()
                .AddApplicationPart(typeof(EquipamientosController).Assembly);
            builder.Services.AddRazorPages();

            await using var app = builder.Build();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
            app.MapRazorPages();

            // Preparar roles y usuarios reales con contraseña en BD aislada
            using (var scope = app.Services.CreateScope())
            {
                var rolSvc = scope.ServiceProvider.GetRequiredService<RolService>();
                var permisoSvc = scope.ServiceProvider.GetRequiredService<PermisoService>();
                var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();

                var rolCli = await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente");
                var rolAdm = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");
                await permisoSvc.AsegurarPermisoEnRolAsync(NombresRol.Recepcionista, PermisosSistema.GestionarInventario, "Gestión inventario");
                var rolRec = await rolSvc.ObtenerOCrearAsync(NombresRol.Recepcionista, "Recepcionista");

                async Task<Usuario> CrearUsuarioAsync(string email, int idRol, string estado)
                {
                    var u = await userMgr.FindByEmailAsync(email);
                    if (u != null) return u;
                    u = new Usuario
                    {
                        Nombre = "Test",
                        Apellido = estado,
                        UserName = email,
                        Email = email,
                        EmailConfirmed = true,
                        Estado = estado,
                        IdRol = idRol
                    };
                    var res = await userMgr.CreateAsync(u, "HairAppTest#2026");
                    Assert.True(res.Succeeded, string.Join("; ", res.Errors.Select(e => e.Description)));
                    return u;
                }

                await CrearUsuarioAsync("sec.cliente@hairapp.local", rolCli.Id, EstadosRegistro.Activo);
                await CrearUsuarioAsync("sec.admin.inact@hairapp.local", rolAdm.Id, EstadosRegistro.Inactivo);
                await CrearUsuarioAsync("sec.admin.act@hairapp.local", rolAdm.Id, EstadosRegistro.Activo);
                await CrearUsuarioAsync("sec.recep.act@hairapp.local", rolRec.Id, EstadosRegistro.Activo);
            }

            await app.StartAsync();
            try
            {
                var address = app.Services.GetRequiredService<IServer>().Features
                    .Get<IServerAddressesFeature>()!.Addresses.First();

                static HttpClient CrearCliente(string baseAddress) =>
                    new(new HttpClientHandler
                    {
                        UseCookies = true,
                        CookieContainer = new CookieContainer(),
                        AllowAutoRedirect = false
                    })
                    {
                        BaseAddress = new Uri(baseAddress)
                    };

                static string ExtraerToken(string html)
                {
                    var m = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
                    if (!m.Success)
                        m = Regex.Match(html, @"value=""([^""]+)""[^>]*name=""__RequestVerificationToken""");
                    Assert.True(m.Success, "No se encontró __RequestVerificationToken en el HTML recibido.");
                    return m.Groups[1].Value;
                }

                async Task IniciarSesionAsync(HttpClient client, string email)
                {
                    var loginGet = await client.GetAsync("/Identity/Account/Login");
                    Assert.Equal(HttpStatusCode.OK, loginGet.StatusCode);
                    var token = ExtraerToken(await loginGet.Content.ReadAsStringAsync());

                    var loginPost = await client.PostAsync("/Identity/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["Input.Email"] = email,
                        ["Input.Password"] = "HairAppTest#2026",
                        ["Input.RememberMe"] = "false",
                        ["__RequestVerificationToken"] = token
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, loginPost.StatusCode);
                }

                // 1. Anónimo -> redirige a Login en GET y POST, 0 registros creados
                using (var anon = CrearCliente(address))
                {
                    var gEq = await anon.GetAsync("/Equipamientos");
                    Assert.Equal(HttpStatusCode.Redirect, gEq.StatusCode);
                    Assert.Contains("/Identity/Account/Login", gEq.Headers.Location?.ToString());

                    var gTipo = await anon.GetAsync("/TiposEquipamiento");
                    Assert.Equal(HttpStatusCode.Redirect, gTipo.StatusCode);
                    Assert.Contains("/Identity/Account/Login", gTipo.Headers.Location?.ToString());

                    var pEq = await anon.PostAsync("/Equipamientos/Crear", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["Nombre"] = "Intento Anónimo",
                        ["Cantidad"] = "1"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, pEq.StatusCode);
                    Assert.Contains("/Identity/Account/Login", pEq.Headers.Location?.ToString());
                }

                // 2. Cliente sin permiso -> AccessDenied en GET y POST (con antiforgery válido obtenido en /Servicios)
                using (var cliClient = CrearCliente(address))
                {
                    await IniciarSesionAsync(cliClient, "sec.cliente@hairapp.local");

                    var gEq = await cliClient.GetAsync("/Equipamientos");
                    Assert.Equal(HttpStatusCode.Redirect, gEq.StatusCode);
                    Assert.Contains("AccessDenied", gEq.Headers.Location?.ToString());

                    var gTipo = await cliClient.GetAsync("/TiposEquipamiento");
                    Assert.Equal(HttpStatusCode.Redirect, gTipo.StatusCode);
                    Assert.Contains("AccessDenied", gTipo.Headers.Location?.ToString());

                    var gSrvCli = await cliClient.GetAsync("/Servicios");
                    Assert.Equal(HttpStatusCode.Redirect, gSrvCli.StatusCode);
                    Assert.Contains("AccessDenied", gSrvCli.Headers.Location?.ToString());

                    var loginPageCli = await cliClient.GetAsync("/Identity/Account/Login");
                    Assert.Equal(HttpStatusCode.OK, loginPageCli.StatusCode);
                    var tokenCli = ExtraerToken(await loginPageCli.Content.ReadAsStringAsync());

                    var pEq = await cliClient.PostAsync("/Equipamientos/Crear", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenCli,
                        ["Nombre"] = "Intento Cliente Sin Permiso",
                        ["Cantidad"] = "1",
                        ["Estado"] = EstadosEquipamiento.Activo
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, pEq.StatusCode);
                    Assert.Contains("AccessDenied", pEq.Headers.Location?.ToString());
                }

                // 3. Administrador Inactivo -> AccessDenied
                using (var inactClient = CrearCliente(address))
                {
                    await IniciarSesionAsync(inactClient, "sec.admin.inact@hairapp.local");
                    var gEq = await inactClient.GetAsync("/Equipamientos");
                    Assert.Equal(HttpStatusCode.Redirect, gEq.StatusCode);
                    Assert.Contains("AccessDenied", gEq.Headers.Location?.ToString());
                }

                Assert.False(await ctx.Equipamientos.AnyAsync(e => e.Nombre.StartsWith("Intento ")));

                // 4. Administrador Activo -> 200 OK (listados, Details y JSON) y POST reales exitosos en PostgreSQL
                int idEqCreado;
                int idTipoCreado;
                using (var admClient = CrearCliente(address))
                {
                    await IniciarSesionAsync(admClient, "sec.admin.act@hairapp.local");

                    var gTipo = await admClient.GetAsync("/TiposEquipamiento");
                    Assert.Equal(HttpStatusCode.OK, gTipo.StatusCode);
                    var tokenTipo = ExtraerToken(await gTipo.Content.ReadAsStringAsync());

                    var pTipo = await admClient.PostAsync("/TiposEquipamiento/Crear", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenTipo,
                        ["Nombre"] = "Http Categoría P05",
                        ["EstadoTipoEquipo"] = EstadosRegistro.Activo
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, pTipo.StatusCode);

                    var tipoBd = await ctx.TiposEquipamiento.AsNoTracking().FirstOrDefaultAsync(t => t.Nombre == "Http Categoría P05");
                    Assert.NotNull(tipoBd);
                    idTipoCreado = tipoBd!.IdTipoEquipamiento;

                    var gTipoDetails = await admClient.GetAsync($"/TiposEquipamiento/Details/{idTipoCreado}");
                    Assert.Equal(HttpStatusCode.OK, gTipoDetails.StatusCode);

                    var gEq = await admClient.GetAsync("/Equipamientos");
                    Assert.Equal(HttpStatusCode.OK, gEq.StatusCode);
                    var tokenEq = ExtraerToken(await gEq.Content.ReadAsStringAsync());

                    var pEq = await admClient.PostAsync("/Equipamientos/Crear", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenEq,
                        ["Nombre"] = "Http Equipo P05",
                        ["Marca"] = "Babyliss",
                        ["NroSerie"] = "HTTP-005",
                        ["Cantidad"] = "1",
                        ["Estado"] = EstadosEquipamiento.Activo,
                        ["TiposEquipamientoIds"] = idTipoCreado.ToString()
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, pEq.StatusCode);

                    var eqBd = await ctx.Equipamientos.AsNoTracking().FirstOrDefaultAsync(e => e.NroSerie == "HTTP-005");
                    Assert.NotNull(eqBd);
                    idEqCreado = eqBd!.IdEquipamiento;

                    var gEqDetails = await admClient.GetAsync($"/Equipamientos/Details/{idEqCreado}");
                    Assert.Equal(HttpStatusCode.OK, gEqDetails.StatusCode);

                    var gEqDispSrv = await admClient.GetAsync("/Servicios/ObtenerEquipamientosDisponibles");
                    Assert.Equal(HttpStatusCode.OK, gEqDispSrv.StatusCode);
                    Assert.Contains("Http Equipo P05", await gEqDispSrv.Content.ReadAsStringAsync());
                }

                // 5. Recepcionista Activo con permiso GestionarInventario -> 200 OK
                using (var recClient = CrearCliente(address))
                {
                    await IniciarSesionAsync(recClient, "sec.recep.act@hairapp.local");
                    Assert.Equal(HttpStatusCode.OK, (await recClient.GetAsync("/Equipamientos")).StatusCode);
                    Assert.Equal(HttpStatusCode.OK, (await recClient.GetAsync($"/Equipamientos/Details/{idEqCreado}")).StatusCode);
                    Assert.Equal(HttpStatusCode.OK, (await recClient.GetAsync("/TiposEquipamiento")).StatusCode);
                    Assert.Equal(HttpStatusCode.OK, (await recClient.GetAsync($"/TiposEquipamiento/Details/{idTipoCreado}")).StatusCode);
                    Assert.Equal(HttpStatusCode.OK, (await recClient.GetAsync($"/Equipamientos/DetalleJson?id={idEqCreado}")).StatusCode);
                }
            }
            finally
            {
                await app.StopAsync();
            }
        }
    }
}
