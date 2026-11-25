using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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
    public class ServicioPromocionDatabaseFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_servicios_promos;Username=postgres;Password=postgres;Include Error Detail=true";

        public int AdminUserId { get; private set; }
        public int AdminRoleId { get; private set; }
        public int ClienteRoleId { get; private set; }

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

            var rolAdmin = await ctx.Roles.FirstOrDefaultAsync(r => r.NormalizedName == NombresRol.Administrador.ToUpperInvariant());
            if (rolAdmin == null)
            {
                rolAdmin = new Rol
                {
                    Name = NombresRol.Administrador,
                    NormalizedName = NombresRol.Administrador.ToUpperInvariant(),
                    Descripcion = "Administrador pruebas servicios y promociones",
                    ConcurrencyStamp = Guid.NewGuid().ToString()
                };
                ctx.Roles.Add(rolAdmin);
                await ctx.SaveChangesAsync();
            }
            AdminRoleId = rolAdmin.Id;

            var rolCliente = await ctx.Roles.FirstOrDefaultAsync(r => r.NormalizedName == NombresRol.Cliente.ToUpperInvariant());
            if (rolCliente == null)
            {
                rolCliente = new Rol
                {
                    Name = NombresRol.Cliente,
                    NormalizedName = NombresRol.Cliente.ToUpperInvariant(),
                    Descripcion = "Cliente pruebas servicios y promociones",
                    ConcurrencyStamp = Guid.NewGuid().ToString()
                };
                ctx.Roles.Add(rolCliente);
                await ctx.SaveChangesAsync();
            }
            ClienteRoleId = rolCliente.Id;

            var adminUser = new Usuario
            {
                Nombre = "Admin",
                Apellido = "ServiciosPromos",
                UserName = "admin.srvpromo@hairapp.local",
                NormalizedUserName = "ADMIN.SRVPROMO@HAIRAPP.LOCAL",
                Email = "admin.srvpromo@hairapp.local",
                NormalizedEmail = "ADMIN.SRVPROMO@HAIRAPP.LOCAL",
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

    public class ServicioPromocionIntegrationTests : IClassFixture<ServicioPromocionDatabaseFixture>
    {
        private readonly ServicioPromocionDatabaseFixture _fixture;

        public ServicioPromocionIntegrationTests(ServicioPromocionDatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        private static ServicioService CrearServicioService(ApplicationDbContext ctx) =>
            new(ctx, new AuditoriaService(ctx));

        private static PromocionService CrearPromocionService(ApplicationDbContext ctx) =>
            new(ctx, new AuditoriaService(ctx));

        private async Task<Cliente> CrearClienteTestAsync(ApplicationDbContext ctx, string sufijo)
        {
            var u = new Usuario
            {
                Nombre = "Cliente",
                Apellido = sufijo,
                UserName = $"cli.{sufijo}@hairapp.local",
                NormalizedUserName = $"CLI.{sufijo}@HAIRAPP.LOCAL".ToUpperInvariant(),
                Email = $"cli.{sufijo}@hairapp.local",
                NormalizedEmail = $"CLI.{sufijo}@HAIRAPP.LOCAL".ToUpperInvariant(),
                Estado = EstadosRegistro.Activo,
                IdRol = _fixture.ClienteRoleId,
                SecurityStamp = Guid.NewGuid().ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };
            ctx.Usuarios.Add(u);
            await ctx.SaveChangesAsync();

            var cliente = new Cliente
            {
                IdUsuario = u.Id,
                FechaNacimiento = new DateOnly(1995, 5, 10)
            };
            ctx.Clientes.Add(cliente);
            await ctx.SaveChangesAsync();
            return cliente;
        }

        private async Task<Peluquero> CrearPeluqueroTestAsync(ApplicationDbContext ctx, string sufijo)
        {
            var u = new Usuario
            {
                Nombre = "Peluquero",
                Apellido = sufijo,
                UserName = $"pel.{sufijo}@hairapp.local",
                NormalizedUserName = $"PEL.{sufijo}@HAIRAPP.LOCAL".ToUpperInvariant(),
                Email = $"pel.{sufijo}@hairapp.local",
                NormalizedEmail = $"PEL.{sufijo}@HAIRAPP.LOCAL".ToUpperInvariant(),
                Estado = EstadosRegistro.Activo,
                IdRol = _fixture.AdminRoleId,
                SecurityStamp = Guid.NewGuid().ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };
            ctx.Usuarios.Add(u);
            await ctx.SaveChangesAsync();

            var pel = new Peluquero
            {
                IdUsuario = u.Id,
                Comision = 30m,
                Especialidad = "Color"
            };
            ctx.Peluqueros.Add(pel);
            await ctx.SaveChangesAsync();
            return pel;
        }

        [Fact]
        public async Task Prueba01_ServiciosCrudValidacionesAsociacionesYBloqueoDesactivacion()
        {
            await using var ctx = _fixture.CreateTestContext();
            var srvSvc = CrearServicioService(ctx);
            var promoSvc = CrearPromocionService(ctx);

            // Insumos y equipamientos activos / inactivos para probar integridad de asociaciones
            var tipoInsumoActivo = new TipoInsumo
            {
                Nombre = "Tintura Nutritiva P01",
                Marca = "Loreal",
                UnidadMedida = "ml",
                ContenidoNeto = 60m,
                StockMinimo = 5,
                EstadoTipoInsumo = EstadosRegistro.Activo
            };
            var tipoInsumoInactivo = new TipoInsumo
            {
                Nombre = "Tintura Discontinuada P01",
                Marca = "Gen",
                UnidadMedida = "ml",
                ContenidoNeto = 60m,
                StockMinimo = 1,
                EstadoTipoInsumo = EstadosRegistro.Inactivo
            };
            var eqActivo = new Equipamiento
            {
                Nombre = "Secador Iónico P01",
                Marca = "Gama",
                NroSerie = "SRV-EQ-001",
                Cantidad = 2,
                Estado = EstadosEquipamiento.Activo
            };
            var eqInactivo = new Equipamiento
            {
                Nombre = "Secador Viejo P01",
                Marca = "Gama",
                NroSerie = "SRV-EQ-002",
                Cantidad = 1,
                Estado = EstadosEquipamiento.Inactivo
            };
            ctx.TiposInsumo.AddRange(tipoInsumoActivo, tipoInsumoInactivo);
            ctx.Equipamientos.AddRange(eqActivo, eqInactivo);
            await ctx.SaveChangesAsync();

            // 1. Validaciones obligatorias de precio (>0) y duración (>0)
            var resPrecioCero = await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv Precio Cero P01", Descripcion = "Desc", Precio = 0m, Duracion = 30 },
                null, null, _fixture.AdminUserId);
            Assert.False(resPrecioCero.Succeeded);

            var resDurCero = await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv Duracion Cero P01", Descripcion = "Desc", Precio = 1000m, Duracion = 0 },
                null, null, _fixture.AdminUserId);
            Assert.False(resDurCero.Succeeded);

            // 2. Rechazo de insumo inactivo / equipamiento inactivo
            var resInsumoInact = await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv Insumo Inact P01", Descripcion = "Desc", Precio = 5000m, Duracion = 30 },
                [tipoInsumoInactivo.IdTipoInsumo], null, _fixture.AdminUserId);
            Assert.False(resInsumoInact.Succeeded);

            var resEqInact = await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv Eq Inact P01", Descripcion = "Desc", Precio = 5000m, Duracion = 30 },
                null,
                [new ServicioEquipamientoInputVm { IdEquipamiento = eqInactivo.IdEquipamiento, CantidadRequerida = 1 }],
                _fixture.AdminUserId);
            Assert.False(resEqInact.Succeeded);

            // 3. Alta válida con insumos y equipamientos
            var resAlta = await srvSvc.CrearConAsociacionesAsync(
                new Servicio
                {
                    Nombre = "Corte   Moderno   P01",
                    Descripcion = "Corte personalizado con lavado",
                    Precio = 15000m,
                    Duracion = 45
                },
                [tipoInsumoActivo.IdTipoInsumo],
                [new ServicioEquipamientoInputVm { IdEquipamiento = eqActivo.IdEquipamiento, CantidadRequerida = 1 }],
                _fixture.AdminUserId);
            Assert.True(resAlta.Succeeded, resAlta.Message);
            var srv = resAlta.Data!;
            Assert.Equal("Corte Moderno P01", srv.Nombre);
            Assert.Equal(EstadosRegistro.Activo, srv.Estado);

            // Compatibilidad con PeluqueroServicio y funcionamiento sin promociones
            var peluquero = await CrearPeluqueroTestAsync(ctx, "P01");
            ctx.PeluqueroServicios.Add(new PeluqueroServicio { PeluqueroId = peluquero.Id, ServicioId = srv.Id_servicio });
            await ctx.SaveChangesAsync();
            Assert.Empty(await srvSvc.ObtenerPromocionesDeServicioAsync(srv.Id_servicio));

            // 4. Unicidad ignorando mayúsculas y espacios extras
            var resDuplicado = await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "corte moderno p01", Descripcion = "Otro", Precio = 12000m, Duracion = 30 },
                null, null, _fixture.AdminUserId);
            Assert.False(resDuplicado.Succeeded);

            // 5. Bloqueo de desactivación si tiene Turno Reservado/Confirmado
            var cliente = await CrearClienteTestAsync(ctx, "P01");
            var turnoActivo = new Turno
            {
                IdCliente = cliente.Id,
                Fecha = DateOnly.FromDateTime(DateTime.Today.AddDays(2)),
                Hora_Inicio = new TimeOnly(10, 0),
                Hora_Fin = new TimeOnly(10, 45),
                Estado = "Confirmado"
            };
            ctx.Turnos.Add(turnoActivo);
            await ctx.SaveChangesAsync();

            ctx.TurnoDetalles.Add(new TurnoDetalles
            {
                Id_Turno = turnoActivo.Id_Turno,
                Id_Servicio = srv.Id_servicio,
                Id_Peluquero = peluquero.Id
            });
            await ctx.SaveChangesAsync();

            var resDesactPorTurno = await srvSvc.DesactivarAsync(srv.Id_servicio, _fixture.AdminUserId);
            Assert.False(resDesactPorTurno.Succeeded);

            // Cancelar el turno libera el bloqueo de turno, pero se agrega promoción vigente activa
            turnoActivo.Estado = "Cancelado";
            await ctx.SaveChangesAsync();

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var resPromo = await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Bloqueo Srv P01",
                TipoDescuento = TiposDescuentoPromocion.MontoFijo,
                Valor = 10000m,
                FechaInicio = hoy.AddDays(-1),
                FechaFin = hoy.AddDays(5),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [srv.Id_servicio]
            }, _fixture.AdminUserId);
            Assert.True(resPromo.Succeeded, resPromo.Message);

            // Bloquear rebaja de precio que dejaría MontoFijo > Precio
            var resRebajaInvalida = await srvSvc.ActualizarConAsociacionesAsync(
                new Servicio
                {
                    Id_servicio = srv.Id_servicio,
                    Nombre = srv.Nombre,
                    Descripcion = srv.Descripcion,
                    Precio = 9000m,
                    Duracion = srv.Duracion,
                    Estado = EstadosRegistro.Activo
                },
                [tipoInsumoActivo.IdTipoInsumo],
                null,
                _fixture.AdminUserId);
            Assert.False(resRebajaInvalida.Succeeded);

            // Bloquear desactivación mientras forma parte de promoción activa vigente
            var resDesactPorPromo = await srvSvc.DesactivarAsync(srv.Id_servicio, _fixture.AdminUserId);
            Assert.False(resDesactPorPromo.Succeeded);

            // Desactivar la promoción permite desactivar lógicamente el servicio y luego reactivarlo
            Assert.True((await promoSvc.CambiarEstadoPromocionAsync(
                resPromo.Data!.Id_Promocion, EstadosRegistro.Inactivo, _fixture.AdminUserId)).Succeeded);

            var resBajaOk = await srvSvc.DesactivarAsync(srv.Id_servicio, _fixture.AdminUserId);
            Assert.True(resBajaOk.Succeeded, resBajaOk.Message);

            var (inactivos, countInact, _) = await srvSvc.ObtenerPaginadosAsync(1, 20, "Corte Moderno P01", EstadosRegistro.Inactivo);
            Assert.Equal(1, countInact);
            Assert.Single(inactivos);

            var resReactivarOk = await srvSvc.ReactivarAsync(srv.Id_servicio, _fixture.AdminUserId);
            Assert.True(resReactivarOk.Succeeded, resReactivarOk.Message);

            // Verificar registros de Auditoria
            var auditorias = await ctx.Set<Auditoria>().AsNoTracking()
                .Where(a => a.EntidadAfectada == "Servicio" && a.Descripcion != null && a.Descripcion.Contains($"#{srv.Id_servicio}"))
                .Select(a => a.TipoAccion)
                .ToListAsync();
            Assert.Contains("Alta", auditorias);
            Assert.Contains("Baja", auditorias);
            Assert.Contains("Reactivacion", auditorias);
        }

        [Fact]
        public async Task Prueba02_PromocionesCrudCombosTiposYBloqueoHistorico()
        {
            await using var ctx = _fixture.CreateTestContext();
            var srvSvc = CrearServicioService(ctx);
            var promoSvc = CrearPromocionService(ctx);

            var s1 = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv Combo A P02", Descripcion = "A", Precio = 12000m, Duracion = 30 }, null, null)).Data!;
            var s2 = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv Combo B P02", Descripcion = "B", Precio = 8000m, Duracion = 30 }, null, null)).Data!;
            var sInact = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv Combo Inact P02", Descripcion = "I", Precio = 5000m, Duracion = 20 }, null, null)).Data!;
            await srvSvc.DesactivarAsync(sInact.Id_servicio);

            var hoy = DateOnly.FromDateTime(DateTime.Today);

            // Rechazo de modalidades no implementadas (2x1 / 3x2), rango de fechas inválido, % > 100, MontoFijo > combo, servicio inactivo y combo vacío
            Assert.False((await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo 2x1 P02", TipoDescuento = "2x1", Valor = 50m,
                FechaInicio = hoy, FechaFin = hoy.AddDays(5), ServiciosIds = [s1.Id_servicio]
            })).Succeeded);

            Assert.False((await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Fechas P02", TipoDescuento = TiposDescuentoPromocion.Porcentual, Valor = 15m,
                FechaInicio = hoy.AddDays(5), FechaFin = hoy, ServiciosIds = [s1.Id_servicio]
            })).Succeeded);

            Assert.False((await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Over100 P02", TipoDescuento = TiposDescuentoPromocion.Porcentual, Valor = 120m,
                FechaInicio = hoy, FechaFin = hoy.AddDays(5), ServiciosIds = [s1.Id_servicio]
            })).Succeeded);

            Assert.False((await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Fijo Excesivo P02", TipoDescuento = TiposDescuentoPromocion.MontoFijo, Valor = 25000m,
                FechaInicio = hoy, FechaFin = hoy.AddDays(5), ServiciosIds = [s1.Id_servicio, s2.Id_servicio]
            })).Succeeded);

            Assert.False((await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Sin Servicios P02", TipoDescuento = TiposDescuentoPromocion.Porcentual, Valor = 10m,
                FechaInicio = hoy, FechaFin = hoy.AddDays(5), ServiciosIds = []
            })).Succeeded);

            Assert.False((await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Srv Inact P02", TipoDescuento = TiposDescuentoPromocion.Porcentual, Valor = 10m,
                FechaInicio = hoy, FechaFin = hoy.AddDays(5), ServiciosIds = [sInact.Id_servicio]
            })).Succeeded);

            // Alta válida
            var alta = await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Combo Otoño P02",
                Descripcion = "Aplica con ambos servicios",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 25m,
                FechaInicio = hoy,
                FechaFin = hoy.AddDays(10),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [s1.Id_servicio, s2.Id_servicio, s1.Id_servicio] // duplicado se deduplica
            }, _fixture.AdminUserId);
            Assert.True(alta.Succeeded, alta.Message);
            var idPromo = alta.Data!.Id_Promocion;

            var detalle = await promoSvc.ObtenerPromocionPorIdAsync(idPromo);
            Assert.NotNull(detalle);
            Assert.Equal(2, detalle!.Servicios.Count);
            Assert.Equal(20000m, detalle.BasePromocionable);
            Assert.Equal(5000m, detalle.DescuentoEstimadoCombo);
            Assert.Equal(15000m, detalle.ImporteFinalCombo);

            // Nombre duplicado rechazado
            Assert.False((await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "  combo otoño p02 ", TipoDescuento = TiposDescuentoPromocion.Porcentual, Valor = 10m,
                FechaInicio = hoy, FechaFin = hoy.AddDays(3), ServiciosIds = [s1.Id_servicio]
            })).Succeeded);

            // Modificación libre antes de tener asignaciones usadas
            var editLibre = await promoSvc.ModificarPromocionAsync(new PromocionEditarDto
            {
                IdPromocion = idPromo,
                Nombre = "Combo Otoño Editado P02",
                Descripcion = "Actualizada",
                TipoDescuento = TiposDescuentoPromocion.MontoFijo,
                Valor = 3000m,
                FechaInicio = hoy,
                FechaFin = hoy.AddDays(15),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [s1.Id_servicio, s2.Id_servicio]
            }, _fixture.AdminUserId);
            Assert.True(editLibre.Succeeded, editLibre.Message);

            // Simular asignación consumida en ClientePromocion -> bloquea cambio de tipo, valor y servicios
            var cliente = await CrearClienteTestAsync(ctx, "P02");
            ctx.ClientePromociones.Add(new ClientePromocion
            {
                IdPromocion = idPromo,
                IdCliente = cliente.Id,
                Estado = EstadosClientePromocion.Utilizada,
                AnioBeneficio = hoy.Year,
                FechaAsignacion = hoy
            });
            await ctx.SaveChangesAsync();

            var editBloqueadoValor = await promoSvc.ModificarPromocionAsync(new PromocionEditarDto
            {
                IdPromocion = idPromo,
                Nombre = "Combo Otoño Editado P02",
                TipoDescuento = TiposDescuentoPromocion.MontoFijo,
                Valor = 4500m,
                FechaInicio = hoy,
                FechaFin = hoy.AddDays(15),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [s1.Id_servicio, s2.Id_servicio]
            }, _fixture.AdminUserId);
            Assert.False(editBloqueadoValor.Succeeded);

            var editBloqueadoServicios = await promoSvc.ModificarPromocionAsync(new PromocionEditarDto
            {
                IdPromocion = idPromo,
                Nombre = "Combo Otoño Editado P02",
                TipoDescuento = TiposDescuentoPromocion.MontoFijo,
                Valor = 3000m,
                FechaInicio = hoy,
                FechaFin = hoy.AddDays(15),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [s1.Id_servicio]
            }, _fixture.AdminUserId);
            Assert.False(editBloqueadoServicios.Succeeded);

            // Sí permite extender fecha o cambiar nombre/estado manteniendo reglas económicas intactas
            var editNombreFecha = await promoSvc.ModificarPromocionAsync(new PromocionEditarDto
            {
                IdPromocion = idPromo,
                Nombre = "Combo Otoño Vigencia Extendida P02",
                Descripcion = "Solo metadatos",
                TipoDescuento = TiposDescuentoPromocion.MontoFijo,
                Valor = 3000m,
                FechaInicio = hoy,
                FechaFin = hoy.AddDays(20),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [s1.Id_servicio, s2.Id_servicio]
            }, _fixture.AdminUserId);
            Assert.True(editNombreFecha.Succeeded, editNombreFecha.Message);

            // Desactivación y reactivación
            Assert.True((await promoSvc.CambiarEstadoPromocionAsync(idPromo, EstadosRegistro.Inactivo, _fixture.AdminUserId)).Succeeded);
            var listadoInact = await promoSvc.ObtenerPromocionesAsync(new PromocionFiltroDto { Estado = EstadosRegistro.Inactivo, Search = "Extendida P02" });
            Assert.Single(listadoInact.Items);
            Assert.True((await promoSvc.CambiarEstadoPromocionAsync(idPromo, EstadosRegistro.Activo, _fixture.AdminUserId)).Succeeded);
        }

        [Fact]
        public async Task Prueba03_ElegibilidadPorFechaPrestacionComboObligatorioYClientePromocion()
        {
            await using var ctx = _fixture.CreateTestContext();
            var srvSvc = CrearServicioService(ctx);
            var promoSvc = CrearPromocionService(ctx);

            var srvA = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Alisado P03", Descripcion = "A", Precio = 18000m, Duracion = 60 }, null, null)).Data!;
            var srvB = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Nutrición P03", Descripcion = "B", Precio = 7000m, Duracion = 30 }, null, null)).Data!;
            var srvExtra = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte Extra P03", Descripcion = "C", Precio = 10000m, Duracion = 30 }, null, null)).Data!;

            // Vigencia futura respecto de DateTime.Today: solo válida en esa fecha de prestación
            var fechaInicio = new DateOnly(2027, 3, 10);
            var fechaFin = new DateOnly(2027, 3, 20);
            var promo = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Futura Marzo P03",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 20m,
                FechaInicio = fechaInicio,
                FechaFin = fechaFin,
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [srvA.Id_servicio, srvB.Id_servicio]
            })).Data!;

            // 1. Evaluada por fecha de prestación (NO por fecha actual de reserva): en rango -> aplica aunque Today sea 2026
            var enRango = await promoSvc.EvaluarPromocionAsync(
                promo.Id_Promocion,
                new DateOnly(2027, 3, 15),
                [srvA.Id_servicio, srvB.Id_servicio]);
            Assert.NotNull(enRango);
            Assert.True(enRango!.EsAplicable);
            Assert.Equal(5000m, enRango.ImporteDescuento);

            // 2. Fuera de rango (antes / después) -> rechazada
            var antesRango = await promoSvc.EvaluarPromocionAsync(
                promo.Id_Promocion,
                new DateOnly(2027, 3, 9),
                [srvA.Id_servicio, srvB.Id_servicio]);
            Assert.False(antesRango!.EsAplicable);
            Assert.Contains(antesRango.Condiciones, c => c.Codigo == "VIGENCIA_FECHA_INICIO" && !c.Cumplida);

            var despuesRango = await promoSvc.EvaluarPromocionAsync(
                promo.Id_Promocion,
                new DateOnly(2027, 3, 21),
                [srvA.Id_servicio, srvB.Id_servicio]);
            Assert.False(despuesRango!.EsAplicable);
            Assert.Contains(despuesRango.Condiciones, c => c.Codigo == "VIGENCIA_FECHA_FIN" && !c.Cumplida);

            // 2b. Promoción inactiva dentro de fechas válidas -> rechazada (ESTADO_PROMOCION)
            var promoInactivaP03 = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Inactiva Marzo P03",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 15m,
                FechaInicio = fechaInicio,
                FechaFin = fechaFin,
                Estado = EstadosRegistro.Inactivo,
                ServiciosIds = [srvA.Id_servicio]
            })).Data!;

            var evalInactiva = await promoSvc.EvaluarPromocionAsync(
                promoInactivaP03.Id_Promocion,
                new DateOnly(2027, 3, 15),
                [srvA.Id_servicio]);
            Assert.NotNull(evalInactiva);
            Assert.False(evalInactiva!.EsAplicable);
            Assert.Equal(0m, evalInactiva.ImporteDescuento);
            Assert.Contains(evalInactiva.Condiciones, c => c.Codigo == "ESTADO_PROMOCION" && !c.Cumplida);

            // 3. Combo obligatorio incompleto (falta srvB) -> rechazada
            var comboIncompleto = await promoSvc.EvaluarPromocionAsync(
                promo.Id_Promocion,
                new DateOnly(2027, 3, 15),
                [srvA.Id_servicio, srvExtra.Id_servicio]);
            Assert.False(comboIncompleto!.EsAplicable);
            Assert.Equal(0m, comboIncompleto.ImporteDescuento);
            Assert.Contains(comboIncompleto.Condiciones, c => c.Codigo == "COMBO_OBLIGATORIO" && !c.Cumplida);

            // 4. Validación de días de semana (2027-03-15 es Lunes)
            Assert.True(promoSvc.ValidarDiasSemana(new DateOnly(2027, 3, 15), [DayOfWeek.Monday, DayOfWeek.Wednesday]).Cumplida);
            var diaRechazado = await promoSvc.EvaluarPromocionAsync(
                promo.Id_Promocion,
                new DateOnly(2027, 3, 15),
                [srvA.Id_servicio, srvB.Id_servicio],
                diasPermitidos: [DayOfWeek.Tuesday, DayOfWeek.Thursday]);
            Assert.False(diaRechazado!.EsAplicable);
            Assert.Contains(diaRechazado.Condiciones, c => c.Codigo == "DIAS_SEMANA" && !c.Cumplida);

            // 5. Validación de ClientePromocion en solo lectura (requiereAsignacionCliente = true)
            var cliente = await CrearClienteTestAsync(ctx, "P03");
            var sinAsignacion = await promoSvc.EvaluarPromocionAsync(
                promo.Id_Promocion,
                new DateOnly(2027, 3, 15),
                [srvA.Id_servicio, srvB.Id_servicio],
                idCliente: cliente.Id,
                requiereAsignacionCliente: true);
            Assert.False(sinAsignacion!.EsAplicable);
            Assert.Null(sinAsignacion.IdClientePromocionDisponible);

            var cpDisponible = new ClientePromocion
            {
                IdPromocion = promo.Id_Promocion,
                IdCliente = cliente.Id,
                IdTurno = null,
                Estado = EstadosClientePromocion.Disponible,
                AnioBeneficio = 2027,
                FechaAsignacion = new DateOnly(2027, 3, 1)
            };
            ctx.ClientePromociones.Add(cpDisponible);
            await ctx.SaveChangesAsync();

            var conAsignacion = await promoSvc.EvaluarPromocionAsync(
                promo.Id_Promocion,
                new DateOnly(2027, 3, 15),
                [srvA.Id_servicio, srvB.Id_servicio],
                idCliente: cliente.Id,
                requiereAsignacionCliente: true);
            Assert.True(conAsignacion!.EsAplicable);
            Assert.Equal(cpDisponible.IdClientePromocion, conAsignacion.IdClientePromocionDisponible);

            // Confirmar que EvaluarPromocionAsync NO mutó el estado ni IdTurno de ClientePromocion
            var cpPersistido = await ctx.ClientePromociones.AsNoTracking()
                .FirstAsync(cp => cp.IdClientePromocion == cpDisponible.IdClientePromocion);
            Assert.Null(cpPersistido.IdTurno);
            Assert.Equal(EstadosClientePromocion.Disponible, cpPersistido.Estado);
        }

        [Fact]
        public async Task Prueba04_CalculoDescuentoPrecisionMonetariaYMultiplesPromociones()
        {
            await using var ctx = _fixture.CreateTestContext();
            var srvSvc = CrearServicioService(ctx);
            var promoSvc = CrearPromocionService(ctx);

            // Caso exacto de especificación:
            // Servicio A = $12.000, Servicio B = $8.000, Servicio C extra = $35.000 (no incluido en promo)
            var srvA = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv A $12000 P04", Descripcion = "A", Precio = 12000m, Duracion = 30 }, null, null)).Data!;
            var srvB = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv B $8000 P04", Descripcion = "B", Precio = 8000m, Duracion = 20 }, null, null)).Data!;
            var srvC = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv C $35000 Extra P04", Descripcion = "C", Precio = 35000m, Duracion = 90 }, null, null)).Data!;

            var fechaPrest = new DateOnly(2026, 12, 10);

            var promo40 = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo 40% Combo A+B P04",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 40m,
                FechaInicio = new DateOnly(2026, 12, 1),
                FechaFin = new DateOnly(2026, 12, 20),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [srvA.Id_servicio, srvB.Id_servicio]
            })).Data!;

            var promoFija5000 = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo $5000 Fijo A+B P04",
                TipoDescuento = TiposDescuentoPromocion.MontoFijo,
                Valor = 5000m,
                FechaInicio = new DateOnly(2026, 12, 1),
                FechaFin = new DateOnly(2026, 12, 20),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [srvA.Id_servicio, srvB.Id_servicio]
            })).Data!;

            var promoNoVigente = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Vencida Nov P04",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 10m,
                FechaInicio = new DateOnly(2026, 11, 1),
                FechaFin = new DateOnly(2026, 11, 20),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [srvA.Id_servicio]
            })).Data!;

            // Evaluación puntual de Promo 40% sobre A + B + C:
            // Subtotal = 55.000 | Base promocionable = 20.000 | Descuento = 8.000 (NO sobre C) | Total final = 47.000
            var eval40 = await promoSvc.EvaluarPromocionAsync(
                promo40.Id_Promocion,
                fechaPrest,
                [srvA.Id_servicio, srvB.Id_servicio, srvC.Id_servicio]);
            Assert.NotNull(eval40);
            Assert.True(eval40!.EsAplicable);
            Assert.Equal(55000m, eval40.SubtotalServiciosSolicitados);
            Assert.Equal(20000m, eval40.BasePromocionable);
            Assert.Equal(8000m, eval40.ImporteDescuento);
            Assert.Equal(47000m, eval40.ImporteFinal);
            Assert.Equal(2, eval40.ServiciosBeneficiados.Count);
            Assert.Single(eval40.ServiciosExcluidos);
            Assert.Equal(srvC.Id_servicio, eval40.ServiciosExcluidos[0].IdServicio);

            // Ausencia de aplicación automática por mera asociación de servicios ni persistencia implícita en BD
            var cpCountAntes = await ctx.ClientePromociones.CountAsync();
            var precioAAntes = await ctx.Servicios.AsNoTracking()
                .Where(s => s.Id_servicio == srvA.Id_servicio)
                .Select(s => s.Precio)
                .FirstAsync();

            // Evaluación conjunta (sin acumulación automática: MaximoPromocionesPorTurno = 1)
            var todas = await promoSvc.ObtenerPromocionesAplicablesAsync(
                fechaPrest,
                [srvA.Id_servicio, srvB.Id_servicio, srvC.Id_servicio]);

            Assert.Equal(cpCountAntes, await ctx.ClientePromociones.CountAsync());
            Assert.Equal(12000m, precioAAntes);
            Assert.Equal(12000m, await ctx.Servicios.AsNoTracking()
                .Where(s => s.Id_servicio == srvA.Id_servicio)
                .Select(s => s.Precio)
                .FirstAsync());

            Assert.Equal(1, todas.MaximoPromocionesPorTurno);
            Assert.Equal(55000m, todas.SubtotalSinDescuento);
            Assert.Equal(2, todas.PromocionesAplicables.Count);
            Assert.Equal(promo40.Id_Promocion, todas.PromocionesAplicables[0].IdPromocion);
            Assert.Equal(8000m, todas.PromocionesAplicables[0].ImporteDescuento);
            Assert.Equal(47000m, todas.PromocionesAplicables[0].ImporteFinal);
            Assert.Equal(promoFija5000.Id_Promocion, todas.PromocionesAplicables[1].IdPromocion);
            Assert.Equal(5000m, todas.PromocionesAplicables[1].ImporteDescuento);
            Assert.Equal(50000m, todas.PromocionesAplicables[1].ImporteFinal);
            Assert.Contains(todas.PromocionesNoAplicables, p => p.IdPromocion == promoNoVigente.Id_Promocion);

            // Cálculo directo: protección contra monto fijo superior a base (nunca resultado negativo)
            var calcExceso = promoSvc.CalcularDescuento(
                TiposDescuentoPromocion.MontoFijo,
                25000m,
                [new ServicioSolicitadoDto { IdServicio = srvA.Id_servicio, Nombre = srvA.Nombre, Precio = 12000m }],
                [
                    new ServicioSolicitadoDto { IdServicio = srvA.Id_servicio, Nombre = srvA.Nombre, Precio = 12000m },
                    new ServicioSolicitadoDto { IdServicio = srvC.Id_servicio, Nombre = srvC.Nombre, Precio = 35000m }
                ]);
            Assert.False(calcExceso.EsValido);
            Assert.Equal(0m, calcExceso.ImporteDescuento);
            Assert.True(calcExceso.ImporteFinal >= 0m);
        }

        [Fact]
        public async Task Prueba05_IntegracionHttpRealYControladores_ServiciosYPromociones()
        {
            await using var ctx = _fixture.CreateTestContext();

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
                ApplicationName = typeof(PromocionesController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            builder.Services.AddDbContext<ApplicationDbContext>(opt =>
                opt.UseNpgsql(ServicioPromocionDatabaseFixture.TestConnectionString));
            builder.Services.AddDefaultIdentity<Usuario>(o => o.SignIn.RequireConfirmedAccount = false)
                .AddRoles<Rol>()
                .AddEntityFrameworkStores<ApplicationDbContext>();
            builder.Services.ConfigureApplicationCookie(o =>
            {
                o.LoginPath = "/Identity/Account/Login";
                o.AccessDeniedPath = "/Identity/Account/AccessDenied";
            });
            builder.Services.AddScoped<RolService>();
            builder.Services.AddScoped<PermisoService>();
            builder.Services.AddScoped<AuditoriaService>();
            builder.Services.AddScoped<TipoInsumoService>();
            builder.Services.AddScoped<EquipamientoService>();
            builder.Services.AddScoped<ServicioService>();
            builder.Services.AddScoped<PromocionService>();
            builder.Services.AddControllersWithViews()
                .AddApplicationPart(typeof(PromocionesController).Assembly);
            builder.Services.AddRazorPages();

            await using var app = builder.Build();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
            app.MapRazorPages();

            using (var scope = app.Services.CreateScope())
            {
                var rolSvc = scope.ServiceProvider.GetRequiredService<RolService>();
                var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
                var rolAdm = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");

                var email = "http.srvpromo@hairapp.local";
                if (await userMgr.FindByEmailAsync(email) == null)
                {
                    var u = new Usuario
                    {
                        Nombre = "Admin",
                        Apellido = "HttpP05",
                        UserName = email,
                        Email = email,
                        EmailConfirmed = true,
                        Estado = EstadosRegistro.Activo,
                        IdRol = rolAdm.Id
                    };
                    var res = await userMgr.CreateAsync(u, "HairAppTest#2026");
                    Assert.True(res.Succeeded, string.Join("; ", res.Errors.Select(e => e.Description)));
                }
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

                // 1. Anónimo -> redirige a Login
                using (var anon = CrearCliente(address))
                {
                    var gPromo = await anon.GetAsync("/Promociones");
                    Assert.Equal(HttpStatusCode.Redirect, gPromo.StatusCode);
                    Assert.Contains("/Identity/Account/Login", gPromo.Headers.Location?.ToString());

                    var gSrv = await anon.GetAsync("/Servicios");
                    Assert.Equal(HttpStatusCode.Redirect, gSrv.StatusCode);
                    Assert.Contains("/Identity/Account/Login", gSrv.Headers.Location?.ToString());
                }

                // 2. Usuario autenticado -> CRUD HTTP completo en Servicios y Promociones + Simulador
                using var client = CrearCliente(address);
                var loginGet = await client.GetAsync("/Identity/Account/Login");
                var tokenLogin = ExtraerToken(await loginGet.Content.ReadAsStringAsync());
                var loginPost = await client.PostAsync("/Identity/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Input.Email"] = "http.srvpromo@hairapp.local",
                    ["Input.Password"] = "HairAppTest#2026",
                    ["Input.RememberMe"] = "false",
                    ["__RequestVerificationToken"] = tokenLogin
                }));
                Assert.Equal(HttpStatusCode.Redirect, loginPost.StatusCode);

                // Crear 3 servicios por POST /Servicios/Crear
                var srvPage = await client.GetAsync("/Servicios");
                Assert.Equal(HttpStatusCode.OK, srvPage.StatusCode);
                var tokenSrv = ExtraerToken(await srvPage.Content.ReadAsStringAsync());

                async Task<int> CrearServicioHttpAsync(string nombre, decimal precio, int duracion)
                {
                    var p = await client.PostAsync("/Servicios/Crear", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenSrv,
                        ["Nombre"] = nombre,
                        ["Precio"] = precio.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                        ["Duracion"] = duracion.ToString(),
                        ["Descripcion"] = $"Desc {nombre}"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, p.StatusCode);
                    var s = await ctx.Servicios.AsNoTracking().FirstOrDefaultAsync(x => x.Nombre == nombre);
                    Assert.NotNull(s);
                    return s!.Id_servicio;
                }

                var idA = await CrearServicioHttpAsync("Http Srv A P05", 12000m, 30);
                var idB = await CrearServicioHttpAsync("Http Srv B P05", 8000m, 20);
                var idC = await CrearServicioHttpAsync("Http Srv C Extra P05", 35000m, 90);

                // Crear promoción por POST /Promociones/Crear
                var promoPage = await client.GetAsync("/Promociones");
                Assert.Equal(HttpStatusCode.OK, promoPage.StatusCode);
                var promoHtml = await promoPage.Content.ReadAsStringAsync();
                Assert.Contains("Http Srv A P05", promoHtml);
                var tokenPromo = ExtraerToken(promoHtml);

                var postPromo = await client.PostAsync("/Promociones/Crear", new FormUrlEncodedContent(new List<KeyValuePair<string, string>>
                {
                    new("__RequestVerificationToken", tokenPromo),
                    new("Nombre", "Http Promo 40% P05"),
                    new("Descripcion", "Combo HTTP real"),
                    new("TipoDescuento", TiposDescuentoPromocion.Porcentual),
                    new("Valor", "40"),
                    new("FechaInicio", "2026-12-01"),
                    new("FechaFin", "2026-12-31"),
                    new("Estado", EstadosRegistro.Activo),
                    new("ServiciosIds", idA.ToString()),
                    new("ServiciosIds", idB.ToString())
                }));
                Assert.Equal(HttpStatusCode.Redirect, postPromo.StatusCode);

                var promoBd = await ctx.Promociones.AsNoTracking().FirstOrDefaultAsync(p => p.Nombre == "Http Promo 40% P05");
                Assert.NotNull(promoBd);

                // Editar promoción por POST /Promociones/Editar y verificar persistencia
                var editPromoPost = await client.PostAsync("/Promociones/Editar", new FormUrlEncodedContent(new List<KeyValuePair<string, string>>
                {
                    new("__RequestVerificationToken", tokenPromo),
                    new("IdPromocion", promoBd!.Id_Promocion.ToString()),
                    new("Nombre", "Http Promo 40% Editada P05"),
                    new("Descripcion", "Combo HTTP real actualizado"),
                    new("TipoDescuento", TiposDescuentoPromocion.Porcentual),
                    new("Valor", "40"),
                    new("FechaInicio", "2026-12-01"),
                    new("FechaFin", "2026-12-31"),
                    new("Estado", EstadosRegistro.Activo),
                    new("ServiciosIds", idA.ToString()),
                    new("ServiciosIds", idB.ToString())
                }));
                Assert.Equal(HttpStatusCode.Redirect, editPromoPost.StatusCode);
                var promoEditada = await ctx.Promociones.AsNoTracking().FirstAsync(p => p.Id_Promocion == promoBd.Id_Promocion);
                Assert.Equal("Http Promo 40% Editada P05", promoEditada.Nombre);

                // Verificar Details, DetalleJson y Servicios/ObtenerDetalleAsociaciones
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/Promociones/Details/{promoBd.Id_Promocion}")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/Promociones/DetalleJson/{promoBd.Id_Promocion}")).StatusCode);

                var asocResp = await client.GetAsync($"/Servicios/ObtenerDetalleAsociaciones?id={idA}");
                Assert.Equal(HttpStatusCode.OK, asocResp.StatusCode);
                Assert.Contains("Http Promo 40% Editada P05", await asocResp.Content.ReadAsStringAsync());

                // Ejecutar SimularAplicacion con Antiforgery header (en solo lectura)
                var simReq = new HttpRequestMessage(HttpMethod.Post, "/Promociones/SimularAplicacion")
                {
                    Content = JsonContent.Create(new
                    {
                        fechaPrestacion = "2026-12-15",
                        serviciosIds = new[] { idA, idB, idC },
                        idPromocion = promoBd.Id_Promocion
                    })
                };
                simReq.Headers.Add("RequestVerificationToken", tokenPromo);
                var simResp = await client.SendAsync(simReq);
                Assert.Equal(HttpStatusCode.OK, simResp.StatusCode);

                using var json = JsonDocument.Parse(await simResp.Content.ReadAsStringAsync());
                var aplicables = json.RootElement.GetProperty("promocionesAplicables");
                Assert.Equal(1, aplicables.GetArrayLength());
                Assert.Equal(8000m, aplicables[0].GetProperty("importeDescuento").GetDecimal());
                Assert.Equal(47000m, aplicables[0].GetProperty("importeFinal").GetDecimal());

                // Desactivar promoción HTTP, desactivar/reactivar Servicio HTTP y reactivar Promoción HTTP
                var desPromo = await client.PostAsync("/Promociones/Desactivar", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = tokenPromo,
                    ["id"] = promoBd.Id_Promocion.ToString()
                }));
                Assert.Equal(HttpStatusCode.Redirect, desPromo.StatusCode);
                Assert.Equal(EstadosRegistro.Inactivo,
                    (await ctx.Promociones.AsNoTracking().FirstAsync(p => p.Id_Promocion == promoBd.Id_Promocion)).Estado);

                var desSrv = await client.PostAsync("/Servicios/Eliminar", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = tokenSrv,
                    ["id"] = idA.ToString()
                }));
                Assert.Equal(HttpStatusCode.Redirect, desSrv.StatusCode);
                Assert.Equal(EstadosRegistro.Inactivo,
                    (await ctx.Servicios.AsNoTracking().FirstAsync(s => s.Id_servicio == idA)).Estado);

                var reacSrv = await client.PostAsync("/Servicios/Reactivar", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = tokenSrv,
                    ["id"] = idA.ToString()
                }));
                Assert.Equal(HttpStatusCode.Redirect, reacSrv.StatusCode);
                Assert.Equal(EstadosRegistro.Activo,
                    (await ctx.Servicios.AsNoTracking().FirstAsync(s => s.Id_servicio == idA)).Estado);

                var reacPromo = await client.PostAsync("/Promociones/Reactivar", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = tokenPromo,
                    ["id"] = promoBd.Id_Promocion.ToString()
                }));
                Assert.Equal(HttpStatusCode.Redirect, reacPromo.StatusCode);
                Assert.Equal(EstadosRegistro.Activo,
                    (await ctx.Promociones.AsNoTracking().FirstAsync(p => p.Id_Promocion == promoBd.Id_Promocion)).Estado);
            }
            finally
            {
                await app.StopAsync();
            }
        }
    }
}
