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
    public class PeluqueroDatabaseFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_peluqueros;Username=postgres;Password=postgres;Include Error Detail=true";

        public int AdminUserId { get; private set; }
        public int AdminRoleId { get; private set; }
        public int ClienteRoleId { get; private set; }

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
                services.AddScoped<AgendaPeluqueroService>();
                services.AddScoped<PeluqueroService>();
                services.AddScoped<ServicioService>();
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
                    Descripcion = "Administrador pruebas peluqueros",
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
                    Descripcion = "Cliente pruebas peluqueros",
                    ConcurrencyStamp = Guid.NewGuid().ToString()
                };
                ctx.Roles.Add(rolCliente);
                await ctx.SaveChangesAsync();
            }
            ClienteRoleId = rolCliente.Id;

            var adminUser = new Usuario
            {
                Nombre = "Admin",
                Apellido = "PeluquerosTest",
                UserName = "admin.peluqueros@hairapp.local",
                NormalizedUserName = "ADMIN.PELUQUEROS@HAIRAPP.LOCAL",
                Email = "admin.peluqueros@hairapp.local",
                NormalizedEmail = "ADMIN.PELUQUEROS@HAIRAPP.LOCAL",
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
            }
        }
    }

    public class PeluqueroIntegrationTests : IClassFixture<PeluqueroDatabaseFixture>
    {
        private readonly PeluqueroDatabaseFixture _fixture;

        public PeluqueroIntegrationTests(PeluqueroDatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        private async Task<Cliente> CrearClienteTestAsync(ApplicationDbContext ctx, string sufijo, string? emailOverride = null)
        {
            var email = (emailOverride ?? $"cli.{sufijo}@hairapp.local").ToLowerInvariant();
            var u = new Usuario
            {
                Nombre = "Cliente",
                Apellido = sufijo,
                UserName = email,
                NormalizedUserName = email.ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                Estado = EstadosRegistro.Activo,
                IdRol = _fixture.ClienteRoleId,
                SecurityStamp = Guid.NewGuid().ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };
            ctx.Usuarios.Add(u);
            await ctx.SaveChangesAsync();

            var cliente = new Cliente { IdUsuario = u.Id, FechaNacimiento = new DateOnly(1992, 8, 15) };
            ctx.Clientes.Add(cliente);
            await ctx.SaveChangesAsync();
            return cliente;
        }

        private static List<HorarioSemanalInputDto> HorarioLunesDefault() =>
        [
            new HorarioSemanalInputDto
            {
                DiaSemana = DiasSemanaIso.Lunes,
                TipoTurno = TiposTurnoHorario.Maniana,
                HoraInicio = new TimeOnly(8, 0),
                HoraFin = new TimeOnly(12, 0)
            }
        ];

        [Fact]
        public async Task Prueba01_AltaInternaIdentityYPrevencionDuplicadosYAtomicidad()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();

            var clienteDup = await CrearClienteTestAsync(ctx, "P01", "correo.ocupado@hairapp.local");
            Assert.NotNull(clienteDup);

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            const string pass = "HairAppPass#2026";

            // 1. Alta interna válida sin servicios (opcional) pero con agenda obligatoria
            var resOk = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Martín",
                Apellido = "Gómez",
                Dni = "30.123.456",
                Telefono = "+54 11 5555-1234",
                Email = "martin.gomez.p01@hairapp.local",
                Password = pass,
                ConfirmPassword = pass,
                Estado = EstadosRegistro.Activo,
                FechaContratacion = hoy.AddDays(-10),
                Comision = 35.5m,
                Especialidad = "Colorimetría y cortes",
                Descripcion = "Especialista senior",
                ServiciosIds = new List<int>(),
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddMonths(3),
                AgendaEstado = EstadosRegistro.Activo,
                Horarios = HorarioLunesDefault()
            }, _fixture.AdminUserId);

            Assert.True(resOk.Succeeded, resOk.Message);
            var pel = resOk.Data!;
            var usuario = await userMgr.FindByIdAsync(pel.IdUsuario.ToString());
            Assert.NotNull(usuario);
            Assert.Equal("30123456", usuario!.Dni);
            Assert.NotEqual(pass, usuario.PasswordHash);
            Assert.False(string.IsNullOrWhiteSpace(usuario.PasswordHash));
            Assert.True(await userMgr.CheckPasswordAsync(usuario, pass));
            Assert.True(await userMgr.IsInRoleAsync(usuario, NombresRol.Peluquero));

            var rolPel = await ctx.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Name == NombresRol.Peluquero);
            Assert.NotNull(rolPel);
            Assert.Equal(rolPel!.Id, usuario.IdRol);

            // 2. Rechazo por duplicado de DNI, teléfono (normalizados) y email (Identity global)
            var usuariosAntes = await ctx.Usuarios.CountAsync();

            var dupDni = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Otro", Apellido = "Uno", Dni = "30123456",
                Telefono = "1144440001", Email = "otro1.p01@hairapp.local",
                Password = pass, ConfirmPassword = pass, Comision = 20m,
                AgendaFechaDesde = hoy, Horarios = HorarioLunesDefault()
            }, _fixture.AdminUserId);
            Assert.False(dupDni.Succeeded);

            var dupTel = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Otro", Apellido = "Dos", Dni = "30123999",
                Telefono = "541155551234", Email = "otro2.p01@hairapp.local",
                Password = pass, ConfirmPassword = pass, Comision = 20m,
                AgendaFechaDesde = hoy, Horarios = HorarioLunesDefault()
            }, _fixture.AdminUserId);
            Assert.False(dupTel.Succeeded);

            var dupEmail = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Otro", Apellido = "Tres", Dni = "30123998",
                Telefono = "1144440003", Email = "CORREO.OCUPADO@hairapp.local",
                Password = pass, ConfirmPassword = pass, Comision = 20m,
                AgendaFechaDesde = hoy, Horarios = HorarioLunesDefault()
            }, _fixture.AdminUserId);
            Assert.False(dupEmail.Succeeded);

            // 3. Rechazos de datos inválidos / falta de agenda / atomicidad sin huérfanos ante fallo de Identity
            var sinAgenda = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Sin", Apellido = "Agenda", Dni = "31000001",
                Telefono = "1144441111", Email = "sinagenda.p01@hairapp.local",
                Password = pass, ConfirmPassword = pass, Comision = 25m,
                AgendaFechaDesde = hoy, Horarios = new List<HorarioSemanalInputDto>()
            }, _fixture.AdminUserId);
            Assert.False(sinAgenda.Succeeded);

            var passDebil = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Atomico", Apellido = "Rollback", Dni = "31000002",
                Telefono = "1144442222", Email = "atomico.p01@hairapp.local",
                Password = "abc", ConfirmPassword = "abc", Comision = 25m,
                AgendaFechaDesde = hoy, Horarios = HorarioLunesDefault()
            }, _fixture.AdminUserId);
            Assert.False(passDebil.Succeeded);

            Assert.Equal(usuariosAntes, await ctx.Usuarios.CountAsync());
            Assert.False(await ctx.Usuarios.AnyAsync(u => u.Email == "atomico.p01@hairapp.local"));

            // Auditoría sin secretos en texto plano
            var auds = await ctx.Auditorias.AsNoTracking()
                .Where(a => a.EntidadAfectada == "Peluquero")
                .ToListAsync();
            Assert.Contains(auds, a => a.TipoAccion == "Alta");
            Assert.All(auds, a => Assert.DoesNotContain(pass, a.Descripcion ?? string.Empty));
        }

        [Fact]
        public async Task Prueba02_ServiciosPeluqueroBusquedaEspecialidadYIntegridadTurnos()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();

            var srvCorte = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte Masculino P02", Descripcion = "Corte", Precio = 9500m, Duracion = 30 }, null, null)).Data!;
            var srvColor = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Colorimetría P02", Descripcion = "Color", Precio = 22000m, Duracion = 90 }, null, null)).Data!;
            var srvInact = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Servicio Viejo P02", Descripcion = "V", Precio = 5000m, Duracion = 20 }, null, null)).Data!;
            await srvSvc.DesactivarAsync(srvInact.Id_servicio);

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var alta = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Lucía",
                Apellido = "Ferreyra",
                Dni = "32111222",
                Telefono = "11-6000-2222",
                Email = "lucia.p02@hairapp.local",
                Password = "HairAppPass#2026",
                ConfirmPassword = "HairAppPass#2026",
                Comision = 40m,
                Especialidad = "Colorimetría y cortes masculinos", // solo texto descriptivo
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddMonths(6),
                Horarios = HorarioLunesDefault()
            }, _fixture.AdminUserId);
            Assert.True(alta.Succeeded, alta.Message);
            var pel = alta.Data!;

            // Especialidad descriptiva NO habilita para turnos sin PeluqueroServicio
            Assert.Empty(await pelSvc.ObtenerPeluquerosPorServicioAsync(srvColor.Id_servicio));

            // Rechazo de duplicados en entrada o servicios inactivos/inexistentes
            Assert.False((await pelSvc.ActualizarServiciosPeluqueroAsync(pel.Id, [srvCorte.Id_servicio, srvCorte.Id_servicio])).Succeeded);
            Assert.False((await pelSvc.ActualizarServiciosPeluqueroAsync(pel.Id, [srvInact.Id_servicio])).Succeeded);
            Assert.False((await pelSvc.ActualizarServiciosPeluqueroAsync(pel.Id, [999999])).Succeeded);

            // Asociación válida de múltiples servicios
            var asocOk = await pelSvc.ActualizarServiciosPeluqueroAsync(pel.Id, [srvCorte.Id_servicio, srvColor.Id_servicio], _fixture.AdminUserId);
            Assert.True(asocOk.Succeeded, asocOk.Message);

            var porServicio = await pelSvc.ObtenerPeluquerosPorServicioAsync(srvColor.Id_servicio);
            Assert.Contains(porServicio, p => p.IdPeluquero == pel.Id);

            // Búsquedas por nombre completo, DNI, teléfono normalizado, email y filtro de servicio
            Assert.Single((await pelSvc.BuscarPeluquerosAsync(new PeluqueroFiltroDto { Search = "Lucía Ferreyra" })).Items);
            Assert.Single((await pelSvc.BuscarPeluquerosAsync(new PeluqueroFiltroDto { Search = "32.111.222" })).Items);
            Assert.Single((await pelSvc.BuscarPeluquerosAsync(new PeluqueroFiltroDto { Search = "1160002222" })).Items);
            Assert.Single((await pelSvc.BuscarPeluquerosAsync(new PeluqueroFiltroDto { Search = "lucia.p02@" })).Items);
            Assert.Single((await pelSvc.BuscarPeluquerosAsync(new PeluqueroFiltroDto { IdServicio = srvCorte.Id_servicio })).Items);

            // Turno futuro en Corte Masculino impide desvincular ese servicio
            var cli = await CrearClienteTestAsync(ctx, "P02");
            var turno = new Turno
            {
                IdCliente = cli.Id,
                Fecha = hoy.AddDays(3),
                Hora_Inicio = new TimeOnly(9, 0),
                Hora_Fin = new TimeOnly(9, 30),
                Estado = "Reservado"
            };
            ctx.Turnos.Add(turno);
            await ctx.SaveChangesAsync();
            ctx.TurnoDetalles.Add(new TurnoDetalles { Id_Turno = turno.Id_Turno, Id_Peluquero = pel.Id, Id_Servicio = srvCorte.Id_servicio });
            await ctx.SaveChangesAsync();

            var quitarBloqueado = await pelSvc.ActualizarServiciosPeluqueroAsync(pel.Id, [srvColor.Id_servicio]);
            Assert.False(quitarBloqueado.Succeeded);

            // Cancelar el turno permite quitar Corte manteniendo Colorimetría
            turno.Estado = "Cancelado";
            await ctx.SaveChangesAsync();
            Assert.True((await pelSvc.ActualizarServiciosPeluqueroAsync(pel.Id, [srvColor.Id_servicio])).Succeeded);
        }

        [Fact]
        public async Task Prueba03_AgendasHorariosSemanalesExcepcionesYDisponibilidadTurnos()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var agendaSvc = scope.ServiceProvider.GetRequiredService<AgendaPeluqueroService>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();

            var srv = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Brushing P03", Descripcion = "B", Precio = 7000m, Duracion = 30 }, null, null)).Data!;

            // Fecha base en el futuro para evaluar con seguridad días de semana fijos
            var lunesBase = new DateOnly(2027, 4, 5); // 2027-04-05 es Lunes
            var finAgenda = lunesBase.AddDays(60);

            var pel = (await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Sofía",
                Apellido = "Méndez",
                Dni = "33222333",
                Telefono = "1177773333",
                Email = "sofia.p03@hairapp.local",
                Password = "HairAppPass#2026",
                ConfirmPassword = "HairAppPass#2026",
                Comision = 30m,
                ServiciosIds = [srv.Id_servicio],
                AgendaFechaDesde = lunesBase,
                AgendaFechaHasta = finAgenda,
                Horarios =
                [
                    new HorarioSemanalInputDto { DiaSemana = DiasSemanaIso.Lunes, TipoTurno = TiposTurnoHorario.Maniana, HoraInicio = new TimeOnly(8, 0), HoraFin = new TimeOnly(12, 0) },
                    new HorarioSemanalInputDto { DiaSemana = DiasSemanaIso.Lunes, TipoTurno = TiposTurnoHorario.Tarde, HoraInicio = new TimeOnly(15, 0), HoraFin = new TimeOnly(19, 0) },
                    new HorarioSemanalInputDto { DiaSemana = DiasSemanaIso.Martes, TipoTurno = TiposTurnoHorario.Maniana, HoraInicio = new TimeOnly(8, 0), HoraFin = new TimeOnly(12, 0) }
                ]
            }, _fixture.AdminUserId)).Data!;

            var agendas = await agendaSvc.ObtenerAgendaPeluqueroAsync(pel.Id);
            Assert.Single(agendas);
            var idAgenda = agendas[0].IdAgenda;
            Assert.Equal(3, agendas[0].HorariosSemanales.Count);

            // Rechazar franja superpuesta en mismo día, intervalo invertido y segunda agenda activa superpuesta
            var superpuesta = await agendaSvc.ModificarAgendaAsync(new AgendaEditarDto
            {
                IdAgenda = idAgenda,
                IdPeluquero = pel.Id,
                FechaDesde = lunesBase,
                FechaHasta = finAgenda,
                Estado = EstadosRegistro.Activo,
                Horarios =
                [
                    new HorarioSemanalInputDto { DiaSemana = DiasSemanaIso.Lunes, TipoTurno = TiposTurnoHorario.Maniana, HoraInicio = new TimeOnly(8, 0), HoraFin = new TimeOnly(12, 0) },
                    new HorarioSemanalInputDto { DiaSemana = DiasSemanaIso.Lunes, TipoTurno = TiposTurnoHorario.Tarde, HoraInicio = new TimeOnly(11, 30), HoraFin = new TimeOnly(15, 0) }
                ]
            });
            Assert.False(superpuesta.Succeeded);

            var agendaSolapada = await agendaSvc.CrearAgendaAsync(new AgendaCrearDto
            {
                IdPeluquero = pel.Id,
                FechaDesde = lunesBase.AddDays(10),
                FechaHasta = finAgenda.AddDays(10),
                Estado = EstadosRegistro.Activo,
                Horarios = HorarioLunesDefault()
            });
            Assert.False(agendaSolapada.Succeeded);

            // Excepción válida vs rango inválido vs fuera de agenda vs conflicto con turno futuro
            var excInvalida = await agendaSvc.RegistrarExcepcionHorarioAsync(new ExcepcionCrearDto
            {
                IdAgenda = idAgenda,
                IdPeluquero = pel.Id,
                FechaDesde = lunesBase.ToDateTime(new TimeOnly(11, 0)),
                FechaHasta = lunesBase.ToDateTime(new TimeOnly(9, 0)),
                Motivo = "Rango invertido"
            });
            Assert.False(excInvalida.Succeeded);

            var excFuera = await agendaSvc.RegistrarExcepcionHorarioAsync(new ExcepcionCrearDto
            {
                IdAgenda = idAgenda,
                IdPeluquero = pel.Id,
                FechaDesde = finAgenda.AddDays(5).ToDateTime(new TimeOnly(8, 0)),
                FechaHasta = finAgenda.AddDays(5).ToDateTime(new TimeOnly(12, 0)),
                Motivo = "Fuera de vigencia"
            });
            Assert.False(excFuera.Succeeded);

            // Turno futuro en Lunes 2027-04-12 09:00-10:00 bloquea excepción en esa franja
            var lunes2 = lunesBase.AddDays(7);
            var cli = await CrearClienteTestAsync(ctx, "P03");
            var turno = new Turno
            {
                IdCliente = cli.Id,
                Fecha = lunes2,
                Hora_Inicio = new TimeOnly(9, 0),
                Hora_Fin = new TimeOnly(10, 0),
                Estado = "Confirmado"
            };
            ctx.Turnos.Add(turno);
            await ctx.SaveChangesAsync();
            ctx.TurnoDetalles.Add(new TurnoDetalles { Id_Turno = turno.Id_Turno, Id_Peluquero = pel.Id, Id_Servicio = srv.Id_servicio });
            await ctx.SaveChangesAsync();

            var excConTurno = await agendaSvc.RegistrarExcepcionHorarioAsync(new ExcepcionCrearDto
            {
                IdAgenda = idAgenda,
                IdPeluquero = pel.Id,
                FechaDesde = lunes2.ToDateTime(new TimeOnly(8, 30)),
                FechaHasta = lunes2.ToDateTime(new TimeOnly(11, 30)),
                Motivo = "Trámite personal"
            });
            Assert.False(excConTurno.Succeeded);

            // Excepción válida a la tarde (16:00-18:00 del lunes2) no afecta al turno de la mañana
            var excOk = await agendaSvc.RegistrarExcepcionHorarioAsync(new ExcepcionCrearDto
            {
                IdAgenda = idAgenda,
                IdPeluquero = pel.Id,
                FechaDesde = lunes2.ToDateTime(new TimeOnly(16, 0)),
                FechaHasta = lunes2.ToDateTime(new TimeOnly(18, 0)),
                Motivo = "Turno médico"
            }, _fixture.AdminUserId);
            Assert.True(excOk.Succeeded, excOk.Message);

            // Modificar agenda de forma incremental debe conservar ExcepcionHorario registrada
            var hExistentes = agendas[0].HorariosSemanales;
            var editAgendaOk = await agendaSvc.ModificarAgendaAsync(new AgendaEditarDto
            {
                IdAgenda = idAgenda,
                IdPeluquero = pel.Id,
                FechaDesde = lunesBase,
                FechaHasta = finAgenda.AddDays(15),
                Estado = EstadosRegistro.Activo,
                Horarios =
                [
                    new HorarioSemanalInputDto { IdHorarioDetalle = hExistentes[0].IdHorarioDetalle, DiaSemana = hExistentes[0].DiaSemana, TipoTurno = hExistentes[0].TipoTurno, HoraInicio = hExistentes[0].HoraInicio, HoraFin = hExistentes[0].HoraFin },
                    new HorarioSemanalInputDto { IdHorarioDetalle = hExistentes[1].IdHorarioDetalle, DiaSemana = hExistentes[1].DiaSemana, TipoTurno = hExistentes[1].TipoTurno, HoraInicio = hExistentes[1].HoraInicio, HoraFin = hExistentes[1].HoraFin },
                    new HorarioSemanalInputDto { IdHorarioDetalle = hExistentes[2].IdHorarioDetalle, DiaSemana = hExistentes[2].DiaSemana, TipoTurno = hExistentes[2].TipoTurno, HoraInicio = hExistentes[2].HoraInicio, HoraFin = hExistentes[2].HoraFin }
                ]
            }, _fixture.AdminUserId);
            Assert.True(editAgendaOk.Succeeded, editAgendaOk.Message);
            Assert.Single(await agendaSvc.ObtenerExcepcionesAsync(pel.Id, idAgenda));

            // Verificación de compatibilidad futura con Turnos (Sección 13)
            var miercoles2 = lunes2.AddDays(2);
            Assert.True((await agendaSvc.VerificarDisponibilidadAgendaAsync(pel.Id, lunes2, new TimeOnly(10, 0), new TimeOnly(11, 0))).EstaDisponible);
            Assert.False((await agendaSvc.VerificarDisponibilidadAgendaAsync(pel.Id, lunes2, new TimeOnly(16, 30), new TimeOnly(17, 30))).EstaDisponible);
            Assert.False((await agendaSvc.VerificarDisponibilidadAgendaAsync(pel.Id, miercoles2, new TimeOnly(9, 0), new TimeOnly(10, 0))).EstaDisponible);

            var habManiana = await pelSvc.ObtenerPeluquerosHabilitadosParaServicioYHorarioAsync(srv.Id_servicio, lunes2, new TimeOnly(10, 0), new TimeOnly(11, 0));
            Assert.Contains(habManiana, p => p.IdPeluquero == pel.Id);
            var habTardeExc = await pelSvc.ObtenerPeluquerosHabilitadosParaServicioYHorarioAsync(srv.Id_servicio, lunes2, new TimeOnly(16, 30), new TimeOnly(17, 30));
            Assert.DoesNotContain(habTardeExc, p => p.IdPeluquero == pel.Id);
        }

        [Fact]
        public async Task Prueba04_BajaLogicaRestablecimientoYAuditoriaSinSecretos()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();

            var srv = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Lavado P04", Descripcion = "L", Precio = 4000m, Duracion = 15 }, null, null)).Data!;
            var hoy = DateOnly.FromDateTime(DateTime.Today);

            var pel = (await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Carlos",
                Apellido = "Vera",
                Dni = "34333444",
                Telefono = "1188884444",
                Email = "carlos.p04@hairapp.local",
                Password = "HairAppPass#2026",
                ConfirmPassword = "HairAppPass#2026",
                Comision = 25m,
                ServiciosIds = [srv.Id_servicio],
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddMonths(2),
                Horarios = HorarioLunesDefault()
            }, _fixture.AdminUserId)).Data!;

            // Turno futuro bloquea la baja lógica
            var cli = await CrearClienteTestAsync(ctx, "P04");
            var turno = new Turno
            {
                IdCliente = cli.Id,
                Fecha = hoy.AddDays(5),
                Hora_Inicio = new TimeOnly(10, 0),
                Hora_Fin = new TimeOnly(10, 15),
                Estado = "Reservado"
            };
            ctx.Turnos.Add(turno);
            await ctx.SaveChangesAsync();
            ctx.TurnoDetalles.Add(new TurnoDetalles { Id_Turno = turno.Id_Turno, Id_Peluquero = pel.Id, Id_Servicio = srv.Id_servicio });
            await ctx.SaveChangesAsync();

            var bajaBloq = await pelSvc.DarDeBajaPeluqueroAsync(pel.Id, _fixture.AdminUserId);
            Assert.False(bajaBloq.Succeeded);

            // Al finalizar/atender el turno se habilita la baja lógica sin eliminar historial
            turno.Estado = "Atendido";
            await ctx.SaveChangesAsync();

            var bajaOk = await pelSvc.DarDeBajaPeluqueroAsync(pel.Id, _fixture.AdminUserId);
            Assert.True(bajaOk.Succeeded, bajaOk.Message);

            var uInact = await userMgr.FindByIdAsync(pel.IdUsuario.ToString());
            Assert.Equal(EstadosRegistro.Inactivo, uInact!.Estado);
            Assert.NotNull(uInact.LockoutEnd);
            Assert.DoesNotContain(await pelSvc.ObtenerPeluquerosPorServicioAsync(srv.Id_servicio), x => x.IdPeluquero == pel.Id);

            // Restablecimiento administrativo
            var restOk = await pelSvc.RestablecerPeluqueroAsync(pel.Id, _fixture.AdminUserId);
            Assert.True(restOk.Succeeded, restOk.Message);

            var uAct = await userMgr.FindByIdAsync(pel.IdUsuario.ToString());
            Assert.Equal(EstadosRegistro.Activo, uAct!.Estado);
            Assert.Null(uAct.LockoutEnd);
            Assert.Contains(await pelSvc.ObtenerPeluquerosPorServicioAsync(srv.Id_servicio), x => x.IdPeluquero == pel.Id);

            // Verificar auditoría completa
            var acciones = await ctx.Auditorias.AsNoTracking()
                .Where(a => a.EntidadAfectada == "Peluquero")
                .Select(a => a.TipoAccion)
                .ToListAsync();
            Assert.Contains("Alta", acciones);
            Assert.Contains("Baja", acciones);
            Assert.Contains("Restablecimiento", acciones);
        }

        [Fact]
        public async Task Prueba05_IntegracionHttpReal_SeguridadLoginPerfilPropioYAntiOverposting()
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
                ApplicationName = typeof(PeluquerosController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            builder.Services.AddDbContext<ApplicationDbContext>(opt =>
                opt.UseNpgsql(PeluqueroDatabaseFixture.TestConnectionString));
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
            });
            builder.Services.AddScoped<IAuthorizationHandler, GestionInventarioHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, GestionPeluquerosHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, PerfilPeluqueroHandler>();
            builder.Services.AddScoped<RolService>();
            builder.Services.AddScoped<PermisoService>();
            builder.Services.AddScoped<AuditoriaService>();
            builder.Services.AddScoped<TipoInsumoService>();
            builder.Services.AddScoped<EquipamientoService>();
            builder.Services.AddScoped<ServicioService>();
            builder.Services.AddScoped<AgendaPeluqueroService>();
            builder.Services.AddScoped<PeluqueroService>();
            builder.Services.AddControllersWithViews()
                .AddApplicationPart(typeof(PeluquerosController).Assembly);
            builder.Services.AddRazorPages();

            await using var app = builder.Build();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
            app.MapRazorPages();

            int srvId1;
            using (var scope = app.Services.CreateScope())
            {
                var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var rolSvc = scope.ServiceProvider.GetRequiredService<RolService>();
                var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
                var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();

                var rolAdm = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");
                var rolCli = await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente");
                await rolSvc.ObtenerOCrearAsync(NombresRol.Peluquero, "Peluquero");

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
                    var r = await userMgr.CreateAsync(u, "HairAppTest#2026");
                    Assert.True(r.Succeeded, string.Join("; ", r.Errors.Select(e => e.Description)));
                    await userMgr.AddToRoleAsync(u, rol.Name!);
                }

                await EnsureUserAsync("adm.p05@hairapp.local", rolAdm);
                await EnsureUserAsync("cli.p05@hairapp.local", rolCli);

                var s = (await srvSvc.CrearConAsociacionesAsync(
                    new Servicio { Nombre = "Corte Http P05", Descripcion = "Http", Precio = 11000m, Duracion = 30 }, null, null)).Data!;
                srvId1 = s.Id_servicio;
                Assert.True(await ctx.Servicios.AnyAsync(x => x.Id_servicio == srvId1));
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

                async Task<HttpResponseMessage> LoginAsync(HttpClient c, string email, string password)
                {
                    var getLogin = await c.GetAsync("/Identity/Account/Login");
                    Assert.Equal(HttpStatusCode.OK, getLogin.StatusCode);
                    var token = ExtraerToken(await getLogin.Content.ReadAsStringAsync());

                    return await c.PostAsync("/Identity/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["Input.Email"] = email,
                        ["Input.Password"] = password,
                        ["Input.RememberMe"] = "false",
                        ["__RequestVerificationToken"] = token
                    }));
                }

                // 1. Anónimo y Cliente no acceden a Peluqueros ni MiPerfil
                using (var anon = CrearCliente(address))
                {
                    var r1 = await anon.GetAsync("/Peluqueros");
                    Assert.Equal(HttpStatusCode.Redirect, r1.StatusCode);
                    Assert.Contains("/Identity/Account/Login", r1.Headers.Location?.ToString());

                    var r2 = await anon.GetAsync("/Peluqueros/MiPerfil");
                    Assert.Equal(HttpStatusCode.Redirect, r2.StatusCode);
                    Assert.Contains("/Identity/Account/Login", r2.Headers.Location?.ToString());
                }

                using (var cliClient = CrearCliente(address))
                {
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(cliClient, "cli.p05@hairapp.local", "HairAppTest#2026")).StatusCode);
                    var rPel = await cliClient.GetAsync("/Peluqueros");
                    Assert.Equal(HttpStatusCode.Redirect, rPel.StatusCode);
                    Assert.Contains("AccessDenied", rPel.Headers.Location?.ToString());
                }

                // 2. Administrador crea dos peluqueros por HTTP con agenda y servicios
                int idPel1;
                int idPel2;
                var hoyStr = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var finStr = DateOnly.FromDateTime(DateTime.Today.AddMonths(3)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                using (var admClient = CrearCliente(address))
                {
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(admClient, "adm.p05@hairapp.local", "HairAppTest#2026")).StatusCode);

                    async Task CrearPeluqueroHttpAsync(string nombre, string dni, string tel, string email)
                    {
                        var createGet = await admClient.GetAsync("/Peluqueros/Create");
                        Assert.Equal(HttpStatusCode.OK, createGet.StatusCode);
                        var token = ExtraerToken(await createGet.Content.ReadAsStringAsync());

                        var post = await admClient.PostAsync("/Peluqueros/Create", new FormUrlEncodedContent(new List<KeyValuePair<string, string>>
                        {
                            new("__RequestVerificationToken", token),
                            new("Nombre", nombre),
                            new("Apellido", "HttpTest"),
                            new("Dni", dni),
                            new("Telefono", tel),
                            new("Email", email),
                            new("Password", "HairAppPel#2026"),
                            new("ConfirmPassword", "HairAppPel#2026"),
                            new("Estado", EstadosRegistro.Activo),
                            new("FechaContratacion", hoyStr),
                            new("Comision", "30"),
                            new("Especialidad", "General"),
                            new("ServiciosIds", srvId1.ToString()),
                            new("AgendaFechaDesde", hoyStr),
                            new("AgendaFechaHasta", finStr),
                            new("AgendaEstado", EstadosRegistro.Activo),
                            new("Horarios[0].IdHorarioDetalle", "0"),
                            new("Horarios[0].DiaSemana", "1"),
                            new("Horarios[0].TipoTurno", TiposTurnoHorario.Maniana),
                            new("Horarios[0].HoraInicio", "08:00"),
                            new("Horarios[0].HoraFin", "12:00")
                        }));
                        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
                    }

                    await CrearPeluqueroHttpAsync("Marcos", "35000001", "1190000001", "marcos.p05@hairapp.local");
                    await CrearPeluqueroHttpAsync("Elena", "35000002", "1190000002", "elena.p05@hairapp.local");

                    using var verifyScope = app.Services.CreateScope();
                    var vCtx = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    idPel1 = (await vCtx.Peluqueros.AsNoTracking().FirstAsync(p => p.Usuario!.Email == "marcos.p05@hairapp.local")).Id;
                    idPel2 = (await vCtx.Peluqueros.AsNoTracking().FirstAsync(p => p.Usuario!.Email == "elena.p05@hairapp.local")).Id;

                    Assert.Equal(HttpStatusCode.OK, (await admClient.GetAsync($"/Peluqueros/Details/{idPel1}")).StatusCode);
                    Assert.Equal(HttpStatusCode.OK, (await admClient.GetAsync($"/Peluqueros/Edit/{idPel1}")).StatusCode);
                }

                // 3. Login como Peluquero1 -> MiPerfil -> bloqueo a rutas admin/otros perfiles -> rechazo overposting -> Logout
                using (var pelClient = CrearCliente(address))
                {
                    var loginPel = await LoginAsync(pelClient, "marcos.p05@hairapp.local", "HairAppPel#2026");
                    Assert.Equal(HttpStatusCode.Redirect, loginPel.StatusCode);
                    Assert.Equal("/Peluqueros/MiPerfil", loginPel.Headers.Location?.ToString());

                    var perfilGet = await pelClient.GetAsync("/Peluqueros/MiPerfil");
                    Assert.Equal(HttpStatusCode.OK, perfilGet.StatusCode);
                    var perfilHtml = await perfilGet.Content.ReadAsStringAsync();
                    Assert.Contains("Corte Http P05", perfilHtml);

                    // Acceso denegado a panel administrativo y perfil de otro peluquero
                    Assert.Contains("AccessDenied", (await pelClient.GetAsync("/Peluqueros")).Headers.Location?.ToString());
                    Assert.Contains("AccessDenied", (await pelClient.GetAsync($"/Peluqueros/Details/{idPel2}")).Headers.Location?.ToString());
                    Assert.Contains("AccessDenied", (await pelClient.GetAsync($"/Peluqueros/Edit/{idPel2}")).Headers.Location?.ToString());

                    // Intento de mass assignment al editar perfil propio (inyectando Comision=99, IdRol=1, Estado=Inactivo, Id=idPel2)
                    var tokenPerfil = ExtraerToken(perfilHtml);
                    var editPerfilPost = await pelClient.PostAsync("/Peluqueros/EditarMiPerfil", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenPerfil,
                        ["Id"] = idPel2.ToString(),
                        ["IdPeluquero"] = idPel2.ToString(),
                        ["Nombre"] = "Marcos Actualizado",
                        ["Apellido"] = "HttpTest",
                        ["Telefono"] = "1190009999",
                        ["Email"] = "marcos.nuevo.p05@hairapp.local",
                        ["Comision"] = "99.00",
                        ["IdRol"] = "1",
                        ["Estado"] = EstadosRegistro.Inactivo
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, editPerfilPost.StatusCode);

                    using (var checkScope = app.Services.CreateScope())
                    {
                        var cCtx = checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                        var p1Db = await cCtx.Peluqueros.AsNoTracking().Include(p => p.Usuario).ThenInclude(u => u!.Rol).FirstAsync(p => p.Id == idPel1);
                        var p2Db = await cCtx.Peluqueros.AsNoTracking().Include(p => p.Usuario).FirstAsync(p => p.Id == idPel2);

                        Assert.Equal("Marcos Actualizado", p1Db.Usuario!.Nombre);
                        Assert.Equal("marcos.nuevo.p05@hairapp.local", p1Db.Usuario.Email);
                        Assert.Equal(30m, p1Db.Comision);
                        Assert.Equal(NombresRol.Peluquero, p1Db.Usuario.Rol!.Name);
                        Assert.Equal(EstadosRegistro.Activo, p1Db.Usuario.Estado);
                        Assert.Equal("Elena", p2Db.Usuario!.Nombre); // perfil ajeno intacto
                    }

                    // Cerrar sesión peluquero
                    var logoutPost = await pelClient.PostAsync("/Identity/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenPerfil
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, logoutPost.StatusCode);
                }

                // 4. Administrador da de baja a Peluquero1 -> peluquero inactivo NO puede iniciar sesión -> Restablecer -> login ok
                using (var admClient2 = CrearCliente(address))
                {
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(admClient2, "adm.p05@hairapp.local", "HairAppTest#2026")).StatusCode);
                    var idxGet = await admClient2.GetAsync("/Peluqueros");
                    var tokenAdm = ExtraerToken(await idxGet.Content.ReadAsStringAsync());

                    var bajaPost = await admClient2.PostAsync("/Peluqueros/DarDeBaja", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenAdm,
                        ["id"] = idPel1.ToString()
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, bajaPost.StatusCode);
                }

                using (var pelInactClient = CrearCliente(address))
                {
                    var loginInact = await LoginAsync(pelInactClient, "marcos.nuevo.p05@hairapp.local", "HairAppPel#2026");
                    Assert.Equal(HttpStatusCode.OK, loginInact.StatusCode);
                    var body = await loginInact.Content.ReadAsStringAsync();
                    Assert.Contains("Su cuenta se encuentra inactiva", body);
                }

                using (var admClient3 = CrearCliente(address))
                {
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(admClient3, "adm.p05@hairapp.local", "HairAppTest#2026")).StatusCode);
                    var idxInact = await admClient3.GetAsync("/Peluqueros?estado=Inactivo");
                    var tokenAdm3 = ExtraerToken(await idxInact.Content.ReadAsStringAsync());

                    var restPost = await admClient3.PostAsync("/Peluqueros/Restablecer", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenAdm3,
                        ["id"] = idPel1.ToString()
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, restPost.StatusCode);
                }

                using (var pelReacClient = CrearCliente(address))
                {
                    var loginReac = await LoginAsync(pelReacClient, "marcos.nuevo.p05@hairapp.local", "HairAppPel#2026");
                    Assert.Equal(HttpStatusCode.Redirect, loginReac.StatusCode);
                    Assert.Equal("/Peluqueros/MiPerfil", loginReac.Headers.Location?.ToString());
                }

                using (var audScope = app.Services.CreateScope())
                {
                    var aCtx = audScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    var tipos = await aCtx.Auditorias.AsNoTracking()
                        .Where(a => a.EntidadAfectada == "Peluquero")
                        .Select(a => a.TipoAccion)
                        .ToListAsync();
                    Assert.Contains("InicioSesion", tipos);
                    Assert.Contains("CierreSesion", tipos);
                    Assert.Contains("ModificacionPerfil", tipos);
                    Assert.Contains("Baja", tipos);
                    Assert.Contains("Restablecimiento", tipos);
                }
            }
            finally
            {
                await app.StopAsync();
            }
        }
    }
}
