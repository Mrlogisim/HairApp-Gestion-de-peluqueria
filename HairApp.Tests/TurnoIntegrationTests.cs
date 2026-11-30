using System.Globalization;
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
    public class TurnoDatabaseFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_turnos;Username=postgres;Password=postgres;Include Error Detail=true";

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

            var rolAdmin = await ctx.Roles.FirstOrDefaultAsync(r => r.NormalizedName == NombresRol.Administrador.ToUpperInvariant());
            if (rolAdmin == null)
            {
                rolAdmin = new Rol
                {
                    Name = NombresRol.Administrador,
                    NormalizedName = NombresRol.Administrador.ToUpperInvariant(),
                    Descripcion = "Administrador pruebas turnos",
                    ConcurrencyStamp = Guid.NewGuid().ToString()
                };
                ctx.Roles.Add(rolAdmin);
                await ctx.SaveChangesAsync();
            }
            AdminRoleId = rolAdmin.Id;

            var adminUser = new Usuario
            {
                Nombre = "Admin",
                Apellido = "TurnosTest",
                UserName = "admin.turnos@hairapp.local",
                NormalizedUserName = "ADMIN.TURNOS@HAIRAPP.LOCAL",
                Email = "admin.turnos@hairapp.local",
                NormalizedEmail = "ADMIN.TURNOS@HAIRAPP.LOCAL",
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

    public class TurnoIntegrationTests : IClassFixture<TurnoDatabaseFixture>
    {
        private readonly TurnoDatabaseFixture _fixture;

        public TurnoIntegrationTests(TurnoDatabaseFixture fixture)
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

        private static async Task<Peluquero> CrearPeluqueroPruebaAsync(
            PeluqueroService pelSvc,
            int idAdmin,
            string sufijo,
            List<int> serviciosIds,
            DateOnly agendaDesde,
            DateOnly agendaHasta,
            List<HorarioSemanalInputDto> horarios)
        {
            var res = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Pel",
                Apellido = sufijo,
                Dni = Math.Abs(sufijo.GetHashCode()).ToString().PadLeft(8, '4')[..8],
                Telefono = "351" + Math.Abs((sufijo + "T").GetHashCode()).ToString().PadLeft(7, '7')[..7],
                Email = $"pel.{sufijo.ToLowerInvariant()}@hairapp.local",
                Password = "HairAppPel#2026",
                ConfirmPassword = "HairAppPel#2026",
                Estado = EstadosRegistro.Activo,
                FechaContratacion = agendaDesde,
                Comision = 30m,
                ServiciosIds = serviciosIds,
                AgendaFechaDesde = agendaDesde,
                AgendaFechaHasta = agendaHasta,
                AgendaEstado = EstadosRegistro.Activo,
                Horarios = horarios
            }, idAdmin);

            Assert.True(res.Succeeded, $"Falta crear peluquero '{sufijo}': {res.Message}");
            return res.Data!;
        }

        [Fact]
        public async Task Prueba01_ReservaAnticipadaEspontaneaClientesSinCuentaYAuditoria()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var turnoSvc = scope.ServiceProvider.GetRequiredService<TurnoService>();
            var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var fechaFutura = hoy.AddDays(3);

            var srv = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte T01", Descripcion = "Corte", Precio = 10000m, Duracion = 30 },
                null, null, _fixture.AdminUserId)).Data!;

            var pel = await CrearPeluqueroPruebaAsync(
                pelSvc, _fixture.AdminUserId, "T01Uno",
                [srv.Id_servicio], hoy, hoy.AddMonths(1),
                HorariosSemanaCompleta(new TimeOnly(0, 0), new TimeOnly(23, 59)));

            // 1. Reserva válida anticipada para cliente presencial nuevo (con DNI y teléfono)
            var resAnt = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                EsAtencionEspontanea = false,
                CantidadPersonas = 1,
                ClienteNombre = "Sofía",
                ClienteApellido = "Pérez",
                ClienteDni = "38111222",
                ClienteTelefono = "3515551111",
                Fecha = fechaFutura,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);

            Assert.True(resAnt.Succeeded, resAnt.Message);
            Assert.Equal(EstadosTurno.Reservado, resAnt.Data!.Estado);
            Assert.Equal(new TimeOnly(10, 30), resAnt.Data.Hora_Fin);

            var clienteCreado = await cliSvc.ObtenerPorIdAsync(resAnt.Data.IdCliente);
            Assert.NotNull(clienteCreado?.Usuario);
            Assert.Null(clienteCreado!.Usuario!.PasswordHash);
            Assert.Equal(DateTimeOffset.MaxValue, clienteCreado.Usuario.LockoutEnd);

            // 2. Identificación por DNI / teléfono sin crear duplicados
            var resMismoDni = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                CantidadPersonas = 1,
                ClienteNombre = "Sofía",
                ClienteApellido = "Pérez",
                ClienteDni = "38.111.222",
                Fecha = fechaFutura,
                HoraInicio = new TimeOnly(11, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.True(resMismoDni.Succeeded, resMismoDni.Message);
            Assert.Equal(clienteCreado.Id, resMismoDni.Data!.IdCliente);

            var resMismoTel = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                CantidadPersonas = 1,
                ClienteNombre = "Sofía",
                ClienteApellido = "Pérez",
                ClienteTelefono = "351-555-1111",
                Fecha = fechaFutura,
                HoraInicio = new TimeOnly(11, 30),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.True(resMismoTel.Succeeded, resMismoTel.Message);
            Assert.Equal(clienteCreado.Id, resMismoTel.Data!.IdCliente);

            // 3. NO auto-identificar solo por nombre + apellido (sin DNI ni teléfono)
            var resSoloNombre = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                CantidadPersonas = 1,
                ClienteNombre = "Sofía",
                ClienteApellido = "Pérez",
                Fecha = fechaFutura,
                HoraInicio = new TimeOnly(12, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.True(resSoloNombre.Succeeded, resSoloNombre.Message);
            Assert.NotEqual(clienteCreado.Id, resSoloNombre.Data!.IdCliente);

            // 4. Atención espontánea -> inicia en estado "En proceso"
            var ahora = AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);
            var hEsp = new TimeOnly(ahora.Hour, Math.Min(59, ahora.Minute));
            if (hEsp >= new TimeOnly(23, 0)) hEsp = new TimeOnly(22, 0);

            var resEsp = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                EsAtencionEspontanea = true,
                CantidadPersonas = 1,
                ClienteNombre = "Martín",
                ClienteApellido = "Espontáneo",
                Fecha = hoy,
                HoraInicio = hEsp,
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.True(resEsp.Succeeded, resEsp.Message);
            Assert.Equal(EstadosTurno.EnProceso, resEsp.Data!.Estado);

            // 5. Rechazo de cantidad de personas > 1 y de duración manual menor sin confirmar
            var resPersonas = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                CantidadPersonas = 2,
                ClienteNombre = "Grupo",
                ClienteApellido = "Test",
                Fecha = fechaFutura,
                HoraInicio = new TimeOnly(13, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(resPersonas.Succeeded);

            var resDurMenor = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                CantidadPersonas = 1,
                ClienteNombre = "Rápido",
                ClienteApellido = "SinConfirmar",
                Fecha = fechaFutura,
                HoraInicio = new TimeOnly(14, 0),
                HoraFinManual = new TimeOnly(14, 15),
                ConfirmarDuracionMenor = false,
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(resDurMenor.Succeeded);

            // Auditoría generada
            var audAltas = await ctx.Auditorias.AsNoTracking()
                .CountAsync(a => a.EntidadAfectada == "Turno" && a.TipoAccion == "Alta");
            Assert.True(audAltas >= 5);
        }

        [Fact]
        public async Task Prueba02_DisponibilidadLaboralAgendaExcepcionesServiciosYSuperposicion()
        {
            using var scope = _fixture.CreateScope();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var agendaSvc = scope.ServiceProvider.GetRequiredService<AgendaPeluqueroService>();
            var turnoSvc = scope.ServiceProvider.GetRequiredService<TurnoService>();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var diasHastaLunes = ((int)DayOfWeek.Monday - (int)hoy.DayOfWeek + 7) % 7;
            if (diasHastaLunes == 0) diasHastaLunes = 7;
            var proximoLunes = hoy.AddDays(diasHastaLunes);
            var proximoMartes = proximoLunes.AddDays(1);

            var srvHabilitado = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte T02", Descripcion = "C", Precio = 9000m, Duracion = 30 }, null, null)).Data!;
            var srvNoHabilitado = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Tintura T02", Descripcion = "T", Precio = 18000m, Duracion = 60 }, null, null)).Data!;
            var srvInactivo = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Inactivo T02", Descripcion = "I", Precio = 5000m, Duracion = 20, Estado = EstadosRegistro.Inactivo }, null, null)).Data!;

            // Peluquero que solo trabaja los lunes de 09:00 a 13:00 dentro de los próximos 20 días
            var pel = await CrearPeluqueroPruebaAsync(
                pelSvc, _fixture.AdminUserId, "T02Dos",
                [srvHabilitado.Id_servicio], hoy, hoy.AddDays(20),
                [
                    new HorarioSemanalInputDto
                    {
                        DiaSemana = DiasSemanaIso.Lunes,
                        TipoTurno = TiposTurnoHorario.Maniana,
                        HoraInicio = new TimeOnly(9, 0),
                        HoraFin = new TimeOnly(13, 0)
                    }
                ]);

            // Registrar excepción el primer lunes de 11:00 a 12:00
            var agendas = await agendaSvc.ObtenerAgendaPeluqueroAsync(pel.Id);
            var resEx = await agendaSvc.RegistrarExcepcionHorarioAsync(new ExcepcionCrearDto
            {
                IdAgenda = agendas[0].IdAgenda,
                IdPeluquero = pel.Id,
                FechaDesde = proximoLunes.ToDateTime(new TimeOnly(11, 0)),
                FechaHasta = proximoLunes.ToDateTime(new TimeOnly(12, 0)),
                Motivo = "Turno médico"
            }, _fixture.AdminUserId);
            Assert.True(resEx.Succeeded, resEx.Message);

            // 1. Sin agenda vigente (más allá de 20 días)
            var sinAgenda = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Ana", ClienteApellido = "SinAgenda",
                Fecha = proximoLunes.AddDays(28),
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvHabilitado.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(sinAgenda.Succeeded);

            // 2. Día no laborable (martes)
            var noLaborable = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Ana", ClienteApellido = "Martes",
                Fecha = proximoMartes,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvHabilitado.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(noLaborable.Succeeded);

            // 3. Fuera de franja horaria (12:45 + 30 min = 13:15 > 13:00)
            var fueraFranja = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Ana", ClienteApellido = "Fuera",
                Fecha = proximoLunes,
                HoraInicio = new TimeOnly(12, 45),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvHabilitado.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(fueraFranja.Succeeded);

            // 4. Durante excepción horaria (11:15 - 11:45)
            var enExcepcion = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Ana", ClienteApellido = "Excepcion",
                Fecha = proximoLunes,
                HoraInicio = new TimeOnly(11, 15),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvHabilitado.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(enExcepcion.Succeeded);

            // 5. Servicio no habilitado e inactivo
            var noHabilitado = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Ana", ClienteApellido = "NoHab",
                Fecha = proximoLunes,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvNoHabilitado.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(noHabilitado.Succeeded);

            var srvInactRes = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Ana", ClienteApellido = "SrvInact",
                Fecha = proximoLunes,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvInactivo.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(srvInactRes.Succeeded);

            // 6. Turno base 10:00-10:30 + rechazo superposición total y parcial + aceptación consecutivo 10:30-11:00
            var turnoOk = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Laura", ClienteApellido = "Base",
                Fecha = proximoLunes,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvHabilitado.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.True(turnoOk.Succeeded, turnoOk.Message);

            var solapaTotal = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Clara", ClienteApellido = "Total",
                Fecha = proximoLunes,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvHabilitado.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(solapaTotal.Succeeded);

            var solapaParcial = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Clara", ClienteApellido = "Parcial",
                Fecha = proximoLunes,
                HoraInicio = new TimeOnly(10, 15),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvHabilitado.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(solapaParcial.Succeeded);

            var consecutivoOk = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Elena", ClienteApellido = "Consecutiva",
                Fecha = proximoLunes,
                HoraInicio = new TimeOnly(10, 30),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvHabilitado.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.True(consecutivoOk.Succeeded, consecutivoOk.Message);

            // 7. Peluquero inactivo rechazado (usamos otro peluquero dado de baja)
            var pelBaja = await CrearPeluqueroPruebaAsync(
                pelSvc, _fixture.AdminUserId, "T02Baja",
                [srvHabilitado.Id_servicio], hoy, hoy.AddDays(20),
                HorariosSemanaCompleta(new TimeOnly(9, 0), new TimeOnly(18, 0)));
            Assert.True((await pelSvc.DarDeBajaPeluqueroAsync(pelBaja.Id, _fixture.AdminUserId)).Succeeded);

            var resPelInact = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Pedro", ClienteApellido = "PelInact",
                Fecha = proximoLunes,
                HoraInicio = new TimeOnly(9, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvHabilitado.Id_servicio, IdPeluquero = pelBaja.Id }]
            }, _fixture.AdminUserId);
            Assert.False(resPelInact.Succeeded);
        }

        [Fact]
        public async Task Prueba03_ConcurrenciaRealPostgreSQL_ReservasSimultaneas()
        {
            int idSrv, idPel;
            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var fechaObjetivo = hoy.AddDays(5);

            using (var setupScope = _fixture.CreateScope())
            {
                var srvSvc = setupScope.ServiceProvider.GetRequiredService<ServicioService>();
                var pelSvc = setupScope.ServiceProvider.GetRequiredService<PeluqueroService>();

                var srv = (await srvSvc.CrearConAsociacionesAsync(
                    new Servicio { Nombre = "Corte Concurrencia T03", Descripcion = "Conc", Precio = 10000m, Duracion = 30 }, null, null)).Data!;
                var pel = await CrearPeluqueroPruebaAsync(
                    pelSvc, _fixture.AdminUserId, "T03Conc",
                    [srv.Id_servicio], hoy, hoy.AddMonths(1),
                    HorariosSemanaCompleta(new TimeOnly(8, 0), new TimeOnly(20, 0)));

                idSrv = srv.Id_servicio;
                idPel = pel.Id;
            }

            // Dos solicitudes paralelas compitiendo exactamente por el mismo horario y peluquero en PostgreSQL
            var t1 = Task.Run(async () =>
            {
                using var s1 = _fixture.CreateScope();
                var svc1 = s1.ServiceProvider.GetRequiredService<TurnoService>();
                return await svc1.ReservarTurnoAsync(new TurnoCrearDto
                {
                    ClienteNombre = "Cliente", ClienteApellido = "UnoConc",
                    ClienteDni = "41000001",
                    Fecha = fechaObjetivo,
                    HoraInicio = new TimeOnly(15, 0),
                    Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = idSrv, IdPeluquero = idPel }]
                }, _fixture.AdminUserId);
            });

            var t2 = Task.Run(async () =>
            {
                using var s2 = _fixture.CreateScope();
                var svc2 = s2.ServiceProvider.GetRequiredService<TurnoService>();
                return await svc2.ReservarTurnoAsync(new TurnoCrearDto
                {
                    ClienteNombre = "Cliente", ClienteApellido = "DosConc",
                    ClienteDni = "41000002",
                    Fecha = fechaObjetivo,
                    HoraInicio = new TimeOnly(15, 15),
                    Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = idSrv, IdPeluquero = idPel }]
                }, _fixture.AdminUserId);
            });

            var resultados = await Task.WhenAll(t1, t2);
            Assert.Equal(1, resultados.Count(r => r.Succeeded));
            Assert.Equal(1, resultados.Count(r => !r.Succeeded));

            using var verifyScope = _fixture.CreateScope();
            var vCtx = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var cantidadEnDb = await vCtx.TurnoDetalles.AsNoTracking()
                .CountAsync(td => td.Id_Peluquero == idPel && td.Turno!.Fecha == fechaObjetivo);
            Assert.Equal(1, cantidadEnDb);
        }

        [Fact]
        public async Task Prueba04_ModificarCancelarYProteccionesEnProceso()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var agendaSvc = scope.ServiceProvider.GetRequiredService<AgendaPeluqueroService>();
            var promoSvc = scope.ServiceProvider.GetRequiredService<PromocionService>();
            var turnoSvc = scope.ServiceProvider.GetRequiredService<TurnoService>();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var f1 = hoy.AddDays(4);

            var srv = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte Mod T04", Descripcion = "Mod", Precio = 10000m, Duracion = 30 }, null, null)).Data!;
            var pel = await CrearPeluqueroPruebaAsync(
                pelSvc, _fixture.AdminUserId, "T04Mod",
                [srv.Id_servicio], hoy, hoy.AddMonths(1),
                HorariosSemanaCompleta(new TimeOnly(9, 0), new TimeOnly(18, 0)));

            // Crear promo y asignación en ClientePromocion
            var promo = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Cancel T04",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 10m,
                FechaInicio = hoy,
                FechaFin = hoy.AddDays(20),
                ServiciosIds = [srv.Id_servicio]
            }, _fixture.AdminUserId)).Data!;

            var t1 = (await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Valeria", ClienteApellido = "T04",
                ClienteDni = "42000001",
                Fecha = f1,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId)).Data!;

            // Crear ClientePromocion para ese cliente y vincular en Edit
            var cp = new ClientePromocion
            {
                IdPromocion = promo.Id_Promocion,
                IdCliente = t1.IdCliente,
                Estado = EstadosClientePromocion.Disponible,
                AnioBeneficio = hoy.Year,
                FechaAsignacion = hoy
            };
            ctx.ClientePromociones.Add(cp);
            await ctx.SaveChangesAsync();

            var t2 = (await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Mateo", ClienteApellido = "Fijo",
                Fecha = f1,
                HoraInicio = new TimeOnly(11, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId)).Data!;

            // 1. Modificar excluyendo el propio turno (mover 10:00-10:30 -> 10:15-10:45 y vincular promo)
            var editOk = await turnoSvc.ModificarTurnoAsync(new TurnoEditarDto
            {
                IdTurno = t1.Id_Turno,
                CantidadPersonas = 1,
                IdClienteExistente = t1.IdCliente,
                Fecha = f1,
                HoraInicio = new TimeOnly(10, 15),
                IdPromocionSeleccionada = promo.Id_Promocion,
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.True(editOk.Succeeded, editOk.Message);

            var cpDespuesEdit = await ctx.ClientePromociones.AsNoTracking().FirstAsync(c => c.IdClientePromocion == cp.IdClientePromocion);
            Assert.Equal(EstadosClientePromocion.Reservada, cpDespuesEdit.Estado);
            Assert.Equal(t1.Id_Turno, cpDespuesEdit.IdTurno);

            // 2. Modificar generando conflicto con t2 (11:00) -> debe rechazar y conservar t1 en 10:15
            var editConflicto = await turnoSvc.ModificarTurnoAsync(new TurnoEditarDto
            {
                IdTurno = t1.Id_Turno,
                CantidadPersonas = 1,
                IdClienteExistente = t1.IdCliente,
                Fecha = f1,
                HoraInicio = new TimeOnly(10, 45),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.False(editConflicto.Succeeded);

            var t1Db = await ctx.Turnos.AsNoTracking().FirstAsync(t => t.Id_Turno == t1.Id_Turno);
            Assert.Equal(new TimeOnly(10, 15), t1Db.Hora_Inicio);

            // 3. Cancelar t1 -> conserva registro, libera ClientePromocion y libera el horario
            var canc = await turnoSvc.CancelarTurnoAsync(t1.Id_Turno, _fixture.AdminUserId, "Cliente reprograma");
            Assert.True(canc.Succeeded, canc.Message);

            var t1Cancelado = await ctx.Turnos.AsNoTracking().FirstAsync(t => t.Id_Turno == t1.Id_Turno);
            Assert.Equal(EstadosTurno.Cancelado, t1Cancelado.Estado);

            var cpLiberada = await ctx.ClientePromociones.AsNoTracking().FirstAsync(c => c.IdClientePromocion == cp.IdClientePromocion);
            Assert.Equal(EstadosClientePromocion.Disponible, cpLiberada.Estado);
            Assert.Null(cpLiberada.IdTurno);

            var reReservaOk = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Nuevo", ClienteApellido = "EnLibre",
                Fecha = f1,
                HoraInicio = new TimeOnly(10, 15),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pel.Id }]
            }, _fixture.AdminUserId);
            Assert.True(reReservaOk.Succeeded, reReservaOk.Message);

            // 4. Protecciones existentes con turno en estado "En proceso"
            var pelEsp = await CrearPeluqueroPruebaAsync(
                pelSvc, _fixture.AdminUserId, "T04Esp",
                [srv.Id_servicio], hoy, hoy.AddMonths(1),
                HorariosSemanaCompleta(new TimeOnly(0, 0), new TimeOnly(23, 59)));

            var ahora = AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);
            var hEsp = new TimeOnly(ahora.Hour, Math.Min(59, ahora.Minute));
            if (hEsp >= new TimeOnly(23, 0)) hEsp = new TimeOnly(22, 0);

            var resEsp = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                EsAtencionEspontanea = true,
                ClienteNombre = "EnCurso", ClienteApellido = "Prot",
                Fecha = hoy,
                HoraInicio = hEsp,
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = pelEsp.Id }]
            }, _fixture.AdminUserId);
            Assert.True(resEsp.Succeeded, resEsp.Message);

            Assert.False((await pelSvc.DarDeBajaPeluqueroAsync(pelEsp.Id, _fixture.AdminUserId)).Succeeded);
            Assert.False((await pelSvc.ActualizarServiciosPeluqueroAsync(pelEsp.Id, new List<int>(), _fixture.AdminUserId)).Succeeded);
            Assert.False((await srvSvc.DesactivarAsync(srv.Id_servicio, _fixture.AdminUserId)).Succeeded);
            var agEsp = await agendaSvc.ObtenerAgendaPeluqueroAsync(pelEsp.Id);
            Assert.False((await agendaSvc.EliminarAgendaLogicaAsync(agEsp[0].IdAgenda, pelEsp.Id, _fixture.AdminUserId)).Succeeded);
        }

        [Fact]
        public async Task Prueba05_RegistrarFinalizacionTardanzaInsumosEquipamientoPromocionesYVenta()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tipoInsSvc = scope.ServiceProvider.GetRequiredService<TipoInsumoService>();
            var invSvc = scope.ServiceProvider.GetRequiredService<InventarioService>();
            var eqSvc = scope.ServiceProvider.GetRequiredService<EquipamientoService>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var promoSvc = scope.ServiceProvider.GetRequiredService<PromocionService>();
            var turnoSvc = scope.ServiceProvider.GetRequiredService<TurnoService>();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var fFut = hoy.AddDays(2);

            // Insumo con receta real (> 0): shampoo de 100 ml
            var tipoShampoo = new TipoInsumo
            {
                Nombre = "Shampoo Nutritivo T05",
                Marca = "Loreal",
                UnidadMedida = "ml",
                ContenidoNeto = 100m,
                StockMinimo = 1
            };
            await tipoInsSvc.CrearAsync(tipoShampoo);

            // Ingresar 1 envase de 100 ml
            var loteRes = await invSvc.RegistrarIngresoLoteAsync(new RegistrarLoteDto
            {
                IdTipoInsumo = tipoShampoo.IdTipoInsumo,
                NroLote = "LOTE-T05",
                FechaIngreso = hoy,
                FechaVencimiento = hoy.AddMonths(6),
                CantidadEnvases = 1,
                CostoUnitario = 1500m,
                UsarCompraExistente = false,
                FechaCompra = hoy,
                Proveedor = "Prov Test",
                TotalCompra = 1500m
            }, _fixture.AdminUserId);
            Assert.True(loteRes.Succeeded, loteRes.Message);

            // Equipamiento reutilizable: 1 sola unidad
            var secador = (await eqSvc.CrearAsync(new EquipamientoCrearDto
            {
                Nombre = "Secador Único T05",
                Marca = "Gama",
                Cantidad = 1,
                Estado = EstadosEquipamiento.Activo
            }, _fixture.AdminUserId)).Data!;

            // Servicios con receta CantidadEstimada = 60 ml y equipamiento requerido = 1
            var srvA = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Lavado y Secado T05", Descripcion = "LS", Precio = 10000m, Duracion = 30 },
                null,
                [new ServicioEquipamientoInputVm { IdEquipamiento = secador.IdEquipamiento, CantidadRequerida = 1 }],
                _fixture.AdminUserId,
                [new ServicioInsumoInputVm { IdTipoInsumo = tipoShampoo.IdTipoInsumo, CantidadEstimada = 60m }])).Data!;

            var srvB = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Nutrición T05", Descripcion = "NT", Precio = 20000m, Duracion = 30 },
                null,
                null,
                _fixture.AdminUserId,
                [new ServicioInsumoInputVm { IdTipoInsumo = tipoShampoo.IdTipoInsumo, CantidadEstimada = 60m }])).Data!;

            // Verificar persistencia real de Cantidad_Estimada en ServicioInsumo
            var recetaDb = await ctx.ServicioInsumo.AsNoTracking().FirstAsync(x => x.Id_Servicio == srvA.Id_servicio);
            Assert.Equal(60m, recetaDb.Cantidad_Estimada);

            // Combo promoción: requiere srvA + srvB (20% OFF -> -$6.000 sobre $30.000 = $24.000)
            var promoCombo = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Combo T05",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 20m,
                FechaInicio = hoy,
                FechaFin = hoy.AddDays(30),
                ServiciosIds = [srvA.Id_servicio, srvB.Id_servicio]
            }, _fixture.AdminUserId)).Data!;

            var pel1 = await CrearPeluqueroPruebaAsync(pelSvc, _fixture.AdminUserId, "T05Uno", [srvA.Id_servicio, srvB.Id_servicio], hoy, hoy.AddMonths(1), HorariosSemanaCompleta(new TimeOnly(8, 0), new TimeOnly(20, 0)));
            var pel2 = await CrearPeluqueroPruebaAsync(pelSvc, _fixture.AdminUserId, "T05Dos", [srvA.Id_servicio, srvB.Id_servicio], hoy, hoy.AddMonths(1), HorariosSemanaCompleta(new TimeOnly(8, 0), new TimeOnly(20, 0)));

            // 1. Combo incompleto (solo srvA) debe rechazarse
            var resPromoInval = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Lucas", ClienteApellido = "ComboInval",
                Fecha = fFut,
                HoraInicio = new TimeOnly(16, 0),
                IdPromocionSeleccionada = promoCombo.Id_Promocion,
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvA.Id_servicio, IdPeluquero = pel1.Id }]
            }, _fixture.AdminUserId);
            Assert.False(resPromoInval.Succeeded);

            // 2. Reserva válida 16:00-16:30 para pel1 usando Secador Único
            var tA = (await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Camila", ClienteApellido = "TurnoA",
                ClienteDni = "43000001",
                Fecha = fFut,
                HoraInicio = new TimeOnly(16, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvA.Id_servicio, IdPeluquero = pel1.Id }]
            }, _fixture.AdminUserId)).Data!;

            // Otro peluquero (pel2) NO puede reservar 16:15-16:45 porque el equipamiento tiene cantidad = 1
            var conflictoEquip = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Diego", ClienteApellido = "ConfEq",
                Fecha = fFut,
                HoraInicio = new TimeOnly(16, 15),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvA.Id_servicio, IdPeluquero = pel2.Id }]
            }, _fixture.AdminUserId);
            Assert.False(conflictoEquip.Succeeded);

            // 3. Finalización de tA dentro de tolerancia (previsto 16:30 -> real 16:35 = Concluido)
            var regA = await turnoSvc.RegistrarTurnoAsync(new TurnoRegistrarFinalizacionDto
            {
                IdTurno = tA.Id_Turno,
                FechaFinReal = fFut,
                HoraFinReal = new TimeOnly(16, 35),
                Sena = 2000m
            }, _fixture.AdminUserId);

            Assert.True(regA.Succeeded, regA.Message);
            Assert.Equal(EstadosTurno.Concluido, regA.Data!.Turno.Estado);
            Assert.Equal(new TimeOnly(16, 30), regA.Data.Turno.HoraFin); // hora prevista preservada
            Assert.NotNull(regA.Data.Venta);
            Assert.Equal(10000m, regA.Data.Venta!.Total);
            Assert.Equal(2000m, regA.Data.Venta.Sena);

            // Stock restante debe ser 100 - 60 = 40 ml y equipamiento sigue con Cantidad = 1
            var stockTrasA = await invSvc.ObtenerStockDisponiblePorTiposAsync([tipoShampoo.IdTipoInsumo], fFut);
            Assert.Equal(40m, stockTrasA[tipoShampoo.IdTipoInsumo]);
            var secadorDb = await ctx.Equipamientos.AsNoTracking().FirstAsync(e => e.IdEquipamiento == secador.IdEquipamiento);
            Assert.Equal(1, secadorDb.Cantidad);

            // Rechazo de doble finalización
            var dobleReg = await turnoSvc.RegistrarTurnoAsync(new TurnoRegistrarFinalizacionDto
            {
                IdTurno = tA.Id_Turno,
                FechaFinReal = fFut,
                HoraFinReal = new TimeOnly(16, 35)
            }, _fixture.AdminUserId);
            Assert.False(dobleReg.Succeeded);

            // 4. Al finalizar tA, pel2 SÍ puede usar el secador en 16:15-17:15 (combo srvA + srvB = 60 min, 120 ml totales)
            var tB = (await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Nora", ClienteApellido = "StockInsuf",
                Fecha = fFut,
                HoraInicio = new TimeOnly(16, 15),
                IdPromocionSeleccionada = promoCombo.Id_Promocion,
                Asignaciones =
                [
                    new AsignacionServicioPeluqueroDto { IdServicio = srvA.Id_servicio, IdPeluquero = pel2.Id },
                    new AsignacionServicioPeluqueroDto { IdServicio = srvB.Id_servicio, IdPeluquero = pel2.Id }
                ]
            }, _fixture.AdminUserId)).Data!;

            // Solo quedan 40 ml -> tB requiere 120 ml -> debe FALLAR y revertir TODO transaccionalmente
            var regSinStock = await turnoSvc.RegistrarTurnoAsync(new TurnoRegistrarFinalizacionDto
            {
                IdTurno = tB.Id_Turno,
                FechaFinReal = fFut,
                HoraFinReal = new TimeOnly(17, 15),
                IdPromocionAplicar = promoCombo.Id_Promocion
            }, _fixture.AdminUserId);
            Assert.False(regSinStock.Succeeded);

            var stockIntacto = await invSvc.ObtenerStockDisponiblePorTiposAsync([tipoShampoo.IdTipoInsumo], fFut);
            Assert.Equal(40m, stockIntacto[tipoShampoo.IdTipoInsumo]);
            var tBState = await ctx.Turnos.AsNoTracking().FirstAsync(t => t.Id_Turno == tB.Id_Turno);
            Assert.Equal(EstadosTurno.Reservado, tBState.Estado);
            Assert.False(await ctx.VentasTurno.AnyAsync(v => v.IdTurno == tB.Id_Turno));

            // Ingresar 1 envase adicional (100 ml => 140 ml total) -> ahora tB se finaliza con tardanza (17:15 previsto -> 17:21 = +6 min)
            await invSvc.RegistrarIngresoLoteAsync(new RegistrarLoteDto
            {
                IdTipoInsumo = tipoShampoo.IdTipoInsumo,
                NroLote = "LOTE-T05-2",
                FechaIngreso = hoy,
                FechaVencimiento = hoy.AddMonths(7),
                CantidadEnvases = 1,
                CostoUnitario = 1500m,
                UsarCompraExistente = false,
                FechaCompra = hoy,
                Proveedor = "Prov Test",
                TotalCompra = 1500m
            }, _fixture.AdminUserId);

            var regConTardanza = await turnoSvc.RegistrarTurnoAsync(new TurnoRegistrarFinalizacionDto
            {
                IdTurno = tB.Id_Turno,
                FechaFinReal = fFut,
                HoraFinReal = new TimeOnly(17, 21),
                IdPromocionAplicar = promoCombo.Id_Promocion
            }, _fixture.AdminUserId);
            Assert.True(regConTardanza.Succeeded, regConTardanza.Message);
            Assert.Equal(EstadosTurno.ConcluidoConTardanza, regConTardanza.Data!.Turno.Estado);
            Assert.Equal(new TimeOnly(17, 15), regConTardanza.Data.Turno.HoraFin);
            Assert.Equal(30000m, regConTardanza.Data.Venta!.Subtotal);
            Assert.Equal(6000m, regConTardanza.Data.Venta.Descuento);
            Assert.Equal(24000m, regConTardanza.Data.Venta.Total);
            Assert.Equal(2, regConTardanza.Data.Venta.Detalles.Count);

            var stockFinal = await invSvc.ObtenerStockDisponiblePorTiposAsync([tipoShampoo.IdTipoInsumo], fFut);
            Assert.Equal(20m, stockFinal[tipoShampoo.IdTipoInsumo]); // 140 - 120 = 20

            // Cancelado no puede finalizarse
            var tC = (await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Beto", ClienteApellido = "Cancelado",
                Fecha = fFut,
                HoraInicio = new TimeOnly(18, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srvB.Id_servicio, IdPeluquero = pel1.Id }]
            }, _fixture.AdminUserId)).Data!;
            Assert.True((await turnoSvc.CancelarTurnoAsync(tC.Id_Turno, _fixture.AdminUserId, "No asiste")).Succeeded);
            var regCancelado = await turnoSvc.RegistrarTurnoAsync(new TurnoRegistrarFinalizacionDto
            {
                IdTurno = tC.Id_Turno,
                FechaFinReal = fFut,
                HoraFinReal = new TimeOnly(18, 30)
            }, _fixture.AdminUserId);
            Assert.False(regCancelado.Succeeded);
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
                opt.UseNpgsql(TurnoDatabaseFixture.TestConnectionString));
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
            });
            builder.Services.AddScoped<IAuthorizationHandler, GestionInventarioHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, GestionPeluquerosHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, PerfilPeluqueroHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, GestionTurnosHandler>();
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
        public async Task Prueba06_IntegracionHttpReal_SeguridadRolesMultibarberCalendarioYMiPerfil()
        {
            await using var app = CrearServidorHttpPrueba();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var fechaTurno = hoy.AddDays(3);
            int idSrv1, idSrv2, idPel1, idPel2;

            using (var scope = app.Services.CreateScope())
            {
                var rolSvc = scope.ServiceProvider.GetRequiredService<RolService>();
                var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
                var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
                var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();

                var rolAdm = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");
                var rolCli = await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente");

                async Task EnsureUserAsync(string email, Rol rol)
                {
                    if (await userMgr.FindByEmailAsync(email) != null) return;
                    var u = new Usuario
                    {
                        Nombre = "Test",
                        Apellido = rol.Name!,
                        UserName = email,
                        Email = email,
                        EmailConfirmed = true,
                        Estado = EstadosRegistro.Activo,
                        IdRol = rol.Id
                    };
                    Assert.True((await userMgr.CreateAsync(u, "HairAppTest#2026")).Succeeded);
                    await userMgr.AddToRoleAsync(u, rol.Name!);
                }

                await EnsureUserAsync("adm.t06@hairapp.local", rolAdm);
                await EnsureUserAsync("cli.t06@hairapp.local", rolCli);

                var s1 = (await srvSvc.CrearConAsociacionesAsync(
                    new Servicio { Nombre = "Corte Http T06", Descripcion = "C", Precio = 10000m, Duracion = 30 }, null, null)).Data!;
                var s2 = (await srvSvc.CrearConAsociacionesAsync(
                    new Servicio { Nombre = "Barba Http T06", Descripcion = "B", Precio = 6000m, Duracion = 20 }, null, null)).Data!;
                idSrv1 = s1.Id_servicio;
                idSrv2 = s2.Id_servicio;

                var p1 = await CrearPeluqueroPruebaAsync(pelSvc, _fixture.AdminUserId, "T06PelUno", [idSrv1, idSrv2], hoy, hoy.AddMonths(2), HorariosSemanaCompleta(new TimeOnly(8, 0), new TimeOnly(20, 0)));
                var p2 = await CrearPeluqueroPruebaAsync(pelSvc, _fixture.AdminUserId, "T06PelDos", [idSrv1, idSrv2], hoy, hoy.AddMonths(2), HorariosSemanaCompleta(new TimeOnly(8, 0), new TimeOnly(20, 0)));
                idPel1 = p1.Id;
                idPel2 = p2.Id;
            }

            await app.StartAsync();
            try
            {
                var address = app.Services.GetRequiredService<IServer>().Features
                    .Get<IServerAddressesFeature>()!.Addresses.First();

                // 1. Anónimo y Cliente no acceden a /Turnos
                using (var anon = CrearClienteHttp(address))
                {
                    var rAnon = await anon.GetAsync("/Turnos");
                    Assert.Equal(HttpStatusCode.Redirect, rAnon.StatusCode);
                    Assert.Contains("/Identity/Account/Login", rAnon.Headers.Location?.ToString());
                }

                using (var cliClient = CrearClienteHttp(address))
                {
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginHttpAsync(cliClient, "cli.t06@hairapp.local", "HairAppTest#2026")).StatusCode);
                    var rCli = await cliClient.GetAsync("/Turnos");
                    Assert.Equal(HttpStatusCode.Redirect, rCli.StatusCode);
                    Assert.Contains("AccessDenied", rCli.Headers.Location?.ToString());
                }

                int idTurnoPel1, idTurnoPel2, idTurnoCompartido;

                // 2. Administrador reserva 3 turnos vía HTTP (Pel1, Pel2 y Compartido Pel1+Pel2) y consulta todas las vistas
                using (var admClient = CrearClienteHttp(address))
                {
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginHttpAsync(admClient, "adm.t06@hairapp.local", "HairAppTest#2026")).StatusCode);

                    var idxGet = await admClient.GetAsync("/Turnos");
                    Assert.Equal(HttpStatusCode.OK, idxGet.StatusCode);
                    Assert.Contains("Gestión de Turnos", await idxGet.Content.ReadAsStringAsync());

                    var calGet = await admClient.GetAsync($"/Turnos/Calendario?fecha={fechaTurno:yyyy-MM-dd}&vista=semana");
                    Assert.Equal(HttpStatusCode.OK, calGet.StatusCode);
                    Assert.Contains("Calendario de Turnos", await calGet.Content.ReadAsStringAsync());

                    async Task<int> CrearTurnoHttpAsync(string nombreCli, TimeOnly horaIni, List<(int srv, int pel)> asigs)
                    {
                        var createGet = await admClient.GetAsync("/Turnos/Create");
                        Assert.Equal(HttpStatusCode.OK, createGet.StatusCode);
                        var token = ExtraerTokenAntiforgery(await createGet.Content.ReadAsStringAsync());

                        var form = new List<KeyValuePair<string, string>>
                        {
                            new("__RequestVerificationToken", token),
                            new("EsAtencionEspontanea", "false"),
                            new("CantidadPersonas", "1"),
                            new("ClienteNombre", nombreCli),
                            new("ClienteApellido", "HttpT06"),
                            new("Fecha", fechaTurno.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                            new("HoraInicio", horaIni.ToString("HH:mm", CultureInfo.InvariantCulture))
                        };
                        for (int i = 0; i < asigs.Count; i++)
                        {
                            form.Add(new($"Asignaciones[{i}].IdServicio", asigs[i].srv.ToString()));
                            form.Add(new($"Asignaciones[{i}].IdPeluquero", asigs[i].pel.ToString()));
                        }

                        var post = await admClient.PostAsync("/Turnos/Create", new FormUrlEncodedContent(form));
                        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
                        var loc = post.Headers.Location?.ToString() ?? string.Empty;
                        Assert.Contains("/Turnos/Details/", loc);
                        return int.Parse(loc.Split('/').Last());
                    }

                    idTurnoPel1 = await CrearTurnoHttpAsync("SoloPelUno", new TimeOnly(9, 0), [(idSrv1, idPel1)]);
                    idTurnoPel2 = await CrearTurnoHttpAsync("SoloPelDos", new TimeOnly(9, 0), [(idSrv1, idPel2)]);
                    idTurnoCompartido = await CrearTurnoHttpAsync("Compartido", new TimeOnly(11, 0), [(idSrv1, idPel1), (idSrv2, idPel2)]);

                    Assert.Equal(HttpStatusCode.OK, (await admClient.GetAsync($"/Turnos/Edit/{idTurnoPel1}")).StatusCode);
                    Assert.Equal(HttpStatusCode.OK, (await admClient.GetAsync($"/Turnos/Registrar/{idTurnoPel1}")).StatusCode);

                    var jsonCli = await admClient.GetAsync("/Turnos/BuscarClientes?term=SoloPelUno");
                    Assert.Equal(HttpStatusCode.OK, jsonCli.StatusCode);
                    Assert.Contains("SoloPelUno", await jsonCli.Content.ReadAsStringAsync());
                }

                // 3. Peluquero1: ve sus turnos y MiPerfil integrado; NO puede ver/editar/cancelar turno ajeno ni modificar/cancelar turno compartido
                using (var pelClient = CrearClienteHttp(address))
                {
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginHttpAsync(pelClient, "pel.t06peluno@hairapp.local", "HairAppPel#2026")).StatusCode);

                    var miPerfilRes = await pelClient.GetAsync("/Peluqueros/MiPerfil");
                    Assert.Equal(HttpStatusCode.OK, miPerfilRes.StatusCode);
                    var miPerfilHtml = await miPerfilRes.Content.ReadAsStringAsync();
                    Assert.Contains("Mis turnos y atención", miPerfilHtml);
                    Assert.Contains("SoloPelUno HttpT06", miPerfilHtml);

                    var idxPelHtml = await (await pelClient.GetAsync("/Turnos")).Content.ReadAsStringAsync();
                    Assert.Contains("SoloPelUno HttpT06", idxPelHtml);
                    Assert.DoesNotContain("SoloPelDos HttpT06", idxPelHtml);

                    // Turno propio accesible
                    var detPropio = await pelClient.GetAsync($"/Turnos/Details/{idTurnoPel1}");
                    Assert.Equal(HttpStatusCode.OK, detPropio.StatusCode);
                    var tokenDet = ExtraerTokenAntiforgery(await detPropio.Content.ReadAsStringAsync());

                    // Turno ajeno bloqueado
                    var detAjeno = await pelClient.GetAsync($"/Turnos/Details/{idTurnoPel2}");
                    Assert.Equal(HttpStatusCode.Redirect, detAjeno.StatusCode);
                    Assert.Contains("/Turnos", detAjeno.Headers.Location?.ToString());

                    var editAjeno = await pelClient.GetAsync($"/Turnos/Edit/{idTurnoPel2}");
                    Assert.Equal(HttpStatusCode.Redirect, editAjeno.StatusCode);

                    // Turno compartido con Pel2: Pel1 puede verlo pero NO modificarlo ni cancelarlo
                    Assert.Equal(HttpStatusCode.OK, (await pelClient.GetAsync($"/Turnos/Details/{idTurnoCompartido}")).StatusCode);
                    var editCompartido = await pelClient.GetAsync($"/Turnos/Edit/{idTurnoCompartido}");
                    Assert.Equal(HttpStatusCode.Redirect, editCompartido.StatusCode);

                    var cancelCompartido = await pelClient.PostAsync("/Turnos/Cancelar", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenDet,
                        ["id"] = idTurnoCompartido.ToString(),
                        ["motivo"] = "Intento sin permiso global"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, cancelCompartido.StatusCode);

                    // Finalizar turno propio por HTTP POST en Registrar
                    var regGet = await pelClient.GetAsync($"/Turnos/Registrar/{idTurnoPel1}");
                    Assert.Equal(HttpStatusCode.OK, regGet.StatusCode);
                    var tokenReg = ExtraerTokenAntiforgery(await regGet.Content.ReadAsStringAsync());

                    var regPost = await pelClient.PostAsync("/Turnos/Registrar", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenReg,
                        ["IdTurno"] = idTurnoPel1.ToString(),
                        ["FechaFinReal"] = fechaTurno.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["HoraFinReal"] = "09:33",
                        ["Sena"] = "0"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, regPost.StatusCode);
                }

                // Verificar en BD resultados finales y trazas de AccesoDenegado
                using var vScope = app.Services.CreateScope();
                var vCtx = vScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var t1Db = await vCtx.Turnos.AsNoTracking().FirstAsync(t => t.Id_Turno == idTurnoPel1);
                var tCompDb = await vCtx.Turnos.AsNoTracking().FirstAsync(t => t.Id_Turno == idTurnoCompartido);
                Assert.Equal(EstadosTurno.Concluido, t1Db.Estado);
                Assert.Equal(EstadosTurno.Reservado, tCompDb.Estado);
                Assert.True(await vCtx.Auditorias.AnyAsync(a => a.EntidadAfectada == "Turno" && a.TipoAccion == "AccesoDenegado"));
            }
            finally
            {
                await app.StopAsync();
            }
        }
    }
}
