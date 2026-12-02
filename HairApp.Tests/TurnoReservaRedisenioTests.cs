using System.Net;
using System.Net.Http.Json;
using System.Text;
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
    public class TurnoReservaRedisenioDatabaseFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_turnos_ux;Username=postgres;Password=postgres;Include Error Detail=true";

        public int AdminUserId { get; private set; }
        public int AdminRoleId { get; private set; }

        private ServiceProvider? _provider;

        public IServiceScope CreateScope()
        {
            if (TestConnectionString.Contains("Database=HairApp_db", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Seguridad: las pruebas de escritura no deben apuntar a HairApp_db.");

            if (_provider == null)
            {
                var services = new ServiceCollection();
                services.AddLogging();
                services.AddDataProtection();
                services.AddDbContext<ApplicationDbContext>(opt => opt.UseNpgsql(TestConnectionString));
                services.AddIdentityCore<Usuario>(o =>
                    {
                        o.Stores.MaxLengthForKeys = 128;
                        o.Password.RequireDigit = true;
                        o.Password.RequiredLength = 6;
                        o.Password.RequireNonAlphanumeric = false;
                        o.Password.RequireUppercase = false;
                    })
                    .AddRoles<Rol>()
                    .AddEntityFrameworkStores<ApplicationDbContext>()
                    .AddDefaultTokenProviders();
                services.AddScoped<RolService>();
                services.AddScoped<PermisoService>();
                services.AddScoped<AuditoriaService>();
                services.AddScoped<TipoInsumoService>();
                services.AddScoped<InventarioService>();
                services.AddScoped<TipoEquipamientoService>();
                services.AddScoped<EquipamientoService>();
                services.AddScoped<ClienteService>();
                services.AddScoped<ServicioService>();
                services.AddScoped<PromocionService>();
                services.AddScoped<AgendaPeluqueroService>();
                services.AddScoped<PeluqueroService>();
                services.AddScoped<TurnoService>();
                _provider = services.BuildServiceProvider();
            }

            return _provider.CreateScope();
        }

        public async Task InitializeAsync()
        {
            using var scope = CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await ctx.Database.EnsureDeletedAsync();
            await ctx.Database.MigrateAsync();

            var rolSvc = scope.ServiceProvider.GetRequiredService<RolService>();
            var rolAdmin = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador pruebas UX turnos");
            AdminRoleId = rolAdmin.Id;

            var adminUser = new Usuario
            {
                Nombre = "Admin",
                Apellido = "TurnosUx",
                UserName = "admin.turnosux@hairapp.local",
                NormalizedUserName = "ADMIN.TURNOSUX@HAIRAPP.LOCAL",
                Email = "admin.turnosux@hairapp.local",
                NormalizedEmail = "ADMIN.TURNOSUX@HAIRAPP.LOCAL",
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
            using (var scope = CreateScope())
            {
                var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await ctx.Database.EnsureDeletedAsync();
            }

            if (_provider != null)
            {
                await _provider.DisposeAsync();
                _provider = null;
            }
        }
    }

    public class TurnoReservaRedisenioTests : IClassFixture<TurnoReservaRedisenioDatabaseFixture>
    {
        private readonly TurnoReservaRedisenioDatabaseFixture _fixture;

        public TurnoReservaRedisenioTests(TurnoReservaRedisenioDatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        private static List<HorarioSemanalInputDto> HorariosSemanaCompleta(TimeOnly ini, TimeOnly fin) =>
            DiasSemanaIso.Todos.Select(d => new HorarioSemanalInputDto
            {
                DiaSemana = d,
                TipoTurno = TiposTurnoHorario.JornadaCompleta,
                HoraInicio = ini,
                HoraFin = fin
            }).ToList();

        private static async Task<Peluquero> CrearPeluqueroAsync(
            PeluqueroService pelSvc,
            int idAdmin,
            string sufijo,
            List<int> serviciosIds,
            DateOnly hoy)
        {
            var res = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Pel",
                Apellido = sufijo,
                Dni = Math.Abs(sufijo.GetHashCode()).ToString().PadLeft(8, '5')[..8],
                Telefono = "351" + Math.Abs((sufijo + "T").GetHashCode()).ToString().PadLeft(7, '6')[..7],
                Email = $"pel.{sufijo.ToLowerInvariant()}@hairapp.local",
                Password = "HairAppPel#2026",
                ConfirmPassword = "HairAppPel#2026",
                Estado = EstadosRegistro.Activo,
                FechaContratacion = hoy,
                Comision = 30m,
                ServiciosIds = serviciosIds,
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddMonths(2),
                AgendaEstado = EstadosRegistro.Activo,
                Horarios = HorariosSemanaCompleta(new TimeOnly(9, 0), new TimeOnly(18, 0))
            }, idAdmin);

            Assert.True(res.Succeeded, res.Message);
            return res.Data!;
        }

        private static async Task<LoteInsumo> CrearLoteDirectoAsync(
            ApplicationDbContext ctx,
            int idTipoInsumo,
            decimal cantidadPorEnvase,
            int cantidadEnvases,
            DateOnly fechaIngreso,
            DateOnly? fechaVencimiento,
            string nroLote)
        {
            var compra = new Compra
            {
                FechaCompra = fechaIngreso,
                Proveedor = "Proveedor Test",
                Comprobante = "CMP-" + nroLote,
                Total = 1000m * cantidadEnvases
            };
            ctx.Compras.Add(compra);
            await ctx.SaveChangesAsync();

            var lote = new LoteInsumo
            {
                IdTipoInsumo = idTipoInsumo,
                IdCompra = compra.IdCompra,
                NroLote = nroLote,
                FechaIngreso = fechaIngreso,
                FechaVencimiento = fechaVencimiento,
                CantidadEnvases = cantidadEnvases,
                CostoUnitario = 1000m
            };
            ctx.LotesInsumo.Add(lote);
            await ctx.SaveChangesAsync();

            for (int n = 1; n <= cantidadEnvases; n++)
            {
                ctx.Insumos.Add(new Insumo
                {
                    IdLote = lote.IdLote,
                    CantidadRestante = cantidadPorEnvase,
                    Estado = EstadosInsumo.Cerrado
                });
            }
            await ctx.SaveChangesAsync();
            return lote;
        }

        [Fact]
        public async Task Prueba01_DisponibilidadInsumosSinStockVencidosMixtosAcumuladosYNoMutacion()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tipoInsSvc = scope.ServiceProvider.GetRequiredService<TipoInsumoService>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var turnoSvc = scope.ServiceProvider.GetRequiredService<TurnoService>();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var fechaConsulta = hoy.AddDays(3);
            var actor = await turnoSvc.ObtenerContextoActorAsync(_fixture.AdminUserId);
            Assert.NotNull(actor);

            // Tipos de insumo: Tintura (mixto vencido+vigente), Keratina (solo vencida), Decolorante (0 stock), Ampolla (acumulado)
            var tTintura = new TipoInsumo { Nombre = "Tintura UX01", UnidadMedida = "ml", ContenidoNeto = 100m, StockMinimo = 1 };
            var tKeratina = new TipoInsumo { Nombre = "Keratina UX01", UnidadMedida = "ml", ContenidoNeto = 100m, StockMinimo = 1 };
            var tDecolorante = new TipoInsumo { Nombre = "Decolorante UX01", UnidadMedida = "g", ContenidoNeto = 50m, StockMinimo = 1 };
            var tAmpolla = new TipoInsumo { Nombre = "Ampolla UX01", UnidadMedida = "ml", ContenidoNeto = 50m, StockMinimo = 1 };
            await tipoInsSvc.CrearAsync(tTintura);
            await tipoInsSvc.CrearAsync(tKeratina);
            await tipoInsSvc.CrearAsync(tDecolorante);
            await tipoInsSvc.CrearAsync(tAmpolla);

            // Tintura: 1 envase vencido de 100 ml + 1 envase vigente de 80 ml => solo 80 ml utilizables (CP-10)
            await CrearLoteDirectoAsync(ctx, tTintura.IdTipoInsumo, 100m, 1, hoy.AddMonths(-6), hoy.AddDays(-2), "TIN-VENC");
            await CrearLoteDirectoAsync(ctx, tTintura.IdTipoInsumo, 80m, 1, hoy.AddDays(-10), hoy.AddMonths(3), "TIN-VIG");

            // Keratina: únicamente lote vencido de 100 ml => indisponible por vencimiento (CP-09)
            await CrearLoteDirectoAsync(ctx, tKeratina.IdTipoInsumo, 100m, 1, hoy.AddMonths(-6), hoy.AddDays(-1), "KER-VENC");

            // Ampolla: 80 ml vigentes (2 servicios de 50 ml c/u exceden stock acumulado, CP-11)
            await CrearLoteDirectoAsync(ctx, tAmpolla.IdTipoInsumo, 80m, 1, hoy.AddDays(-5), hoy.AddMonths(6), "AMP-VIG");

            var srvSinInsumos = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte Sin Insumos UX01", Descripcion = "Corte", Precio = 8000m, Duracion = 30 },
                null, null, _fixture.AdminUserId)).Data!;

            var srvTinturaOk = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Color Tintura Vigente UX01", Descripcion = "Color", Precio = 15000m, Duracion = 60 },
                null, null, _fixture.AdminUserId,
                [new ServicioInsumoInputVm { IdTipoInsumo = tTintura.IdTipoInsumo, CantidadEstimada = 70m }])).Data!;

            var srvKeratinaVenc = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Alisado Keratina UX01", Descripcion = "Alisado", Precio = 22000m, Duracion = 60 },
                null, null, _fixture.AdminUserId,
                [new ServicioInsumoInputVm { IdTipoInsumo = tKeratina.IdTipoInsumo, CantidadEstimada = 50m }])).Data!;

            var srvSinStock = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Decoloración Total UX01", Descripcion = "Deco", Precio = 20000m, Duracion = 60 },
                null, null, _fixture.AdminUserId,
                [new ServicioInsumoInputVm { IdTipoInsumo = tDecolorante.IdTipoInsumo, CantidadEstimada = 30m }])).Data!;

            var srvAmpollaUno = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Hidratación A UX01", Descripcion = "H1", Precio = 9000m, Duracion = 30 },
                null, null, _fixture.AdminUserId,
                [new ServicioInsumoInputVm { IdTipoInsumo = tAmpolla.IdTipoInsumo, CantidadEstimada = 50m }])).Data!;

            var srvAmpollaDos = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Hidratación B UX01", Descripcion = "H2", Precio = 9500m, Duracion = 30 },
                null, null, _fixture.AdminUserId,
                [new ServicioInsumoInputVm { IdTipoInsumo = tAmpolla.IdTipoInsumo, CantidadEstimada = 50m }])).Data!;

            var pel = await CrearPeluqueroAsync(
                pelSvc,
                _fixture.AdminUserId,
                "UX01Pel",
                [srvSinInsumos.Id_servicio, srvTinturaOk.Id_servicio, srvKeratinaVenc.Id_servicio, srvSinStock.Id_servicio, srvAmpollaUno.Id_servicio, srvAmpollaDos.Id_servicio],
                hoy);

            var movsAntes = await ctx.MovimientosInventario.CountAsync();
            var stockAntes = await ctx.Insumos.SumAsync(i => i.CantidadRestante);

            // 1. Consulta SIN horario: disponibles/incumplimientos de stock sin bloquear por falta de horario (CP-06..CP-10, CP-14)
            var catSinHora = await turnoSvc.ConsultarDisponibilidadServiciosAsync(new ServicioDisponibilidadRequestDto
            {
                Fecha = fechaConsulta,
                HoraInicio = null
            }, actor);

            var itemSinIns = catSinHora.Servicios.First(s => s.IdServicio == srvSinInsumos.Id_servicio);
            var itemTin = catSinHora.Servicios.First(s => s.IdServicio == srvTinturaOk.Id_servicio);
            var itemKer = catSinHora.Servicios.First(s => s.IdServicio == srvKeratinaVenc.Id_servicio);
            var itemDec = catSinHora.Servicios.First(s => s.IdServicio == srvSinStock.Id_servicio);
            var itemAmpDosInicial = catSinHora.Servicios.First(s => s.IdServicio == srvAmpollaDos.Id_servicio);

            Assert.Equal(EstadosDisponibilidadServicio.ConsultarHorario, itemSinIns.EstadoDisponibilidad);
            Assert.True(itemSinIns.InsumosOk);

            // Mixto vencido + vigente (70 <= 80 vigentes) => insumos OK (ConsultarHorario sin hora, CP-10)
            Assert.Equal(EstadosDisponibilidadServicio.ConsultarHorario, itemTin.EstadoDisponibilidad);
            Assert.True(itemTin.InsumosOk);
            Assert.True(itemTin.TieneLotesVencidosRelevantes);

            // Solo vencido => NoDisponible con mensaje explícito de vencimiento (CP-09)
            Assert.Equal(EstadosDisponibilidadServicio.NoDisponible, itemKer.EstadoDisponibilidad);
            Assert.False(itemKer.InsumosOk);
            Assert.StartsWith("El servicio no está disponible:", itemKer.MensajeIndisponibilidad);
            Assert.Contains("vencid", itemKer.MensajeIndisponibilidad, StringComparison.OrdinalIgnoreCase);

            // Sin stock => NoDisponible con mensaje explícito (CP-08)
            Assert.Equal(EstadosDisponibilidadServicio.NoDisponible, itemDec.EstadoDisponibilidad);
            Assert.False(itemDec.InsumosOk);
            Assert.StartsWith("El servicio no está disponible:", itemDec.MensajeIndisponibilidad);
            Assert.Contains("no hay stock suficiente", itemDec.MensajeIndisponibilidad, StringComparison.OrdinalIgnoreCase);

            // Ampolla Dos inicialmente viable (50 <= 80)
            Assert.Equal(EstadosDisponibilidadServicio.ConsultarHorario, itemAmpDosInicial.EstadoDisponibilidad);

            // 2. Con horario definido y seleccionando Ampolla Uno (50 ml) -> Ampolla Dos (otros 50 ml => 100 > 80) pasa a NoDisponible por consumo acumulado (CP-11)
            var catConAcumulado = await turnoSvc.ConsultarDisponibilidadServiciosAsync(new ServicioDisponibilidadRequestDto
            {
                Fecha = fechaConsulta,
                HoraInicio = new TimeOnly(10, 0),
                AsignacionesSeleccionadas =
                [
                    new AsignacionServicioPeluqueroDto { IdServicio = srvAmpollaUno.Id_servicio, IdPeluquero = pel.Id }
                ]
            }, actor);

            var itemAmpUnoSel = catConAcumulado.Servicios.First(s => s.IdServicio == srvAmpollaUno.Id_servicio);
            var itemAmpDosBlq = catConAcumulado.Servicios.First(s => s.IdServicio == srvAmpollaDos.Id_servicio);

            Assert.Equal(EstadosDisponibilidadServicio.Disponible, itemAmpUnoSel.EstadoDisponibilidad);
            Assert.Equal(EstadosDisponibilidadServicio.NoDisponible, itemAmpDosBlq.EstadoDisponibilidad);
            Assert.False(itemAmpDosBlq.InsumosOk);
            Assert.Contains("100", itemAmpDosBlq.MensajeIndisponibilidad);

            // Verificar cero mutaciones en inventario tras consultar (CP-32)
            Assert.Equal(movsAntes, await ctx.MovimientosInventario.CountAsync());
            Assert.Equal(stockAntes, await ctx.Insumos.SumAsync(i => i.CantidadRestante));
        }

        [Fact]
        public async Task Prueba02_PeluquerosEquipamientoHorariosSugeridosYEdicionSinAutoconflicto()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var eqSvc = scope.ServiceProvider.GetRequiredService<EquipamientoService>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var agSvc = scope.ServiceProvider.GetRequiredService<AgendaPeluqueroService>();
            var turnoSvc = scope.ServiceProvider.GetRequiredService<TurnoService>();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var fechaFut = hoy.AddDays(4);
            var actor = await turnoSvc.ObtenerContextoActorAsync(_fixture.AdminUserId);
            Assert.NotNull(actor);

            // Equipamiento con 1 unidad disponible y otro inactivo
            var eqUnico = (await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Plancha Keratina UX02",
                Cantidad = 1,
                Estado = EstadosEquipamiento.Activo
            }, _fixture.AdminUserId)).Data!;

            var eqInactivo = (await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Casco Vapor Inactivo UX02",
                Cantidad = 1,
                Estado = EstadosEquipamiento.Activo
            }, _fixture.AdminUserId)).Data!;

            var srvSinPeluqueros = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Maquillaje Sin Peluqueros UX02", Descripcion = "Sin pel", Precio = 7000m, Duracion = 30 },
                null, null, _fixture.AdminUserId)).Data!;

            var srvNormal = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte UX02", Descripcion = "Corte", Precio = 9000m, Duracion = 30 },
                null, null, _fixture.AdminUserId)).Data!;

            var srvConEqUnico = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Brushing con Plancha UX02", Descripcion = "Plancha", Precio = 11000m, Duracion = 30 },
                null,
                [new ServicioEquipamientoInputVm { IdEquipamiento = eqUnico.IdEquipamiento, CantidadRequerida = 1 }],
                _fixture.AdminUserId)).Data!;

            var resSrvEqInactivo = await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Vapor Capilar UX02", Descripcion = "Vapor", Precio = 12000m, Duracion = 30 },
                null,
                [new ServicioEquipamientoInputVm { IdEquipamiento = eqInactivo.IdEquipamiento, CantidadRequerida = 1 }],
                _fixture.AdminUserId);
            Assert.True(resSrvEqInactivo.Succeeded, resSrvEqInactivo.Message);
            var srvConEqInactivo = resSrvEqInactivo.Data!;

            var resDesactEq = await eqSvc.DesactivarAsync(eqInactivo.IdEquipamiento, _fixture.AdminUserId);
            Assert.True(resDesactEq.Succeeded, resDesactEq.Message);

            var pel1 = await CrearPeluqueroAsync(pelSvc, _fixture.AdminUserId, "UX02PelUno", [srvNormal.Id_servicio, srvConEqUnico.Id_servicio, srvConEqInactivo.Id_servicio], hoy);
            var pel2 = await CrearPeluqueroAsync(pelSvc, _fixture.AdminUserId, "UX02PelDos", [srvConEqUnico.Id_servicio], hoy);

            // Excepción horaria en pel1 de 11:00 a 12:00 en fechaFut
            var agendasPel1 = await agSvc.ObtenerAgendaPeluqueroAsync(pel1.Id);
            var resExc = await agSvc.RegistrarExcepcionHorarioAsync(new ExcepcionCrearDto
            {
                IdAgenda = agendasPel1[0].IdAgenda,
                IdPeluquero = pel1.Id,
                FechaDesde = fechaFut.ToDateTime(new TimeOnly(11, 0)),
                FechaHasta = fechaFut.ToDateTime(new TimeOnly(12, 0)),
                Motivo = "Capacitación UX02"
            }, _fixture.AdminUserId);
            Assert.True(resExc.Succeeded, resExc.Message);

            // Reservar turno existente para pel2 usando eqUnico de 10:00 a 10:30
            var resT1 = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Ana",
                ClienteApellido = "OcupaUX02",
                Fecha = fechaFut,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvConEqUnico.Id_servicio, IdPeluquero = pel2.Id }]
            }, _fixture.AdminUserId);
            Assert.True(resT1.Succeeded, resT1.Message);
            var idTurnoExistente = resT1.Data!.Id_Turno;

            // Consulta de catálogo a las 10:00 (CP-03, CP-12, CP-17, CP-18):
            var cat10 = await turnoSvc.ConsultarDisponibilidadServiciosAsync(new ServicioDisponibilidadRequestDto
            {
                Fecha = fechaFut,
                HoraInicio = new TimeOnly(10, 0)
            }, actor);

            var itemSinPel = cat10.Servicios.First(s => s.IdServicio == srvSinPeluqueros.Id_servicio);
            var itemNormal10 = cat10.Servicios.First(s => s.IdServicio == srvNormal.Id_servicio);
            var itemEqUnico10 = cat10.Servicios.First(s => s.IdServicio == srvConEqUnico.Id_servicio);
            var itemEqInact10 = cat10.Servicios.First(s => s.IdServicio == srvConEqInactivo.Id_servicio);

            // Sin peluqueros habilitados (CP-12)
            Assert.Equal(EstadosDisponibilidadServicio.NoDisponible, itemSinPel.EstadoDisponibilidad);
            Assert.False(itemSinPel.PeluquerosHabilitadosOk);
            Assert.Contains("no tiene peluqueros habilitados", itemSinPel.MensajeIndisponibilidad);

            // Consulta sin seleccionar servicio muestra pel1 habilitado y disponible a las 10:00 (CP-03)
            Assert.Equal(EstadosDisponibilidadServicio.Disponible, itemNormal10.EstadoDisponibilidad);
            Assert.Single(itemNormal10.Peluqueros);
            Assert.True(itemNormal10.Peluqueros[0].DisponibleEnHorario);

            // Equipamiento único ocupado a las 10:00 por resT1 => NoDisponible (CP-18)
            Assert.Equal(EstadosDisponibilidadServicio.NoDisponible, itemEqUnico10.EstadoDisponibilidad);
            Assert.False(itemEqUnico10.EquipamientoOk);
            Assert.Contains("equipamiento", itemEqUnico10.MensajeIndisponibilidad, StringComparison.OrdinalIgnoreCase);

            // Equipamiento inactivo => NoDisponible (CP-18)
            Assert.Equal(EstadosDisponibilidadServicio.NoDisponible, itemEqInact10.EstadoDisponibilidad);
            Assert.False(itemEqInact10.EquipamientoOk);

            // A las 11:00 pel1 tiene excepción horaria => srvNormal (que solo hace pel1) pasa a NoDisponible (CP-13, CP-17)
            var cat11 = await turnoSvc.ConsultarDisponibilidadServiciosAsync(new ServicioDisponibilidadRequestDto
            {
                Fecha = fechaFut,
                HoraInicio = new TimeOnly(11, 0)
            }, actor);
            var itemNormal11 = cat11.Servicios.First(s => s.IdServicio == srvNormal.Id_servicio);
            Assert.Equal(EstadosDisponibilidadServicio.NoDisponible, itemNormal11.EstadoDisponibilidad);
            Assert.False(itemNormal11.HorarioPeluqueroOk!.Value);

            // En edición de resT1 (IdTurnoExcluir = idTurnoExistente), eqUnico y pel2 NO generan autoconflicto a las 10:00 (CP-29)
            var catEdit = await turnoSvc.ConsultarDisponibilidadServiciosAsync(new ServicioDisponibilidadRequestDto
            {
                Fecha = fechaFut,
                HoraInicio = new TimeOnly(10, 0),
                IdTurnoExcluir = idTurnoExistente,
                AsignacionesSeleccionadas =
                [
                    new AsignacionServicioPeluqueroDto { IdServicio = srvConEqUnico.Id_servicio, IdPeluquero = pel2.Id }
                ]
            }, actor);
            var itemEqEdit = catEdit.Servicios.First(s => s.IdServicio == srvConEqUnico.Id_servicio);
            Assert.Equal(EstadosDisponibilidadServicio.Disponible, itemEqEdit.EstadoDisponibilidad);

            // Horarios sugeridos excluyen 11:00-12:00 por excepción para pel1 (CP-16, CP-17)
            var slotsPel1 = await turnoSvc.ObtenerHorariosDisponiblesAsync(
                fechaFut,
                [new AsignacionServicioPeluqueroDto { IdServicio = srvNormal.Id_servicio, IdPeluquero = pel1.Id }]);
            Assert.Contains(slotsPel1, s => s.HoraInicio == new TimeOnly(10, 0) && s.HoraFin == new TimeOnly(10, 30));
            Assert.DoesNotContain(slotsPel1, s => s.HoraInicio == new TimeOnly(11, 0));
            Assert.DoesNotContain(slotsPel1, s => s.HoraInicio == new TimeOnly(11, 30));
        }

        [Fact]
        public async Task Prueba03_PromocionesPendientesInvalidacionDuracionEspontaneaSinStockYConcurrencia()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tipoInsSvc = scope.ServiceProvider.GetRequiredService<TipoInsumoService>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var promoSvc = scope.ServiceProvider.GetRequiredService<PromocionService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();
            var turnoSvc = scope.ServiceProvider.GetRequiredService<TurnoService>();

            var ahora = AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);
            var hoy = DateOnly.FromDateTime(ahora);
            var fechaFut = hoy.AddDays(5);
            var actor = await turnoSvc.ObtenerContextoActorAsync(_fixture.AdminUserId);
            Assert.NotNull(actor);

            var tipoIns = new TipoInsumo { Nombre = "Crema Espontánea UX03", UnidadMedida = "ml", ContenidoNeto = 50m, StockMinimo = 1 };
            await tipoInsSvc.CrearAsync(tipoIns); // 0 stock inicialmente

            var srvCorte = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte UX03", Descripcion = "Corte", Precio = 10000m, Duracion = 30 },
                null, null, _fixture.AdminUserId)).Data!;

            var srvLavado = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Lavado UX03", Descripcion = "Lavado", Precio = 5000m, Duracion = 15 },
                null, null, _fixture.AdminUserId)).Data!;

            var srvEspSinStock = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Tratamiento Sin Stock UX03", Descripcion = "Trat", Precio = 12000m, Duracion = 30 },
                null, null, _fixture.AdminUserId,
                [new ServicioInsumoInputVm { IdTipoInsumo = tipoIns.IdTipoInsumo, CantidadEstimada = 30m }])).Data!;

            var pel = await CrearPeluqueroAsync(
                pelSvc, _fixture.AdminUserId, "UX03Pel",
                [srvCorte.Id_servicio, srvLavado.Id_servicio, srvEspSinStock.Id_servicio], hoy);

            // Promoción general Corte + Lavado (20% OFF -> -$3.000)
            var promoGeneral = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Corte + Lavado 20% UX03",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 20m,
                FechaInicio = hoy,
                FechaFin = hoy.AddDays(30),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [srvCorte.Id_servicio, srvLavado.Id_servicio]
            }, _fixture.AdminUserId)).Data!;

            // Promoción personalizada en ClientePromocion (solo Corte -> -$2.000)
            var promoPers = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "VIP Personalizada UX03",
                TipoDescuento = TiposDescuentoPromocion.MontoFijo,
                Valor = 2000m,
                FechaInicio = hoy,
                FechaFin = hoy.AddDays(30),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [srvCorte.Id_servicio]
            }, _fixture.AdminUserId)).Data!;

            var cliConBeneficio = (await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Cliente",
                Apellido = "VipUX03",
                Dni = "44100200",
                Telefono = "3514100200"
            }, _fixture.AdminUserId)).Data!;

            ctx.ClientePromociones.Add(new ClientePromocion
            {
                IdPromocion = promoPers.Id_Promocion,
                IdCliente = cliConBeneficio.Id,
                Estado = EstadosClientePromocion.Disponible,
                AnioBeneficio = hoy.Year,
                FechaAsignacion = hoy
            });
            await ctx.SaveChangesAsync();

            // 1. Solo Corte sin cliente: promoGeneral incompleta (CP-20), promoPers pendiente de verificar cliente (Sección 10.2)
            var simSoloCorte = await turnoSvc.SimularReservaAsync(new TurnoSimulacionRequestDto
            {
                Fecha = fechaFut,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvCorte.Id_servicio, IdPeluquero = pel.Id }]
            }, actor);
            Assert.Empty(simSoloCorte.EvaluacionPromociones!.PromocionesAplicables);
            Assert.Single(simSoloCorte.PromocionesPendientesCliente);
            Assert.Equal(promoPers.Id_Promocion, simSoloCorte.PromocionesPendientesCliente[0].IdPromocion);
            Assert.Equal(new TimeOnly(10, 30), simSoloCorte.HoraFinCalculada);

            // 2. Corte + Lavado => Fin estimado 10:45 (45 min, CP-15) y promoGeneral disponible (CP-19, CP-25)
            var simCombo = await turnoSvc.SimularReservaAsync(new TurnoSimulacionRequestDto
            {
                Fecha = fechaFut,
                HoraInicio = new TimeOnly(10, 0),
                IdPromocionSeleccionada = promoGeneral.Id_Promocion,
                Asignaciones =
                [
                    new AsignacionServicioPeluqueroDto { IdServicio = srvCorte.Id_servicio, IdPeluquero = pel.Id },
                    new AsignacionServicioPeluqueroDto { IdServicio = srvLavado.Id_servicio, IdPeluquero = pel.Id }
                ]
            }, actor);
            Assert.True(simCombo.Valido);
            Assert.Equal(45, simCombo.DuracionTotalMinutos);
            Assert.Equal(new TimeOnly(10, 45), simCombo.HoraFinEfectiva);
            Assert.Equal(15000m, simCombo.Subtotal);
            Assert.Equal(3000m, simCombo.Descuento);
            Assert.Equal(12000m, simCombo.TotalEstimado);

            // 3. Quitar Lavado teniendo promoGeneral seleccionada => promo invalidada sin conservar descuento (CP-21)
            var simInvalidada = await turnoSvc.SimularReservaAsync(new TurnoSimulacionRequestDto
            {
                Fecha = fechaFut,
                HoraInicio = new TimeOnly(10, 0),
                IdPromocionSeleccionada = promoGeneral.Id_Promocion,
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvCorte.Id_servicio, IdPeluquero = pel.Id }]
            }, actor);
            Assert.True(simInvalidada.PromocionSeleccionadaInvalidada);
            Assert.Equal(0m, simInvalidada.Descuento);
            Assert.Equal(10000m, simInvalidada.TotalEstimado);

            // 4. Atención espontánea sin stock vigente actual debe rechazarse en servidor (CP-28, CP-30)
            var hEsp = new TimeOnly(Math.Min(17, Math.Max(9, ahora.Hour)), 0);
            var resEspSinStock = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                EsAtencionEspontanea = true,
                CantidadPersonas = 1,
                ClienteNombre = "Juan",
                ClienteApellido = "EspSinStock",
                Fecha = hoy,
                HoraInicio = hEsp,
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvEspSinStock.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(resEspSinStock.Succeeded);

            // Ingresar lote vigente => ahora espontánea con stock sí se registra en EnProceso (CP-28)
            await CrearLoteDirectoAsync(ctx, tipoIns.IdTipoInsumo, 50m, 1, hoy, hoy.AddMonths(2), "CRE-OK");
            var resEspOk = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                EsAtencionEspontanea = true,
                CantidadPersonas = 1,
                ClienteNombre = "Juan",
                ClienteApellido = "EspConStock",
                Fecha = hoy,
                HoraInicio = hEsp,
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvEspSinStock.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.True(resEspOk.Succeeded, resEspOk.Message);
            Assert.Equal(EstadosTurno.EnProceso, resEspOk.Data!.Estado);

            // 5. Cambio de disponibilidad antes de confirmar: pel toma turno a las 15:00 => segunda reserva simultánea rechazada (CP-30)
            var r1 = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Primero",
                ClienteApellido = "UX03",
                Fecha = fechaFut.AddDays(1),
                HoraInicio = new TimeOnly(15, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvCorte.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.True(r1.Succeeded);

            var r2 = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Segundo",
                ClienteApellido = "UX03",
                Fecha = fechaFut.AddDays(1),
                HoraInicio = new TimeOnly(15, 15),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvCorte.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(r2.Succeeded);
        }

        private static WebApplication CrearServidorHttpPrueba()
        {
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
                ApplicationName = typeof(TurnosController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            builder.Services.AddDbContext<ApplicationDbContext>(opt =>
                opt.UseNpgsql(TurnoReservaRedisenioDatabaseFixture.TestConnectionString));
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
                o.AddPolicy(PermisosSistema.PolicyGestionInventario, policy => policy.Requirements.Add(new GestionInventarioRequirement()));
                o.AddPolicy(PoliticasPeluqueros.PolicyGestionPeluqueros, policy => policy.Requirements.Add(new GestionPeluquerosRequirement()));
                o.AddPolicy(PoliticasPeluqueros.PolicyPerfilPeluquero, policy => policy.Requirements.Add(new PerfilPeluqueroRequirement()));
                o.AddPolicy(PoliticasTurnos.PolicyGestionTurnos, policy => policy.Requirements.Add(new GestionTurnosRequirement()));
                o.AddPolicy(PoliticasClientes.PolicyGestionClientes, policy => policy.Requirements.Add(new GestionClientesRequirement()));
            });
            builder.Services.AddScoped<IAuthorizationHandler, GestionInventarioHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, GestionPeluquerosHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, PerfilPeluqueroHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, GestionTurnosHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, GestionClientesHandler>();
            builder.Services.AddScoped<RolService>();
            builder.Services.AddScoped<PermisoService>();
            builder.Services.AddScoped<AuditoriaService>();
            builder.Services.AddScoped<TipoInsumoService>();
            builder.Services.AddScoped<InventarioService>();
            builder.Services.AddScoped<TipoEquipamientoService>();
            builder.Services.AddScoped<EquipamientoService>();
            builder.Services.AddScoped<ClienteService>();
            builder.Services.AddScoped<ServicioService>();
            builder.Services.AddScoped<PromocionService>();
            builder.Services.AddScoped<AgendaPeluqueroService>();
            builder.Services.AddScoped<PeluqueroService>();
            builder.Services.AddScoped<TurnoService>();
            builder.Services.AddControllersWithViews()
                .AddApplicationPart(typeof(TurnosController).Assembly);
            builder.Services.AddRazorPages();

            var app = builder.Build();
            app.UseStaticFiles();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
            app.MapRazorPages();
            return app;
        }

        private static HttpClient CrearClienteHttp(string baseAddress) =>
            new(new HttpClientHandler
            {
                UseCookies = true,
                CookieContainer = new CookieContainer(),
                AllowAutoRedirect = false
            })
            {
                BaseAddress = new Uri(baseAddress)
            };

        private static string ExtraerTokenAntiforgery(string html)
        {
            var m = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
            if (!m.Success)
                m = Regex.Match(html, @"value=""([^""]+)""[^>]*name=""__RequestVerificationToken""");
            Assert.True(m.Success, "No se encontró __RequestVerificationToken en el HTML recibido.");
            return m.Groups[1].Value;
        }

        private static async Task<HttpResponseMessage> LoginHttpAsync(HttpClient c, string email, string password)
        {
            var getLogin = await c.GetAsync("/Identity/Account/Login");
            Assert.Equal(HttpStatusCode.OK, getLogin.StatusCode);
            var token = ExtraerTokenAntiforgery(await getLogin.Content.ReadAsStringAsync());

            return await c.PostAsync("/Identity/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = password,
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = token
            }));
        }

        [Fact]
        public async Task Prueba04_IntegracionHttpReal_VistasRedisenadasEndpointsJsonYFlujoCompleto()
        {
            await using var app = CrearServidorHttpPrueba();
            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var fechaFut = hoy.AddDays(3);
            int idSrv, idPel;

            using (var scope = app.Services.CreateScope())
            {
                var rolSvc = scope.ServiceProvider.GetRequiredService<RolService>();
                var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
                var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
                var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();

                var rolAdm = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");
                if (await userMgr.FindByEmailAsync("adm.ux04@hairapp.local") == null)
                {
                    var u = new Usuario
                    {
                        UserName = "adm.ux04@hairapp.local",
                        Email = "adm.ux04@hairapp.local",
                        Nombre = "Admin",
                        Apellido = "Ux04",
                        IdRol = rolAdm.Id,
                        Estado = EstadosRegistro.Activo,
                        EmailConfirmed = true
                    };
                    Assert.True((await userMgr.CreateAsync(u, "HairAppTest#2026")).Succeeded);
                }

                var srv = (await srvSvc.CrearConAsociacionesAsync(
                    new Servicio { Nombre = "Corte Francés HttpUX04", Descripcion = "Francés", Precio = 8000m, Duracion = 30 },
                    null, null, _fixture.AdminUserId)).Data!;
                idSrv = srv.Id_servicio;

                var pel = await CrearPeluqueroAsync(pelSvc, _fixture.AdminUserId, "UX04Http", [idSrv], hoy);
                idPel = pel.Id;
            }

            await app.StartAsync();
            try
            {
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
                using var admClient = CrearClienteHttp(address);
                Assert.Equal(HttpStatusCode.Redirect, (await LoginHttpAsync(admClient, "adm.ux04@hairapp.local", "HairAppTest#2026")).StatusCode);

                // 1. GET /Turnos/Create -> verifica nueva UI sin campo visible CantidadPersonas, con tabla/scroll, sticky summary y modal confirmación
                var createGet = await admClient.GetAsync("/Turnos/Create");
                Assert.Equal(HttpStatusCode.OK, createGet.StatusCode);
                var htmlCreate = WebUtility.HtmlDecode(await createGet.Content.ReadAsStringAsync());

                Assert.Contains("Servicios y profesionales", htmlCreate);
                Assert.Contains("trn-srv-table-scroll", htmlCreate);
                Assert.Contains("Servicios seleccionados", htmlCreate);
                Assert.Contains("trn-sticky-summary", htmlCreate);
                Assert.Contains("modalConfirmarTurno", htmlCreate);
                Assert.Contains("modalProfesionalesServicio", htmlCreate);
                Assert.Contains("Consultar horario", htmlCreate);
                Assert.DoesNotContain("Cantidad de personas *", htmlCreate);
                Assert.DoesNotContain("El modelo de datos vigente admite 1 persona", htmlCreate);

                var token = ExtraerTokenAntiforgery(htmlCreate);

                // 2. POST /Turnos/ConsultarDisponibilidadServicios JSON con hora 10:00 -> devuelve Disponible
                var dispReq = new HttpRequestMessage(HttpMethod.Post, "/Turnos/ConsultarDisponibilidadServicios")
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(new
                        {
                            fecha = fechaFut.ToString("yyyy-MM-dd"),
                            horaInicio = "10:00",
                            asignacionesSeleccionadas = Array.Empty<object>()
                        }),
                        Encoding.UTF8,
                        "application/json")
                };
                dispReq.Headers.Add("RequestVerificationToken", token);
                var dispResp = await admClient.SendAsync(dispReq);
                Assert.Equal(HttpStatusCode.OK, dispResp.StatusCode);
                var dispJson = await dispResp.Content.ReadAsStringAsync();
                var catalogoResp = JsonSerializer.Deserialize<CatalogoServiciosDisponibilidadVm>(
                    dispJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                Assert.NotNull(catalogoResp);
                var itemHttp = Assert.Single(catalogoResp!.Servicios.Where(s => s.IdServicio == idSrv));
                Assert.Equal("Corte Francés HttpUX04", itemHttp.Nombre);
                Assert.Equal(EstadosDisponibilidadServicio.Disponible, itemHttp.EstadoDisponibilidad);

                // 3. POST /Turnos/Create reserva anticipada real (CP-27)
                var postRes = await admClient.PostAsync("/Turnos/Create", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["EsAtencionEspontanea"] = "false",
                    ["CantidadPersonas"] = "1",
                    ["ClienteNombre"] = "Lucía",
                    ["ClienteApellido"] = "HttpUX04",
                    ["ClienteDni"] = "45111222",
                    ["Fecha"] = fechaFut.ToString("yyyy-MM-dd"),
                    ["HoraInicio"] = "10:00",
                    ["Asignaciones[0].IdServicio"] = idSrv.ToString(),
                    ["Asignaciones[0].IdPeluquero"] = idPel.ToString()
                }));
                Assert.Equal(HttpStatusCode.Redirect, postRes.StatusCode);
                var detLoc = postRes.Headers.Location?.ToString() ?? string.Empty;
                var mId = Regex.Match(detLoc, @"/Turnos/Details/(\d+)");
                Assert.True(mId.Success, $"Redirección inesperada: {detLoc}");
                var idTurno = int.Parse(mId.Groups[1].Value);

                // 4. GET /Turnos/Edit/{id} -> renderiza UI rediseñada con el servicio seleccionado y estado Disponible (CP-29)
                var editGet = await admClient.GetAsync($"/Turnos/Edit/{idTurno}");
                Assert.Equal(HttpStatusCode.OK, editGet.StatusCode);
                var htmlEdit = WebUtility.HtmlDecode(await editGet.Content.ReadAsStringAsync());
                Assert.Contains($"Modificar Turno #{idTurno}", htmlEdit);
                Assert.Contains("Revisar y guardar cambios", htmlEdit);
                Assert.Contains("Confirmar modificación de turno", htmlEdit);
            }
            finally
            {
                await app.StopAsync();
            }
        }
    }
}
