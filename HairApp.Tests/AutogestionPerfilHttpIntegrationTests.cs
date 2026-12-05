using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using HairApp.Controllers;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.Options;
using HairApp.Models.ViewModels;
using HairApp.Security;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HairApp.Tests
{
    public class AutogestionHttpDatabaseFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_ag_http;Username=postgres;Password=postgres;Include Error Detail=true";

        public int AdminUserId { get; private set; }
        public int PeluqueroId { get; private set; }
        public int ServicioId { get; private set; }
        public int Cliente1Id { get; private set; }
        public int UsuarioCliente1Id { get; private set; }
        public int Cliente2Id { get; private set; }
        public int UsuarioCliente2Id { get; private set; }
        public int PromoGeneralId { get; private set; }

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
            var promoSvc = scope.ServiceProvider.GetRequiredService<PromocionService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var cuentaSvc = scope.ServiceProvider.GetRequiredService<AutogestionCuentaService>();

            var rolAdmin = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");
            await rolSvc.ObtenerOCrearAsync(NombresRol.Peluquero, "Peluquero");
            var rolCli = await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente");

            var admin = new Usuario
            {
                Nombre = "Admin",
                Apellido = "HttpPortal",
                UserName = "admin.ag.http@hairapp.local",
                Email = "admin.ag.http@hairapp.local",
                EmailConfirmed = true,
                Estado = EstadosRegistro.Activo,
                IdRol = rolAdmin.Id
            };
            Assert.True((await userMgr.CreateAsync(admin, "HairAppTest#2026")).Succeeded);
            AdminUserId = admin.Id;

            // Usuario inconsistente con rol Cliente pero SIN fila Cliente (debe ser rechazado por PolicyAutogestionCliente)
            var incompleto = new Usuario
            {
                Nombre = "Incompleto",
                Apellido = "SinPerfil",
                UserName = "incompleto.ag.http@hairapp.local",
                Email = "incompleto.ag.http@hairapp.local",
                EmailConfirmed = true,
                Estado = EstadosRegistro.Activo,
                IdRol = rolCli.Id
            };
            Assert.True((await userMgr.CreateAsync(incompleto, "HairAppTest#2026")).Succeeded);

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            var srv = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte Portal HTTP", Descripcion = "Corte", Precio = 12000m, Duracion = 30 },
                null,
                null,
                AdminUserId)).Data!;
            ServicioId = srv.Id_servicio;

            var promo = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo HTTP 10%",
                Descripcion = "Descuento portal",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 10m,
                FechaInicio = hoy.AddDays(-1),
                FechaFin = hoy.AddDays(30),
                ServiciosIds = new() { srv.Id_servicio }
            }, AdminUserId)).Data!;
            PromoGeneralId = promo.Id_Promocion;

            var pel = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Julian",
                Apellido = "HttpPel",
                Dni = "34555666",
                Telefono = "3515555666",
                Email = "julian.pel.http@hairapp.local",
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
                Nombre = "Elena",
                Apellido = "PortalUno",
                Dni = "42100100",
                Telefono = "3515100100",
                Email = "elena.ag.http@hairapp.local",
                FechaNacimiento = new DateOnly(1995, 4, 15),
                Password = "HairAppCli#2026",
                ConfirmPassword = "HairAppCli#2026"
            }, null);
            Assert.True(c1.Succeeded);
            UsuarioCliente1Id = c1.IdUsuario!.Value;
            Cliente1Id = c1.IdCliente!.Value;

            var c2 = await cuentaSvc.RegistrarClienteWebAsync(new RegistroClienteDto
            {
                Nombre = "Tomas",
                Apellido = "PortalDos",
                Dni = "42200200",
                Telefono = "3515200200",
                Email = "tomas.ag.http@hairapp.local",
                FechaNacimiento = new DateOnly(1993, 9, 25),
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

    public class AutogestionPerfilHttpIntegrationTests : IClassFixture<AutogestionHttpDatabaseFixture>
    {
        private readonly AutogestionHttpDatabaseFixture _fixture;

        public AutogestionPerfilHttpIntegrationTests(AutogestionHttpDatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        private sealed class FakeHttpEmailService : IEmailDeliveryService, IEmailSender
        {
            public List<(string To, string Subject, string Html)> Enviados { get; } = new();
            public bool EstaConfigurado => true;

            public Task<EmailSendResult> EnviarAsync(string emailDestino, string asunto, string cuerpoHtml)
            {
                Enviados.Add((emailDestino, asunto, cuerpoHtml));
                return Task.FromResult(new EmailSendResult(true, true));
            }

            public Task SendEmailAsync(string email, string subject, string htmlMessage)
            {
                Enviados.Add((email, subject, htmlMessage));
                return Task.CompletedTask;
            }
        }

        private static string LocateHairAppDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "HairApp", "HairApp.csproj")))
                    return Path.Combine(dir.FullName, "HairApp");
                dir = dir.Parent;
            }
            throw new InvalidOperationException("No se encontró el directorio HairApp.");
        }

        private static string ExtraerToken(string html)
        {
            var m = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
            if (!m.Success)
                m = Regex.Match(html, @"value=""([^""]+)""[^>]*name=""__RequestVerificationToken""");
            Assert.True(m.Success, "Falta __RequestVerificationToken en HTML.");
            return m.Groups[1].Value;
        }

        private static HttpClient CrearCliente(string baseAddress) =>
            new(new HttpClientHandler
            {
                UseCookies = true,
                CookieContainer = new CookieContainer(),
                AllowAutoRedirect = false
            })
            {
                BaseAddress = new Uri(baseAddress)
            };

        private static async Task<HttpResponseMessage> LoginAsync(HttpClient c, string email, string pass)
        {
            var g = await c.GetAsync("/Identity/Account/Login");
            Assert.Equal(HttpStatusCode.OK, g.StatusCode);
            var tk = ExtraerToken(await g.Content.ReadAsStringAsync());
            return await c.PostAsync("/Identity/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = pass,
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = tk
            }));
        }

        [Fact]
        public async Task Prueba01_FlujosCompletosPortalClienteAutorizacionIdorReservaPerfilYBaja()
        {
            var hairAppDir = LocateHairAppDir();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = hairAppDir,
                ApplicationName = typeof(AutogestionController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            var fakeMailer = new FakeHttpEmailService();

            builder.Services.Configure<AutogestionClientesOptions>(_ => { });
            builder.Services.AddDataProtection();
            builder.Services.AddDbContext<ApplicationDbContext>(opt =>
                opt.UseNpgsql(AutogestionHttpDatabaseFixture.TestConnectionString));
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
                o.AddPolicy(PoliticasAutogestion.PolicyAutogestionCliente, policy =>
                    policy.Requirements.Add(new AutogestionClienteRequirement()));
                o.AddPolicy(PoliticasTurnos.PolicyGestionTurnos, policy =>
                    policy.Requirements.Add(new GestionTurnosRequirement()));
            });
            builder.Services.AddScoped<IAuthorizationHandler, AutogestionClienteHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, GestionTurnosHandler>();
            builder.Services.AddSingleton<IEmailDeliveryService>(fakeMailer);
            builder.Services.AddSingleton<IEmailSender>(fakeMailer);
            builder.Services.AddScoped<RolService>();
            builder.Services.AddScoped<PermisoService>();
            builder.Services.AddScoped<AuditoriaService>();
            builder.Services.AddScoped<CuentaClienteAuditoriaService>();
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
            builder.Services.AddScoped<ResenaService>();
            builder.Services.AddScoped<AutogestionCuentaService>();
            builder.Services.AddScoped<AutogestionClienteService>();
            builder.Services.AddScoped<LandingService>();
            builder.Services.AddControllersWithViews()
                .AddApplicationPart(typeof(AutogestionController).Assembly);
            builder.Services.AddRazorPages();

            await using var app = builder.Build();
            app.UseStaticFiles();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllerRoute("default", "{controller=Landing}/{action=Index}/{id?}");
            app.MapRazorPages();

            await app.StartAsync();
            try
            {
                var addr = app.Services.GetRequiredService<IServer>().Features
                    .Get<IServerAddressesFeature>()!.Addresses.First();

                // 1. Anónimo, Admin, Peluquero e Incompleto no pueden entrar a /Autogestion
                using (var anon = CrearCliente(addr))
                {
                    var rAnon = await anon.GetAsync("/Autogestion");
                    Assert.Equal(HttpStatusCode.Redirect, rAnon.StatusCode);
                    Assert.Contains("/Identity/Account/Login", rAnon.Headers.Location?.ToString());
                }

                foreach (var (email, pass) in new[]
                {
                    ("admin.ag.http@hairapp.local", "HairAppTest#2026"),
                    ("julian.pel.http@hairapp.local", "HairAppPel#2026"),
                    ("incompleto.ag.http@hairapp.local", "HairAppTest#2026")
                })
                {
                    using var c = CrearCliente(addr);
                    var lg = await LoginAsync(c, email, pass);
                    Assert.Equal(HttpStatusCode.Redirect, lg.StatusCode);
                    var r = await c.GetAsync("/Autogestion");
                    Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
                    Assert.Contains("AccessDenied", r.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
                }

                // 2. Cliente 1 autenticado navega portal, reserva, modifica, cancela, edita perfil y se da de baja
                int idTurnoCreado;
                using (var c1 = CrearCliente(addr))
                {
                    var lg1 = await LoginAsync(c1, "elena.ag.http@hairapp.local", "HairAppCli#2026");
                    Assert.Equal(HttpStatusCode.Redirect, lg1.StatusCode);
                    Assert.Equal("/Autogestion", lg1.Headers.Location?.ToString());

                    foreach (var ruta in new[]
                    {
                        "/Autogestion",
                        "/Autogestion/MiPerfil",
                        "/Autogestion/EditarPerfil",
                        "/Autogestion/ReservarTurno",
                        "/Autogestion/MisTurnos",
                        "/Autogestion/Calendario",
                        "/Autogestion/Historial",
                        "/Autogestion/MisPromociones",
                        "/Autogestion/MisResenas",
                        "/Autogestion/ConfiguracionCuenta"
                    })
                    {
                        var page = await c1.GetAsync(ruta);
                        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
                    }

                    // Editar perfil vía HTTP POST
                    var editGet = await c1.GetAsync("/Autogestion/EditarPerfil");
                    var tkEdit = ExtraerToken(await editGet.Content.ReadAsStringAsync());
                    var editPost = await c1.PostAsync("/Autogestion/EditarPerfil", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tkEdit,
                        ["Nombre"] = "Elena Editada",
                        ["Apellido"] = "PortalUno",
                        ["Telefono"] = "3519998877",
                        ["FechaNacimiento"] = "1995-04-15",
                        ["FotoPerfil"] = "https://example.com/elena.jpg"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, editPost.StatusCode);

                    // Reservar turno vía JSON SimularReserva + HTTP POST ReservarTurno
                    var resGet = await c1.GetAsync("/Autogestion/ReservarTurno");
                    var tkRes = ExtraerToken(await resGet.Content.ReadAsStringAsync());
                    var fechaReserva = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow)).AddDays(4);

                    var simMsg = new HttpRequestMessage(HttpMethod.Post, "/Autogestion/SimularReserva");
                    simMsg.Headers.Add("RequestVerificationToken", tkRes);
                    simMsg.Content = JsonContent.Create(new TurnoSimulacionRequestDto
                    {
                        Fecha = fechaReserva,
                        HoraInicio = new TimeOnly(11, 0),
                        IdPromocionSeleccionada = _fixture.PromoGeneralId,
                        Asignaciones = new() { new() { IdServicio = _fixture.ServicioId, IdPeluquero = _fixture.PeluqueroId } }
                    });
                    var simResp = await c1.SendAsync(simMsg);
                    Assert.Equal(HttpStatusCode.OK, simResp.StatusCode);

                    var postReserva = await c1.PostAsync("/Autogestion/ReservarTurno", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tkRes,
                        ["InputCrear.Fecha"] = fechaReserva.ToString("yyyy-MM-dd"),
                        ["InputCrear.HoraInicio"] = "11:00",
                        ["InputCrear.IdPromocionSeleccionada"] = _fixture.PromoGeneralId.ToString(),
                        ["InputCrear.Observacion"] = "Reserva HTTP",
                        ["InputCrear.Asignaciones[0].IdServicio"] = _fixture.ServicioId.ToString(),
                        ["InputCrear.Asignaciones[0].IdPeluquero"] = _fixture.PeluqueroId.ToString()
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, postReserva.StatusCode);
                    var locDetalle = postReserva.Headers.Location?.ToString() ?? string.Empty;
                    Assert.Contains("/Autogestion/DetalleTurno", locDetalle);
                    var mId = Regex.Match(locDetalle, @"(\d+)$");
                    Assert.True(mId.Success);
                    idTurnoCreado = int.Parse(mId.Groups[1].Value);

                    // Modificar turno vía HTTP POST
                    var modGet = await c1.GetAsync($"/Autogestion/ModificarTurno/{idTurnoCreado}");
                    Assert.Equal(HttpStatusCode.OK, modGet.StatusCode);
                    var tkMod = ExtraerToken(await modGet.Content.ReadAsStringAsync());
                    var postMod = await c1.PostAsync("/Autogestion/ModificarTurno", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tkMod,
                        ["InputEditar.IdTurno"] = idTurnoCreado.ToString(),
                        ["InputEditar.Fecha"] = fechaReserva.ToString("yyyy-MM-dd"),
                        ["InputEditar.HoraInicio"] = "12:00",
                        ["InputEditar.Asignaciones[0].IdServicio"] = _fixture.ServicioId.ToString(),
                        ["InputEditar.Asignaciones[0].IdPeluquero"] = _fixture.PeluqueroId.ToString()
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, postMod.StatusCode);

                    // Solicitar cambio de correo + confirmar link
                    var cfgGet = await c1.GetAsync("/Autogestion/ConfiguracionCuenta");
                    var tkCfg = ExtraerToken(await cfgGet.Content.ReadAsStringAsync());
                    fakeMailer.Enviados.Clear();
                    var postMail = await c1.PostAsync("/Autogestion/SolicitarCambioCorreo", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tkCfg,
                        ["CambioCorreo.NuevoEmail"] = "elena.nuevo.http@hairapp.local",
                        ["CambioCorreo.PasswordActual"] = "HairAppCli#2026"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, postMail.StatusCode);
                    Assert.Single(fakeMailer.Enviados);

                    var mMailLink = Regex.Match(fakeMailer.Enviados[0].Html, @"href='([^']+)'");
                    Assert.True(mMailLink.Success);
                    var uriMail = new Uri(WebUtility.HtmlDecode(mMailLink.Groups[1].Value));
                    var confMailResp = await c1.GetAsync(uriMail.PathAndQuery);
                    Assert.Equal(HttpStatusCode.OK, confMailResp.StatusCode);

                    // Cliente 2 (IDOR) intenta ver, modificar o cancelar turno de Cliente 1 -> bloqueado
                    using (var c2 = CrearCliente(addr))
                    {
                        await LoginAsync(c2, "tomas.ag.http@hairapp.local", "HairAppCli#2026");
                        var idorDet = await c2.GetAsync($"/Autogestion/DetalleTurno/{idTurnoCreado}");
                        Assert.Equal(HttpStatusCode.NotFound, idorDet.StatusCode);

                        var idorMod = await c2.GetAsync($"/Autogestion/ModificarTurno/{idTurnoCreado}");
                        Assert.Equal(HttpStatusCode.NotFound, idorMod.StatusCode);
                    }

                    // Baja voluntaria bloqueada mientras tiene turno activo -> cancelar turno y luego dar baja
                    var detGet = await c1.GetAsync($"/Autogestion/DetalleTurno/{idTurnoCreado}");
                    var tkCanc = ExtraerToken(await detGet.Content.ReadAsStringAsync());
                    var postCanc = await c1.PostAsync($"/Autogestion/CancelarTurno/{idTurnoCreado}", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tkCanc,
                        ["motivo"] = "Cierre"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, postCanc.StatusCode);

                    var cfgBajaGet = await c1.GetAsync("/Autogestion/ConfiguracionCuenta");
                    var tkBaja = ExtraerToken(await cfgBajaGet.Content.ReadAsStringAsync());
                    var postBaja = await c1.PostAsync("/Autogestion/DarDeBajaCuenta", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tkBaja,
                        ["BajaVoluntaria.PasswordActual"] = "HairAppCli#2026",
                        ["BajaVoluntaria.Motivo"] = "Pausa",
                        ["BajaVoluntaria.ConfirmacionExpresa"] = "true"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, postBaja.StatusCode);
                    Assert.Equal("/", postBaja.Headers.Location?.ToString());

                    // Al reintentar login estando inactiva voluntariamente -> redirige a RestablecerCuenta
                    var lgInact = await LoginAsync(c1, "elena.nuevo.http@hairapp.local", "HairAppCli#2026");
                    Assert.Equal(HttpStatusCode.Redirect, lgInact.StatusCode);
                    Assert.Contains("RestablecerCuenta", lgInact.Headers.Location?.ToString());
                }
            }
            finally
            {
                await app.StopAsync();
            }
        }
    }
}
