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
    public class ResenaDatabaseFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_ag_resenas;Username=postgres;Password=postgres;Include Error Detail=true";

        public int AdminUserId { get; private set; }
        public int PeluqueroId { get; private set; }
        public int ServicioId { get; private set; }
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
                services.Configure<AutogestionClientesOptions>(o =>
                {
                    o.DiasParaResenarTurno = 30;
                    o.LongitudMaximaComentarioResena = 500;
                });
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
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var cuentaSvc = scope.ServiceProvider.GetRequiredService<AutogestionCuentaService>();

            var rolAdmin = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");
            await rolSvc.ObtenerOCrearAsync(NombresRol.Peluquero, "Peluquero");
            await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente");

            var admin = new Usuario
            {
                Nombre = "Admin",
                Apellido = "ResenaTest",
                UserName = "admin.resena@hairapp.local",
                Email = "admin.resena@hairapp.local",
                EmailConfirmed = true,
                Estado = EstadosRegistro.Activo,
                IdRol = rolAdmin.Id
            };
            Assert.True((await userMgr.CreateAsync(admin, "HairAppTest#2026")).Succeeded);
            AdminUserId = admin.Id;

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            var srv = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte Reseña", Descripcion = "Corte", Precio = 9000m, Duracion = 30 },
                null,
                null,
                AdminUserId)).Data!;
            ServicioId = srv.Id_servicio;

            var pel = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Sofia",
                Apellido = "PelResena",
                Dni = "35111888",
                Telefono = "3515111888",
                Email = "sofia.pel.resena@hairapp.local",
                Password = "HairAppPel#2026",
                ConfirmPassword = "HairAppPel#2026",
                Estado = EstadosRegistro.Activo,
                Comision = 50m,
                FechaContratacion = hoy,
                ServiciosIds = new() { srv.Id_servicio },
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddMonths(1),
                AgendaEstado = EstadosRegistro.Activo,
                Horarios = DiasSemanaIso.Todos.Select(d => new HorarioSemanalInputDto
                {
                    DiaSemana = d,
                    TipoTurno = TiposTurnoHorario.JornadaCompleta,
                    HoraInicio = new TimeOnly(9, 0),
                    HoraFin = new TimeOnly(18, 0)
                }).ToList()
            }, AdminUserId);
            Assert.True(pel.Succeeded, pel.Message);
            PeluqueroId = pel.Data!.Id;

            var c1 = await cuentaSvc.RegistrarClienteWebAsync(new RegistroClienteDto
            {
                Nombre = "Abril",
                Apellido = "ResenaUno",
                Dni = "41100111",
                Telefono = "3515100111",
                Email = "abril.resena@hairapp.local",
                FechaNacimiento = new DateOnly(1998, 7, 4),
                Password = "HairAppCli#2026",
                ConfirmPassword = "HairAppCli#2026"
            }, null);
            Assert.True(c1.Succeeded);
            UsuarioCliente1Id = c1.IdUsuario!.Value;
            Cliente1Id = c1.IdCliente!.Value;

            var c2 = await cuentaSvc.RegistrarClienteWebAsync(new RegistroClienteDto
            {
                Nombre = "Bruno",
                Apellido = "ResenaDos",
                Dni = "41200222",
                Telefono = "3515200222",
                Email = "bruno.resena@hairapp.local",
                FechaNacimiento = new DateOnly(1994, 11, 20),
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

    public class ResenaIntegrationTests : IClassFixture<ResenaDatabaseFixture>
    {
        private readonly ResenaDatabaseFixture _fixture;

        public ResenaIntegrationTests(ResenaDatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        private async Task<int> CrearTurnoConEstadoYAuditoriaAsync(
            int idCliente,
            string estado,
            bool registrarAuditoriaFinalizacion = true,
            DateTime? fechaAuditoriaUtc = null)
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            var turno = new Turno
            {
                IdCliente = idCliente,
                Fecha = hoy.AddDays(-1),
                Hora_Inicio = new TimeOnly(10, 0),
                Hora_Fin = new TimeOnly(10, 30),
                Estado = estado
            };
            ctx.Turnos.Add(turno);
            await ctx.SaveChangesAsync();

            ctx.TurnoDetalles.Add(new TurnoDetalles
            {
                Id_Turno = turno.Id_Turno,
                Id_Servicio = _fixture.ServicioId,
                Id_Peluquero = _fixture.PeluqueroId
            });

            if (registrarAuditoriaFinalizacion)
            {
                ctx.Auditorias.Add(new Auditoria
                {
                    IdUsuario = _fixture.AdminUserId,
                    FechaHora = fechaAuditoriaUtc ?? DateTime.UtcNow,
                    TipoAccion = "Finalizacion",
                    EntidadAfectada = "Turno",
                    Resultado = ResultadosAuditoria.Exito,
                    Descripcion = $"Finalización de turno #{turno.Id_Turno} para cliente #{idCliente}."
                });
            }

            await ctx.SaveChangesAsync();
            return turno.Id_Turno;
        }

        [Fact]
        public async Task Prueba01_ValidacionesPlazoPropiedadYUnicidadConcurrenciaResena()
        {
            var idConcluidoProp = await CrearTurnoConEstadoYAuditoriaAsync(_fixture.Cliente1Id, EstadosTurno.Concluido);
            var idReservado = await CrearTurnoConEstadoYAuditoriaAsync(_fixture.Cliente1Id, EstadosTurno.Reservado, registrarAuditoriaFinalizacion: false);
            var idCancelado = await CrearTurnoConEstadoYAuditoriaAsync(_fixture.Cliente1Id, EstadosTurno.Cancelado, registrarAuditoriaFinalizacion: false);
            var idConcluidoVencido = await CrearTurnoConEstadoYAuditoriaAsync(
                _fixture.Cliente1Id,
                EstadosTurno.ConcluidoConTardanza,
                registrarAuditoriaFinalizacion: true,
                fechaAuditoriaUtc: DateTime.UtcNow.AddDays(-40));
            var idConcluidoOtroCli = await CrearTurnoConEstadoYAuditoriaAsync(_fixture.Cliente2Id, EstadosTurno.Concluido);

            using (var scope = _fixture.CreateScope())
            {
                var resenaSvc = scope.ServiceProvider.GetRequiredService<ResenaService>();

                // Rechazar calificación fuera de rango 1..5
                var badCal = await resenaSvc.CrearResenaAsync(
                    new CrearResenaDto { IdTurno = idConcluidoProp, Calificacion = 6, Comentario = "Excelente" },
                    _fixture.UsuarioCliente1Id,
                    _fixture.Cliente1Id);
                Assert.False(badCal.Succeeded);

                // Rechazar comentario > 500 caracteres
                var badLen = await resenaSvc.CrearResenaAsync(
                    new CrearResenaDto { IdTurno = idConcluidoProp, Calificacion = 5, Comentario = new string('x', 501) },
                    _fixture.UsuarioCliente1Id,
                    _fixture.Cliente1Id);
                Assert.False(badLen.Succeeded);

                // Rechazar turno no finalizado / cancelado
                Assert.False((await resenaSvc.CrearResenaAsync(
                    new CrearResenaDto { IdTurno = idReservado, Calificacion = 5 },
                    _fixture.UsuarioCliente1Id,
                    _fixture.Cliente1Id)).Succeeded);

                Assert.False((await resenaSvc.CrearResenaAsync(
                    new CrearResenaDto { IdTurno = idCancelado, Calificacion = 4 },
                    _fixture.UsuarioCliente1Id,
                    _fixture.Cliente1Id)).Succeeded);

                // Rechazar turno concluido fuera de plazo (30 días)
                var vencido = await resenaSvc.CrearResenaAsync(
                    new CrearResenaDto { IdTurno = idConcluidoVencido, Calificacion = 5 },
                    _fixture.UsuarioCliente1Id,
                    _fixture.Cliente1Id);
                Assert.False(vencido.Succeeded);
                Assert.Contains("plazo", vencido.Message, StringComparison.OrdinalIgnoreCase);

                // Rechazar turno ajeno (IDOR)
                var ajeno = await resenaSvc.CrearResenaAsync(
                    new CrearResenaDto { IdTurno = idConcluidoOtroCli, Calificacion = 1, Comentario = "Ajeno" },
                    _fixture.UsuarioCliente1Id,
                    _fixture.Cliente1Id);
                Assert.False(ajeno.Succeeded);
            }

            // Concurrencia: dos envíos simultáneos para el mismo turno concluido -> solo 1 persiste
            var t1 = Task.Run(async () =>
            {
                using var s = _fixture.CreateScope();
                return await s.ServiceProvider.GetRequiredService<ResenaService>().CrearResenaAsync(
                    new CrearResenaDto { IdTurno = idConcluidoProp, Calificacion = 5, Comentario = "  Muy   buena atención  " },
                    _fixture.UsuarioCliente1Id,
                    _fixture.Cliente1Id);
            });
            var t2 = Task.Run(async () =>
            {
                using var s = _fixture.CreateScope();
                return await s.ServiceProvider.GetRequiredService<ResenaService>().CrearResenaAsync(
                    new CrearResenaDto { IdTurno = idConcluidoProp, Calificacion = 4, Comentario = "Duplicado" },
                    _fixture.UsuarioCliente1Id,
                    _fixture.Cliente1Id);
            });

            var results = await Task.WhenAll(t1, t2);
            Assert.Equal(1, results.Count(r => r.Succeeded));
            Assert.Equal(1, results.Count(r => !r.Succeeded));

            using (var scopeVerif = _fixture.CreateScope())
            {
                var ctx = scopeVerif.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var resenas = await ctx.Reseñas.Where(r => r.IdTurno == idConcluidoProp).ToListAsync();
                Assert.Single(resenas);
                Assert.True(await ctx.Auditorias.AnyAsync(a =>
                    a.TipoAccion == AccionesAuditoriaCuenta.AltaResena &&
                    a.EntidadAfectada == "Reseña" &&
                    a.Resultado == ResultadosAuditoria.Exito));
            }
        }
    }
}
