using System.Text.RegularExpressions;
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
    public class FakeEmailCuentaTest : IEmailDeliveryService
    {
        public bool ConfigurarSmtp { get; set; } = true;
        public List<(string Destino, string Asunto, string Html)> Enviados { get; } = new();

        public bool EstaConfigurado => ConfigurarSmtp;

        public Task<EmailSendResult> EnviarAsync(string emailDestino, string asunto, string cuerpoHtml)
        {
            if (!ConfigurarSmtp)
                return Task.FromResult(new EmailSendResult(false, false, "SMTP no configurado"));

            Enviados.Add((emailDestino, asunto, cuerpoHtml));
            return Task.FromResult(new EmailSendResult(true, true));
        }
    }

    public class AutogestionCuentaFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_ag_cuenta;Username=postgres;Password=postgres;Include Error Detail=true";

        public int AdminUserId { get; private set; }
        public FakeEmailCuentaTest Mailer { get; } = new();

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
                    o.DiasRestablecimientoCuenta = 30;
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
                services.AddSingleton<IEmailDeliveryService>(Mailer);
                services.AddScoped<RolService>();
                services.AddScoped<PermisoService>();
                services.AddScoped<AuditoriaService>();
                services.AddScoped<CuentaClienteAuditoriaService>();
                services.AddScoped<ClienteService>();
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
            var rolAdmin = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");
            await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente");

            var admin = new Usuario
            {
                Nombre = "Admin",
                Apellido = "CuentaTest",
                UserName = "admin.ag.cuenta@hairapp.local",
                Email = "admin.ag.cuenta@hairapp.local",
                EmailConfirmed = true,
                Estado = EstadosRegistro.Activo,
                IdRol = rolAdmin.Id
            };
            var res = await userMgr.CreateAsync(admin, "HairAppTest#2026");
            Assert.True(res.Succeeded, string.Join("; ", res.Errors.Select(e => e.Description)));
            AdminUserId = admin.Id;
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

    public class AutogestionCuentaIntegrationTests : IClassFixture<AutogestionCuentaFixture>
    {
        private readonly AutogestionCuentaFixture _fixture;

        public AutogestionCuentaIntegrationTests(AutogestionCuentaFixture fixture)
        {
            _fixture = fixture;
        }

        private static (int UserId, string Code) ExtraerUserIdYCode(string html)
        {
            var mUid = Regex.Match(html, @"userId=(\d+)");
            var mCode = Regex.Match(html, @"code=([^'""&<\s]+)");
            Assert.True(mUid.Success);
            Assert.True(mCode.Success);
            return (int.Parse(mUid.Groups[1].Value), Uri.UnescapeDataString(mCode.Groups[1].Value));
        }

        private static string ExtraerResetCode(string html)
        {
            var mCode = Regex.Match(html, @"code=([^'""&<\s]+)");
            Assert.True(mCode.Success);
            return Uri.UnescapeDataString(mCode.Groups[1].Value);
        }

        [Fact]
        public async Task Prueba01_RegistroPublicoConfirmacionRecuperacionYSinAutoLogin()
        {
            using var scope = _fixture.CreateScope();
            var cuentaSvc = scope.ServiceProvider.GetRequiredService<AutogestionCuentaService>();
            var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            _fixture.Mailer.ConfigurarSmtp = true;
            _fixture.Mailer.Enviados.Clear();

            var reg = await cuentaSvc.RegistrarClienteWebAsync(
                new RegistroClienteDto
                {
                    Nombre = "Camila",
                    Apellido = "Registro01",
                    Dni = "38111222",
                    Telefono = "3515111222",
                    Email = "camila.reg01@hairapp.local",
                    FechaNacimiento = new DateOnly(1996, 8, 10),
                    Password = "HairAppCli#2026",
                    ConfirmPassword = "HairAppCli#2026"
                },
                (uid, code) => $"https://localhost/Identity/Account/ConfirmEmail?userId={uid}&code={Uri.EscapeDataString(code)}");

            Assert.True(reg.Succeeded, reg.Message);
            Assert.True(reg.CorreoConfirmacionEnviado);
            Assert.NotNull(reg.IdUsuario);
            Assert.NotNull(reg.IdCliente);
            Assert.Single(_fixture.Mailer.Enviados);

            var usuarioDb = await userMgr.FindByIdAsync(reg.IdUsuario.Value.ToString());
            Assert.NotNull(usuarioDb);
            Assert.False(usuarioDb!.EmailConfirmed);
            Assert.True(await userMgr.IsInRoleAsync(usuarioDb, NombresRol.Cliente));

            // Correo duplicado rechazado
            var dupEmail = await cuentaSvc.RegistrarClienteWebAsync(
                new RegistroClienteDto
                {
                    Nombre = "Otra",
                    Apellido = "Persona",
                    Dni = "38999777",
                    Telefono = "3515999777",
                    Email = "CAMILA.REG01@hairapp.local",
                    FechaNacimiento = new DateOnly(1995, 1, 1),
                    Password = "HairAppCli#2026",
                    ConfirmPassword = "HairAppCli#2026"
                },
                null);
            Assert.False(dupEmail.Succeeded);

            // DNI duplicado rechazado
            var dupDni = await cuentaSvc.RegistrarClienteWebAsync(
                new RegistroClienteDto
                {
                    Nombre = "Otra",
                    Apellido = "Persona",
                    Dni = "38.111.222",
                    Telefono = "3515999778",
                    Email = "otra.reg01@hairapp.local",
                    FechaNacimiento = new DateOnly(1995, 1, 1),
                    Password = "HairAppCli#2026",
                    ConfirmPassword = "HairAppCli#2026"
                },
                null);
            Assert.False(dupDni.Succeeded);

            // Confirmación de correo
            var (uidMail, codeMail) = ExtraerUserIdYCode(_fixture.Mailer.Enviados[0].Html);
            var confRes = await cuentaSvc.ConfirmarCorreoAsync(uidMail, codeMail);
            Assert.True(confRes.Succeeded, confRes.Message);

            await ctx.Entry(usuarioDb).ReloadAsync();
            Assert.True(usuarioDb.EmailConfirmed);

            // Recuperación y restablecimiento de contraseña + invalidación de token reutilizado
            _fixture.Mailer.Enviados.Clear();
            var recRes = await cuentaSvc.SolicitarRecuperacionContrasenaAsync(
                "camila.reg01@hairapp.local",
                code => $"https://localhost/Identity/Account/ResetPassword?code={Uri.EscapeDataString(code)}");
            Assert.True(recRes.Enviado);
            Assert.Single(_fixture.Mailer.Enviados);

            var resetCode = ExtraerResetCode(_fixture.Mailer.Enviados[0].Html);
            var resetOk = await cuentaSvc.RestablecerContrasenaPorTokenAsync("camila.reg01@hairapp.local", resetCode, "NuevaPass#2026");
            Assert.True(resetOk.Succeeded, resetOk.Message);

            var resetReuse = await cuentaSvc.RestablecerContrasenaPorTokenAsync("camila.reg01@hairapp.local", resetCode, "OtraPass#2026");
            Assert.False(resetReuse.Succeeded);

            var uUpdated = await userMgr.FindByIdAsync(usuarioDb.Id.ToString());
            Assert.True(await userMgr.CheckPasswordAsync(uUpdated!, "NuevaPass#2026"));

            // Auditoría JSON AltaClienteUsuario creada
            Assert.True(await ctx.Auditorias.AnyAsync(a =>
                a.TipoAccion == AccionesAuditoriaCuenta.AltaClienteUsuario &&
                a.Resultado == ResultadosAuditoria.Exito));
        }

        [Fact]
        public async Task Prueba02_BajaVoluntariaRestablecimientoEnPlazoVsVencidoYBajaAdministrativa()
        {
            using var scope = _fixture.CreateScope();
            var cuentaSvc = scope.ServiceProvider.GetRequiredService<AutogestionCuentaService>();
            var cuentaAud = scope.ServiceProvider.GetRequiredService<CuentaClienteAuditoriaService>();
            var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();

            var reg = await cuentaSvc.RegistrarClienteWebAsync(
                new RegistroClienteDto
                {
                    Nombre = "Luciano",
                    Apellido = "BajaTest",
                    Dni = "39444555",
                    Telefono = "3515444555",
                    Email = "luciano.baja02@hairapp.local",
                    FechaNacimiento = new DateOnly(1994, 3, 20),
                    Password = "HairAppCli#2026",
                    ConfirmPassword = "HairAppCli#2026"
                },
                null);
            Assert.True(reg.Succeeded, reg.Message);
            var uid = reg.IdUsuario!.Value;
            var cid = reg.IdCliente!.Value;

            var usuario = await userMgr.FindByIdAsync(uid.ToString());
            var tokenMail = await userMgr.GenerateEmailConfirmationTokenAsync(usuario!);
            await userMgr.ConfirmEmailAsync(usuario!, tokenMail);

            // Crear un turno activo para bloquear baja voluntaria
            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var tActivo = new Turno
            {
                IdCliente = cid,
                Fecha = hoy.AddDays(3),
                Hora_Inicio = new TimeOnly(11, 0),
                Hora_Fin = new TimeOnly(11, 30),
                Estado = EstadosTurno.Reservado
            };
            ctx.Turnos.Add(tActivo);
            await ctx.SaveChangesAsync();

            var bajaBloq = await cuentaSvc.DarDeBajaVoluntariaAsync(uid, "HairAppCli#2026", "Prueba");
            Assert.False(bajaBloq.Succeeded);
            Assert.Contains("turno", bajaBloq.Message, StringComparison.OrdinalIgnoreCase);

            // Cancelar el turno activo -> ahora debe permitir baja voluntaria
            tActivo.Estado = EstadosTurno.Cancelado;
            await ctx.SaveChangesAsync();

            var bajaOk = await cuentaSvc.DarDeBajaVoluntariaAsync(uid, "HairAppCli#2026", "Vacaciones");
            Assert.True(bajaOk.Succeeded, bajaOk.Message);

            Assert.NotNull(usuario);
            await ctx.Entry(usuario).ReloadAsync();
            Assert.Equal(EstadosRegistro.Inactivo, usuario.Estado);

            // Elegible dentro del plazo -> Token y restablecimiento exitoso
            var eligOk = await cuentaAud.EvaluarElegibilidadRestablecimientoAsync(uid, cid);
            Assert.True(eligOk.Elegible);

            // Fuera del plazo de 30 días -> rechazado
            var eligVencida = await cuentaAud.EvaluarElegibilidadRestablecimientoAsync(uid, cid, DateTime.UtcNow.AddDays(40));
            Assert.False(eligVencida.Elegible);

            var tokenRest = cuentaSvc.GenerarTokenRestablecimiento(uid, usuario.SecurityStamp ?? string.Empty);
            var restOk = await cuentaSvc.EjecutarRestablecimientoVoluntarioAsync(tokenRest);
            Assert.True(restOk.Succeeded, restOk.Message);

            await ctx.Entry(usuario).ReloadAsync();
            Assert.Equal(EstadosRegistro.Activo, usuario.Estado);

            // Baja administrativa posterior NO permite auto-restablecimiento
            var adminBaja = await cliSvc.DarDeBajaAdministrativoAsync(cid, _fixture.AdminUserId);
            Assert.True(adminBaja.Succeeded, adminBaja.Message);

            var eligAdmin = await cuentaAud.EvaluarElegibilidadRestablecimientoAsync(uid, cid);
            Assert.False(eligAdmin.Elegible);
            Assert.Contains("administrador", eligAdmin.MotivoRechazo ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Prueba03_VincularCuentaWebAClientePresencialPreservaHistorial()
        {
            using var scope = _fixture.CreateScope();
            var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();

            var presRes = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Valentina",
                Apellido = "Presencial",
                Dni = "37888999",
                Telefono = "3515888999",
                FechaNacimiento = new DateOnly(1992, 5, 14)
            }, _fixture.AdminUserId);
            Assert.True(presRes.Succeeded, presRes.Message);
            var cid = presRes.Data!.Id;
            var uid = presRes.Data.IdUsuario;

            var linkRes = await cliSvc.VincularCuentaWebAClientePresencialAsync(
                cid,
                "valentina.vinculada@hairapp.local",
                "HairAppVin#2026",
                _fixture.AdminUserId,
                marcarCorreoConfirmado: true);

            Assert.True(linkRes.Succeeded, linkRes.Message);

            var uVinculado = await userMgr.FindByIdAsync(uid.ToString());
            Assert.NotNull(uVinculado);
            Assert.Equal("valentina.vinculada@hairapp.local", uVinculado!.Email);
            Assert.True(uVinculado.EmailConfirmed);
            Assert.True(await userMgr.CheckPasswordAsync(uVinculado, "HairAppVin#2026"));
            Assert.True(await userMgr.IsInRoleAsync(uVinculado, NombresRol.Cliente));

            // No debe duplicar entidad Cliente
            Assert.Equal(1, await ctx.Clientes.CountAsync(c => c.Id == cid));
            Assert.True(await ctx.Auditorias.AnyAsync(a =>
                a.TipoAccion == AccionesAuditoriaCuenta.VinculacionClientePresencial &&
                a.Resultado == ResultadosAuditoria.Exito));
        }
    }
}
