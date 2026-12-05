using HairApp.Data;
using HairApp.Models;
using HairApp.Models.Options;
using HairApp.Models.ViewModels;
using HairApp.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HairApp.Tests
{
    public class FakeEmailTurnosTest : IEmailDeliveryService
    {
        public bool EstaConfigurado => true;
        public Task<EmailSendResult> EnviarAsync(string emailDestino, string asunto, string cuerpoHtml) =>
            Task.FromResult(new EmailSendResult(true, true));
    }

    public class AutogestionTurnoFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_ag_turnos;Username=postgres;Password=postgres;Include Error Detail=true";

        public int AdminUserId { get; private set; }
        public int PeluqueroId { get; private set; }
        public int ServicioConStockId { get; private set; }
        public int ServicioSinStockId { get; private set; }
        public int ServicioOtroPelId { get; private set; }
        public int EquipamientoId { get; private set; }
        public int PromoGeneralId { get; private set; }
        public int PromoPersonalizadaCli1Id { get; private set; }
        public int Cliente1Id { get; private set; }
        public int UsuarioCliente1Id { get; private set; }
        public int Cliente2Id { get; private set; }
        public int UsuarioCliente2Id { get; private set; }

        private ServiceProvider? _provider;

        public IServiceScope CreateScope()
        {
            if (TestConnectionString.Contains("Database=HairApp_db", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Seguridad: las pruebas no deben apuntar a HairApp_db.");

            if (_provider == null)
            {
                var services = new ServiceCollection();
                services.AddLogging();
                services.AddDataProtection();
                services.Configure<AutogestionClientesOptions>(_ => { });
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
                services.AddSingleton<IEmailDeliveryService, FakeEmailTurnosTest>();
                services.AddScoped<RolService>();
                services.AddScoped<PermisoService>();
                services.AddScoped<AuditoriaService>();
                services.AddScoped<CuentaClienteAuditoriaService>();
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
                services.AddScoped<ResenaService>();
                services.AddScoped<AutogestionCuentaService>();
                services.AddScoped<AutogestionClienteService>();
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
            var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
            var tipoInsSvc = scope.ServiceProvider.GetRequiredService<TipoInsumoService>();
            var invSvc = scope.ServiceProvider.GetRequiredService<InventarioService>();
            var tipoEqSvc = scope.ServiceProvider.GetRequiredService<TipoEquipamientoService>();
            var eqSvc = scope.ServiceProvider.GetRequiredService<EquipamientoService>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var promoSvc = scope.ServiceProvider.GetRequiredService<PromocionService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var cuentaSvc = scope.ServiceProvider.GetRequiredService<AutogestionCuentaService>();

            var rolAdmin = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");
            await rolSvc.ObtenerOCrearAsync(NombresRol.Peluquero, "Peluquero");
            await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente");

            var admin = new Usuario
            {
                Nombre = "Admin",
                Apellido = "TurnosAg",
                UserName = "admin.ag.turnos@hairapp.local",
                Email = "admin.ag.turnos@hairapp.local",
                EmailConfirmed = true,
                Estado = EstadosRegistro.Activo,
                IdRol = rolAdmin.Id
            };
            Assert.True((await userMgr.CreateAsync(admin, "HairAppTest#2026")).Succeeded);
            AdminUserId = admin.Id;

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            // TipoInsumo 1 con stock suficiente y TipoInsumo 2 sin stock
            var tiConStock = new TipoInsumo
            {
                Nombre = "Shampoo Neutro AgT",
                Marca = "Loreal",
                UnidadMedida = "ml",
                ContenidoNeto = 500m,
                StockMinimo = 1,
                EstadoTipoInsumo = EstadosRegistro.Activo
            };
            ctx.TiposInsumo.Add(tiConStock);

            var tiSinStock = new TipoInsumo
            {
                Nombre = "Tinte Agotado AgT",
                Marca = "Loreal",
                UnidadMedida = "ml",
                ContenidoNeto = 100m,
                StockMinimo = 1,
                EstadoTipoInsumo = EstadosRegistro.Activo
            };
            ctx.TiposInsumo.Add(tiSinStock);
            await ctx.SaveChangesAsync();

            var compra = new Compra
            {
                FechaCompra = hoy,
                Proveedor = "Dist Ag",
                Comprobante = "FAC-AG-01",
                Total = 3000m
            };
            ctx.Compras.Add(compra);
            await ctx.SaveChangesAsync();

            var lote = new LoteInsumo
            {
                IdTipoInsumo = tiConStock.IdTipoInsumo,
                IdCompra = compra.IdCompra,
                NroLote = "LOT-AG-01",
                FechaIngreso = hoy,
                FechaVencimiento = hoy.AddMonths(6),
                CantidadEnvases = 2,
                CostoUnitario = 1500m
            };
            ctx.LotesInsumo.Add(lote);
            await ctx.SaveChangesAsync();

            ctx.Insumos.AddRange(
                new Insumo { IdLote = lote.IdLote, CantidadRestante = 500m, Estado = EstadosInsumo.Cerrado },
                new Insumo { IdLote = lote.IdLote, CantidadRestante = 500m, Estado = EstadosInsumo.Cerrado });

            // Equipamiento cantidad = 1
            var eq = new Equipamiento
            {
                Nombre = "Secador Dyson Ag",
                Marca = "Dyson",
                NroSerie = "SERIE-SECRETA-999",
                Cantidad = 1,
                Estado = EstadosEquipamiento.Activo
            };
            ctx.Equipamientos.Add(eq);
            await ctx.SaveChangesAsync();
            EquipamientoId = eq.IdEquipamiento;

            var srvCon = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte Clásico Ag", Descripcion = "Corte", Precio = 10000m, Duracion = 30 },
                insumosIds: null,
                equipamientos: new() { new ServicioEquipamientoInputVm { IdEquipamiento = eq.IdEquipamiento, CantidadRequerida = 1 } },
                idUsuario: AdminUserId,
                insumosConCantidad: new() { new ServicioInsumoInputVm { IdTipoInsumo = tiConStock.IdTipoInsumo, CantidadEstimada = 25m } })).Data!;
            ServicioConStockId = srvCon.Id_servicio;

            var srvSin = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Color Sin Stock Ag", Descripcion = "Color", Precio = 22000m, Duracion = 60 },
                insumosIds: null,
                equipamientos: null,
                idUsuario: AdminUserId,
                insumosConCantidad: new() { new ServicioInsumoInputVm { IdTipoInsumo = tiSinStock.IdTipoInsumo, CantidadEstimada = 40m } })).Data!;
            ServicioSinStockId = srvSin.Id_servicio;

            var srvOtro = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Brushing Ag", Descripcion = "Brushing", Precio = 8000m, Duracion = 30 },
                null,
                null,
                AdminUserId)).Data!;
            ServicioOtroPelId = srvOtro.Id_servicio;

            // Peluquero habilitado para Corte Clásico y Color Sin Stock (NO para Brushing)
            var pelRes = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Mateo",
                Apellido = "EstilistaAg",
                Dni = "35777001",
                Telefono = "3515777001",
                Email = "mateo.pel.ag@hairapp.local",
                Password = "HairAppPel#2026",
                ConfirmPassword = "HairAppPel#2026",
                Estado = EstadosRegistro.Activo,
                Comision = 50m,
                FechaContratacion = hoy,
                ServiciosIds = new() { srvCon.Id_servicio, srvSin.Id_servicio },
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddMonths(2),
                AgendaEstado = EstadosRegistro.Activo,
                Horarios = DiasSemanaIso.Todos.Select(d => new HorarioSemanalInputDto
                {
                    DiaSemana = d,
                    TipoTurno = TiposTurnoHorario.JornadaCompleta,
                    HoraInicio = new TimeOnly(9, 0),
                    HoraFin = new TimeOnly(18, 0)
                }).ToList()
            }, AdminUserId);
            Assert.True(pelRes.Succeeded, pelRes.Message);
            PeluqueroId = pelRes.Data!.Id;

            // Promociones
            var pGen = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Corte 20%",
                Descripcion = "Desc 20",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 20m,
                FechaInicio = hoy.AddDays(-1),
                FechaFin = hoy.AddDays(30),
                ServiciosIds = new() { srvCon.Id_servicio }
            }, AdminUserId)).Data!;
            PromoGeneralId = pGen.Id_Promocion;

            var pPers = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "VIP Personalizada Ag",
                Descripcion = "Solo Cli1",
                TipoDescuento = TiposDescuentoPromocion.MontoFijo,
                Valor = 2500m,
                FechaInicio = hoy.AddDays(-1),
                FechaFin = hoy.AddDays(30),
                ServiciosIds = new() { srvCon.Id_servicio }
            }, AdminUserId)).Data!;
            PromoPersonalizadaCli1Id = pPers.Id_Promocion;

            // Clientes web confirmados 1 y 2
            var c1 = await cuentaSvc.RegistrarClienteWebAsync(new RegistroClienteDto
            {
                Nombre = "Clara",
                Apellido = "ClienteUno",
                Dni = "40100101",
                Telefono = "3515100101",
                Email = "clara.ag.t1@hairapp.local",
                FechaNacimiento = new DateOnly(1996, 2, 10),
                Password = "HairAppCli#2026",
                ConfirmPassword = "HairAppCli#2026"
            }, null);
            Assert.True(c1.Succeeded);
            UsuarioCliente1Id = c1.IdUsuario!.Value;
            Cliente1Id = c1.IdCliente!.Value;

            var c2 = await cuentaSvc.RegistrarClienteWebAsync(new RegistroClienteDto
            {
                Nombre = "Diego",
                Apellido = "ClienteDos",
                Dni = "40200202",
                Telefono = "3515200202",
                Email = "diego.ag.t2@hairapp.local",
                FechaNacimiento = new DateOnly(1993, 9, 15),
                Password = "HairAppCli#2026",
                ConfirmPassword = "HairAppCli#2026"
            }, null);
            Assert.True(c2.Succeeded);
            UsuarioCliente2Id = c2.IdUsuario!.Value;
            Cliente2Id = c2.IdCliente!.Value;

            foreach (var uid in new[] { UsuarioCliente1Id, UsuarioCliente2Id })
            {
                var u = await userMgr.FindByIdAsync(uid.ToString());
                var tk = await userMgr.GenerateEmailConfirmationTokenAsync(u!);
                await userMgr.ConfirmEmailAsync(u!, tk);
            }

            ctx.ClientePromociones.Add(new ClientePromocion
            {
                IdCliente = Cliente1Id,
                IdPromocion = PromoPersonalizadaCli1Id,
                FechaAsignacion = hoy,
                Estado = EstadosClientePromocion.Disponible
            });
            await ctx.SaveChangesAsync();
        }

        public async Task DisposeAsync()
        {
            try
            {
                using var scope = CreateScope();
                var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await ctx.Database.EnsureDeletedAsync();
            }
            finally
            {
                if (_provider != null)
                    await _provider.DisposeAsync();
            }
        }
    }

    public class AutogestionTurnoIntegrationTests : IClassFixture<AutogestionTurnoFixture>
    {
        private readonly AutogestionTurnoFixture _fixture;

        public AutogestionTurnoIntegrationTests(AutogestionTurnoFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task Prueba01_SanitizacionYValidacionesReservaOnlineYSolapamientoPropio()
        {
            using var scope = _fixture.CreateScope();
            var turnoSvc = scope.ServiceProvider.GetRequiredService<TurnoService>();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var fecha = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow)).AddDays(4);

            // 1. Catálogo sanitizado: no expone vencidos ni cantidades exactas
            var cat = await turnoSvc.ConsultarCatalogoServiciosClienteAsync(new ServicioDisponibilidadRequestDto
            {
                Fecha = fecha
            });
            var srvSin = cat.Servicios.First(s => s.IdServicio == _fixture.ServicioSinStockId);
            Assert.Equal(EstadosDisponibilidadServicio.NoDisponible, srvSin.EstadoDisponibilidad);
            Assert.False(srvSin.TieneLotesVencidosRelevantes);
            Assert.DoesNotContain("ml", srvSin.MensajeIndisponibilidad);

            // 2. Simulación sanitizada sin equipamiento/stock técnico y rechazando servicio sin stock
            var simSinStock = await turnoSvc.SimularReservaClienteAsync(new TurnoSimulacionRequestDto
            {
                Fecha = fecha,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioSinStockId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.Cliente1Id);
            Assert.False(simSinStock.Valido);
            Assert.Empty(simSinStock.InsumosRequeridos);
            Assert.Empty(simSinStock.EquipamientosRequeridos);

            // 3. No puede reservar servicio cuyo peluquero no está habilitado ni fecha pasada
            var resNoHab = await turnoSvc.ReservarTurnoClienteAsync(new AutogestionReservaTurnoDto
            {
                Fecha = fecha,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioOtroPelId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.UsuarioCliente1Id, _fixture.Cliente1Id);
            Assert.False(resNoHab.Succeeded);

            var resPasado = await turnoSvc.ReservarTurnoClienteAsync(new AutogestionReservaTurnoDto
            {
                Fecha = fecha.AddDays(-10),
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioConStockId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.UsuarioCliente1Id, _fixture.Cliente1Id);
            Assert.False(resPasado.Succeeded);

            // 4. Cliente 2 no puede usar promoción personalizada de Cliente 1
            var resPromoAjena = await turnoSvc.ReservarTurnoClienteAsync(new AutogestionReservaTurnoDto
            {
                Fecha = fecha,
                HoraInicio = new TimeOnly(10, 0),
                IdPromocionSeleccionada = _fixture.PromoPersonalizadaCli1Id,
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioConStockId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.UsuarioCliente2Id, _fixture.Cliente2Id);
            Assert.False(resPromoAjena.Succeeded);

            // 5. Reserva válida de Cliente 1 con su promoción personalizada -> Reservada + Auditoría JSON + Sin Venta ni descuento de stock
            var resOk = await turnoSvc.ReservarTurnoClienteAsync(new AutogestionReservaTurnoDto
            {
                Fecha = fecha,
                HoraInicio = new TimeOnly(10, 0),
                IdPromocionSeleccionada = _fixture.PromoPersonalizadaCli1Id,
                Observacion = "Reserva web",
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioConStockId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.UsuarioCliente1Id, _fixture.Cliente1Id);
            Assert.True(resOk.Succeeded, resOk.Message);
            var idTurno1 = resOk.Data!.Id_Turno;

            Assert.Equal(EstadosTurno.Reservado, resOk.Data.Estado);
            Assert.False(await ctx.VentasTurno.AnyAsync(v => v.IdTurno == idTurno1));
            Assert.True(await ctx.ClientePromociones.AnyAsync(cp =>
                cp.IdPromocion == _fixture.PromoPersonalizadaCli1Id &&
                cp.IdTurno == idTurno1 &&
                cp.Estado == EstadosClientePromocion.Reservada));

            // 6. Solapamiento propio: Cliente 1 no puede reservar otro turno en el mismo horario
            var resSolap = await turnoSvc.ReservarTurnoClienteAsync(new AutogestionReservaTurnoDto
            {
                Fecha = fecha,
                HoraInicio = new TimeOnly(10, 15),
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioConStockId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.UsuarioCliente1Id, _fixture.Cliente1Id);
            Assert.False(resSolap.Succeeded);
        }

        [Fact]
        public async Task Prueba02_ModificarYCancelarTurnoClienteTitularidadYPromocion()
        {
            using var scope = _fixture.CreateScope();
            var turnoSvc = scope.ServiceProvider.GetRequiredService<TurnoService>();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var fecha = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow)).AddDays(5);

            var creada = await turnoSvc.ReservarTurnoClienteAsync(new AutogestionReservaTurnoDto
            {
                Fecha = fecha,
                HoraInicio = new TimeOnly(14, 0),
                IdPromocionSeleccionada = _fixture.PromoGeneralId,
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioConStockId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.UsuarioCliente1Id, _fixture.Cliente1Id);
            Assert.True(creada.Succeeded, creada.Message);
            var idTurno = creada.Data!.Id_Turno;

            // Cliente 2 no puede modificar ni cancelar turno de Cliente 1
            var modAjeno = await turnoSvc.ModificarTurnoClienteAsync(new AutogestionModificarTurnoDto
            {
                IdTurno = idTurno,
                Fecha = fecha,
                HoraInicio = new TimeOnly(15, 0),
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioConStockId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.UsuarioCliente2Id, _fixture.Cliente2Id);
            Assert.False(modAjeno.Succeeded);

            var cancAjeno = await turnoSvc.CancelarTurnoClienteAsync(idTurno, _fixture.UsuarioCliente2Id, _fixture.Cliente2Id, "Ajeno");
            Assert.False(cancAjeno.Succeeded);

            // Simulación en edición con promo personalizada reservada en el mismo turno
            var rebook = await turnoSvc.ModificarTurnoClienteAsync(new AutogestionModificarTurnoDto
            {
                IdTurno = idTurno,
                Fecha = fecha,
                HoraInicio = new TimeOnly(15, 0),
                IdPromocionSeleccionada = _fixture.PromoGeneralId,
                Observacion = "Cambio horario",
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioConStockId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.UsuarioCliente1Id, _fixture.Cliente1Id);
            Assert.True(rebook.Succeeded, rebook.Message);
            Assert.Equal(new TimeOnly(15, 0), rebook.Data!.Hora_Inicio);

            // Cancelación voluntaria por Cliente 1
            var cancOk = await turnoSvc.CancelarTurnoClienteAsync(idTurno, _fixture.UsuarioCliente1Id, _fixture.Cliente1Id, "No llego");
            Assert.True(cancOk.Succeeded, cancOk.Message);

            await ctx.Entry(rebook.Data).ReloadAsync();
            Assert.Equal(EstadosTurno.Cancelado, rebook.Data.Estado);

            // Turno cancelado no se puede modificar
            var modCancelado = await turnoSvc.ModificarTurnoClienteAsync(new AutogestionModificarTurnoDto
            {
                IdTurno = idTurno,
                Fecha = fecha,
                HoraInicio = new TimeOnly(16, 0),
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioConStockId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.UsuarioCliente1Id, _fixture.Cliente1Id);
            Assert.False(modCancelado.Succeeded);

            // Turno en estado Confirmado no puede cancelarse ni modificarse por autogestión
            var creadoConf = await turnoSvc.ReservarTurnoClienteAsync(new AutogestionReservaTurnoDto
            {
                Fecha = fecha.AddDays(1),
                HoraInicio = new TimeOnly(11, 0),
                Asignaciones = new() { new() { IdServicio = _fixture.ServicioConStockId, IdPeluquero = _fixture.PeluqueroId } }
            }, _fixture.UsuarioCliente1Id, _fixture.Cliente1Id);
            Assert.True(creadoConf.Succeeded);
            creadoConf.Data!.Estado = EstadosTurno.Confirmado;
            await ctx.SaveChangesAsync();

            var cancConfirmado = await turnoSvc.CancelarTurnoClienteAsync(creadoConf.Data.Id_Turno, _fixture.UsuarioCliente1Id, _fixture.Cliente1Id);
            Assert.False(cancConfirmado.Succeeded);
        }
    }
}
