using System.Net;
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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace HairApp.Tests
{
    public class LandingDatabaseFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_landing;Username=postgres;Password=postgres;Include Error Detail=true";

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
                services.AddScoped<LandingService>();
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
            await rolSvc.ObtenerOCrearAsync(NombresRol.Peluquero, "Peluquero del salón");
            await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente del salón");
            AdminRoleId = rolAdmin.Id;

            var admin = new Usuario
            {
                Nombre = "Admin",
                Apellido = "LandingTest",
                UserName = "admin.landing@hairapp.local",
                Email = "admin.landing@hairapp.local",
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
            if (_provider != null)
            {
                using var scope = _provider.CreateScope();
                var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await ctx.Database.EnsureDeletedAsync();
                await _provider.DisposeAsync();
                _provider = null;
            }
        }
    }

    public class LandingIntegrationTests : IClassFixture<LandingDatabaseFixture>
    {
        private readonly LandingDatabaseFixture _fixture;

        public LandingIntegrationTests(LandingDatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        private sealed class FakeWebHostEnvironment(string webRootPath) : IWebHostEnvironment
        {
            public string WebRootPath { get; set; } = webRootPath;
            public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
            public string ApplicationName { get; set; } = "HairApp";
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
            public string ContentRootPath { get; set; } = webRootPath;
            public string EnvironmentName { get; set; } = "Development";
        }

        private static string LocateHairAppDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "HairApp", "HairApp.csproj");
                if (File.Exists(candidate))
                    return Path.Combine(dir.FullName, "HairApp");
                dir = dir.Parent;
            }
            throw new InvalidOperationException("No se encontró el directorio HairApp.");
        }

        private static string ExtraerTokenAntiforgery(string html)
        {
            var m = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
            if (!m.Success)
                m = Regex.Match(html, @"value=""([^""]+)""[^>]*name=""__RequestVerificationToken""");
            Assert.True(m.Success, "No se encontró __RequestVerificationToken en el HTML recibido.");
            return m.Groups[1].Value;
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

        private static async Task<HttpResponseMessage> LoginHttpAsync(HttpClient c, string email, string password, string? returnUrl = null)
        {
            var loginPath = string.IsNullOrWhiteSpace(returnUrl)
                ? "/Identity/Account/Login"
                : $"/Identity/Account/Login?returnUrl={Uri.EscapeDataString(returnUrl)}";

            var getLogin = await c.GetAsync(loginPath);
            Assert.Equal(HttpStatusCode.OK, getLogin.StatusCode);
            var token = ExtraerTokenAntiforgery(await getLogin.Content.ReadAsStringAsync());

            return await c.PostAsync(loginPath, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = password,
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = token
            }));
        }

        [Fact]
        public async Task Prueba01_CatalogoPublicoFiltraInactivosVencidasPrivadasYSinDatosSensibles()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var promoSvc = scope.ServiceProvider.GetRequiredService<PromocionService>();
            var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            // Servicios: 2 activos, 1 inactivo
            var srvActivo1 = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Corte Editorial L01", Descripcion = "Corte con lavado", Precio = 14500m, Duracion = 45 },
                null, null, _fixture.AdminUserId)).Data!;
            var srvActivo2 = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Nutrición L01", Descripcion = "Hidratación profunda", Precio = 18000m, Duracion = 40 },
                null, null, _fixture.AdminUserId)).Data!;
            var srvInactivo = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Servicio Oculto Inactivo L01", Descripcion = "No debe verse", Precio = 9000m, Duracion = 30 },
                null, null, _fixture.AdminUserId)).Data!;

            // Peluqueros: 1 activo con foto existente + servicio que luego se desactiva, 1 activo con foto inexistente, 1 inactivo
            var horariosPel = DiasSemanaIso.Todos.Select(d => new HorarioSemanalInputDto
            {
                DiaSemana = d,
                TipoTurno = TiposTurnoHorario.JornadaCompleta,
                HoraInicio = new TimeOnly(9, 0),
                HoraFin = new TimeOnly(18, 0)
            }).ToList();

            var resPel1 = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Valentina",
                Apellido = "EstilistaL01",
                Dni = "35111222",
                Telefono = "3518881111",
                Email = "pel.valen.l01@hairapp.local",
                Password = "HairAppPel#2026",
                ConfirmPassword = "HairAppPel#2026",
                Estado = EstadosRegistro.Activo,
                Comision = 45m,
                FechaContratacion = hoy,
                Descripcion = "Especialista en estilismo moderno",
                FotoPerfil = "/images/resizer.jpeg",
                ServiciosIds = [srvActivo1.Id_servicio, srvInactivo.Id_servicio],
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddMonths(2),
                AgendaEstado = EstadosRegistro.Activo,
                Horarios = horariosPel
            }, _fixture.AdminUserId);
            Assert.True(resPel1.Succeeded, resPel1.Message);
            var pelActivo1 = resPel1.Data!;

            // Baja lógica posterior: no debe aparecer ni en el catálogo ni en los servicios del profesional
            Assert.True((await srvSvc.DesactivarAsync(srvInactivo.Id_servicio, _fixture.AdminUserId)).Succeeded);

            var resPel2 = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Mateo",
                Apellido = "ColorL01",
                Dni = "35222333",
                Telefono = "3518882222",
                Email = "pel.mateo.l01@hairapp.local",
                Password = "HairAppPel#2026",
                ConfirmPassword = "HairAppPel#2026",
                Estado = EstadosRegistro.Activo,
                Comision = 40m,
                FechaContratacion = hoy,
                FotoPerfil = "/uploads/perfiles/archivo-inexistente-landing.jpg",
                ServiciosIds = [srvActivo2.Id_servicio],
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddMonths(2),
                AgendaEstado = EstadosRegistro.Activo,
                Horarios = horariosPel
            }, _fixture.AdminUserId);
            Assert.True(resPel2.Succeeded, resPel2.Message);
            var pelActivoSinFotoReal = resPel2.Data!;

            var resPel3 = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Lucas",
                Apellido = "InactivoL01",
                Dni = "35333444",
                Telefono = "3518883333",
                Email = "pel.lucas.l01@hairapp.local",
                Password = "HairAppPel#2026",
                ConfirmPassword = "HairAppPel#2026",
                Estado = EstadosRegistro.Activo,
                Comision = 35m,
                FechaContratacion = hoy,
                ServiciosIds = [srvActivo1.Id_servicio],
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddMonths(2),
                AgendaEstado = EstadosRegistro.Activo,
                Horarios = horariosPel
            }, _fixture.AdminUserId);
            Assert.True(resPel3.Succeeded, resPel3.Message);
            var pelInactivo = resPel3.Data!;
            Assert.True((await pelSvc.DarDeBajaPeluqueroAsync(pelInactivo.Id, _fixture.AdminUserId)).Succeeded);

            // Promociones: 1 pública vigente combo, 1 vencida, 1 futura, 1 inactiva, 1 privada (ClientePromocion), 1 con servicio inactivo
            var promoPublica = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Combo Renovación L01",
                Descripcion = "Corte + Nutrición",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 20m,
                FechaInicio = hoy.AddDays(-1),
                FechaFin = hoy.AddDays(10),
                ServiciosIds = [srvActivo1.Id_servicio, srvActivo2.Id_servicio]
            }, _fixture.AdminUserId)).Data!;

            await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Vencida L01",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 10m,
                FechaInicio = hoy.AddDays(-15),
                FechaFin = hoy.AddDays(-1),
                ServiciosIds = [srvActivo1.Id_servicio]
            }, _fixture.AdminUserId);

            await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Futura L01",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 10m,
                FechaInicio = hoy.AddDays(5),
                FechaFin = hoy.AddDays(15),
                ServiciosIds = [srvActivo1.Id_servicio]
            }, _fixture.AdminUserId);

            var promoInactiva = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Inactiva L01",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 10m,
                FechaInicio = hoy.AddDays(-1),
                FechaFin = hoy.AddDays(5),
                ServiciosIds = [srvActivo1.Id_servicio]
            }, _fixture.AdminUserId)).Data!;
            Assert.True((await promoSvc.CambiarEstadoPromocionAsync(promoInactiva.Id_Promocion, EstadosRegistro.Inactivo, _fixture.AdminUserId)).Succeeded);

            var promoPrivada = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Cumpleaños VIP Privada L01",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 30m,
                FechaInicio = hoy.AddDays(-1),
                FechaFin = hoy.AddDays(5),
                ServiciosIds = [srvActivo1.Id_servicio]
            }, _fixture.AdminUserId)).Data!;

            var resCli = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Sofía",
                Apellido = "ClienteL01",
                Dni = "38777111",
                Telefono = "3517771111",
                FechaNacimiento = new DateOnly(1995, 5, 10)
            }, _fixture.AdminUserId);
            Assert.True(resCli.Succeeded, resCli.Message);
            var cli = resCli.Data!;

            ctx.ClientePromociones.Add(new ClientePromocion
            {
                IdPromocion = promoPrivada.Id_Promocion,
                IdCliente = cli.Id,
                Estado = EstadosClientePromocion.Disponible,
                AnioBeneficio = hoy.Year,
                FechaAsignacion = hoy
            });
            await ctx.SaveChangesAsync();

            var srvParaDesactivar = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio { Nombre = "Srv Promo Baja L01", Descripcion = "Temporal", Precio = 5000m, Duracion = 20 },
                null, null, _fixture.AdminUserId)).Data!;
            var promoConSrvInactivo = (await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Servicio Inactivo L01",
                TipoDescuento = TiposDescuentoPromocion.MontoFijo,
                Valor = 1000m,
                FechaInicio = hoy,
                FechaFin = hoy.AddDays(5),
                ServiciosIds = [srvParaDesactivar.Id_servicio]
            }, _fixture.AdminUserId)).Data!;
            // Desactivar servicio forzando estado inactivo para validar filtro defensivo
            var srvEnt = await ctx.Servicios.FirstAsync(s => s.Id_servicio == srvParaDesactivar.Id_servicio);
            srvEnt.Estado = EstadosRegistro.Inactivo;
            await ctx.SaveChangesAsync();

            var hairAppWwwRoot = Path.Combine(LocateHairAppDir(), "wwwroot");
            var landingSvc = new LandingService(
                srvSvc,
                pelSvc,
                promoSvc,
                ctx,
                new FakeWebHostEnvironment(hairAppWwwRoot),
                new ConfigurationBuilder().Build());

            var vm = await landingSvc.ObtenerDatosLandingAsync(null);

            Assert.False(vm.HuboErrorCargaDatos);
            Assert.Contains(vm.Servicios, s => s.Nombre == "Corte Editorial L01");
            Assert.Contains(vm.Servicios, s => s.Nombre == "Nutrición L01");
            Assert.DoesNotContain(vm.Servicios, s => s.Nombre == "Servicio Oculto Inactivo L01");

            var valVm = Assert.Single(vm.Profesionales, p => p.IdPeluquero == pelActivo1.Id);
            Assert.Equal("Valentina EstilistaL01", valVm.NombreCompleto);
            Assert.Equal("/images/resizer.jpeg", valVm.FotoPerfil);
            Assert.Single(valVm.ServiciosActivos, "Corte Editorial L01");
            Assert.DoesNotContain("Servicio Oculto Inactivo L01", valVm.ServiciosActivos);

            var mateoVm = Assert.Single(vm.Profesionales, p => p.IdPeluquero == pelActivoSinFotoReal.Id);
            Assert.Null(mateoVm.FotoPerfil);
            Assert.Equal("MC", mateoVm.Iniciales);

            Assert.DoesNotContain(vm.Profesionales, p => p.IdPeluquero == pelInactivo.Id);

            var promoVm = Assert.Single(vm.Promociones, p => p.IdPromocion == promoPublica.Id_Promocion);
            Assert.True(promoVm.RequiereComboCompleto);
            Assert.Equal("20% OFF", promoVm.EtiquetaDescuento);
            Assert.DoesNotContain(vm.Promociones, p => p.Nombre.Contains("Vencida") || p.Nombre.Contains("Futura") || p.Nombre.Contains("Inactiva") || p.Nombre.Contains("Privada") || p.IdPromocion == promoConSrvInactivo.Id_Promocion);
        }

        [Fact]
        public async Task Prueba02_ContactoOpcionalNoInventadoYDegradacionAnteError()
        {
            using var scope = _fixture.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var promoSvc = scope.ServiceProvider.GetRequiredService<PromocionService>();

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["SalonContacto:Direccion"] = "Av. Colón 1234",
                    ["SalonContacto:HorariosAtencion"] = "",
                    ["SalonContacto:TelefonoComercial"] = "3515000000",
                    ["SalonContacto:InstagramUrl"] = "https://instagram.com/hairapp.ok",
                    ["SalonContacto:FacebookUrl"] = "javascript:alert(1)"
                })
                .Build();

            var landingSvc = new LandingService(
                srvSvc,
                pelSvc,
                promoSvc,
                ctx,
                new FakeWebHostEnvironment(Path.Combine(LocateHairAppDir(), "wwwroot")),
                config);

            var vm = await landingSvc.ObtenerDatosLandingAsync(null);
            Assert.True(vm.Contacto.TieneAlgunDato);
            Assert.Equal("Av. Colón 1234", vm.Contacto.Direccion);
            Assert.Null(vm.Contacto.HorariosAtencion);
            Assert.Equal("3515000000", vm.Contacto.TelefonoComercial);
            Assert.Equal("https://instagram.com/hairapp.ok", vm.Contacto.InstagramUrl);
            Assert.Null(vm.Contacto.FacebookUrl);
        }

        private sealed class FakeLandingEmailDeliveryService : IEmailDeliveryService, IEmailSender
        {
            public List<(string To, string Subject, string Html)> Sent { get; } = new();
            public bool EstaConfigurado => true;

            public Task<EmailSendResult> EnviarAsync(string emailDestino, string asunto, string cuerpoHtml)
            {
                Sent.Add((emailDestino, asunto, cuerpoHtml));
                return Task.FromResult(new EmailSendResult(true, true));
            }

            public Task SendEmailAsync(string email, string subject, string htmlMessage)
            {
                Sent.Add((email, subject, htmlMessage));
                return Task.CompletedTask;
            }
        }

        [Fact]
        public async Task Prueba03_IntegracionHttpReal_RutasRolesSeguridadYAutorregistro()
        {
            var hairAppDir = LocateHairAppDir();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = hairAppDir,
                ApplicationName = typeof(LandingController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            var fakeMailer = new FakeLandingEmailDeliveryService();

            builder.Services.Configure<AutogestionClientesOptions>(_ => { });
            builder.Services.AddDataProtection();
            builder.Services.AddDbContext<ApplicationDbContext>(opt =>
                opt.UseNpgsql(LandingDatabaseFixture.TestConnectionString));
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
                o.AddPolicy(PoliticasAutogestion.PolicyAutogestionCliente, policy => policy.Requirements.Add(new AutogestionClienteRequirement()));
            });
            builder.Services.AddScoped<IAuthorizationHandler, GestionInventarioHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, GestionPeluquerosHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, PerfilPeluqueroHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, GestionTurnosHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, GestionClientesHandler>();
            builder.Services.AddScoped<IAuthorizationHandler, AutogestionClienteHandler>();
            builder.Services.AddSingleton<IEmailDeliveryService>(fakeMailer);
            builder.Services.AddSingleton<IEmailSender>(fakeMailer);
            builder.Services.AddScoped<CuentaClienteAuditoriaService>();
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
            builder.Services.AddScoped<ResenaService>();
            builder.Services.AddScoped<AutogestionCuentaService>();
            builder.Services.AddScoped<AutogestionClienteService>();
            builder.Services.AddScoped<LandingService>();
            builder.Services.AddControllersWithViews()
                .AddApplicationPart(typeof(LandingController).Assembly);
            builder.Services.AddRazorPages();

            await using var app = builder.Build();
            app.UseStaticFiles();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllerRoute("default", "{controller=Landing}/{action=Index}/{id?}");
            app.MapRazorPages();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            using (var scope = app.Services.CreateScope())
            {
                var rolSvc = scope.ServiceProvider.GetRequiredService<RolService>();
                var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
                var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
                var promoSvc = scope.ServiceProvider.GetRequiredService<PromocionService>();
                var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
                var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();

                var rolAdm = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");
                var rolCli = await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente");

                var srvHttp = (await srvSvc.CrearConAsociacionesAsync(
                    new Servicio { Nombre = "Alisado HttpL03", Descripcion = "Alisado profesional", Precio = 26000m, Duracion = 90 },
                    null, null, _fixture.AdminUserId)).Data!;

                await promoSvc.CrearPromocionAsync(new PromocionCrearDto
                {
                    Nombre = "Promo Pública HttpL03",
                    Descripcion = "Beneficio abierto",
                    TipoDescuento = TiposDescuentoPromocion.Porcentual,
                    Valor = 15m,
                    FechaInicio = hoy.AddDays(-1),
                    FechaFin = hoy.AddDays(15),
                    ServiciosIds = [srvHttp.Id_servicio]
                }, _fixture.AdminUserId);

                var resPelHttp = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
                {
                    Nombre = "Camila",
                    Apellido = "HttpL03",
                    Dni = "36999111",
                    Telefono = "3519991111",
                    Email = "pel.http.l03@hairapp.local",
                    Password = "HairAppPel#2026",
                    ConfirmPassword = "HairAppPel#2026",
                    Estado = EstadosRegistro.Activo,
                    Comision = 50m,
                    FechaContratacion = hoy,
                    ServiciosIds = [srvHttp.Id_servicio],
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
                }, _fixture.AdminUserId);
                Assert.True(resPelHttp.Succeeded, resPelHttp.Message);

                if (await userMgr.FindByEmailAsync("adm.http.l03@hairapp.local") == null)
                {
                    await userMgr.CreateAsync(new Usuario
                    {
                        Nombre = "Admin",
                        Apellido = "HttpL03",
                        UserName = "adm.http.l03@hairapp.local",
                        Email = "adm.http.l03@hairapp.local",
                        EmailConfirmed = true,
                        Estado = EstadosRegistro.Activo,
                        IdRol = rolAdm.Id
                    }, "HairAppTest#2026");
                }

                var cliRes = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
                {
                    Nombre = "Laura",
                    Apellido = "ClienteHttpL03",
                    Dni = "41999000",
                    Telefono = "3519990000",
                    FechaNacimiento = new DateOnly(1996, 6, 15)
                }, _fixture.AdminUserId);
                Assert.True(cliRes.Succeeded, cliRes.Message);
                var cliEntity = cliRes.Data!;

                var uCli = new Usuario
                {
                    Nombre = "Laura",
                    Apellido = "ClienteHttpL03",
                    UserName = "cli.http.l03@hairapp.local",
                    Email = "cli.http.l03@hairapp.local",
                    EmailConfirmed = true,
                    Estado = EstadosRegistro.Activo,
                    IdRol = rolCli.Id
                };
                var resCliUser = await userMgr.CreateAsync(uCli, "HairAppTest#2026");
                Assert.True(resCliUser.Succeeded);
                var resCliRol = await userMgr.AddToRoleAsync(uCli, NombresRol.Cliente);
                Assert.True(resCliRol.Succeeded);

                var dbCtx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var cliDb = await dbCtx.Clientes.FirstAsync(c => c.Id == cliEntity.Id);
                cliDb.IdUsuario = uCli.Id;
                await dbCtx.SaveChangesAsync();
            }

            await app.StartAsync();
            try
            {
                var address = app.Services.GetRequiredService<IServer>().Features
                    .Get<IServerAddressesFeature>()!.Addresses.First();

                // 1. Visitante anónimo en / -> 200 OK, contenido público seguro y enlaces a Login/Register
                using (var anon = CrearClienteHttp(address))
                {
                    var getRoot = await anon.GetAsync("/");
                    Assert.Equal(HttpStatusCode.OK, getRoot.StatusCode);
                    var htmlRoot = WebUtility.HtmlDecode(await getRoot.Content.ReadAsStringAsync());
                    Assert.Contains("Tu próximo cambio empieza aquí.", htmlRoot);
                    Assert.Contains("Alisado HttpL03", htmlRoot);
                    Assert.Contains("Promo Pública HttpL03", htmlRoot);
                    Assert.Contains("Camila HttpL03", htmlRoot);
                    Assert.Contains("/Identity/Account/Login", htmlRoot);
                    Assert.Contains("/Identity/Account/Register", htmlRoot);
                    Assert.DoesNotContain("36999111", htmlRoot);
                    Assert.DoesNotContain("pel.http.l03@hairapp.local", htmlRoot);
                    Assert.DoesNotContain("Servicio Oculto Inactivo L01", htmlRoot);
                    Assert.DoesNotContain("Cumpleaños VIP Privada L01", htmlRoot);

                    Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/Home/Privacy")).StatusCode);

                    foreach (var rutaProtegida in new[] { "/Home/Index", "/Servicios", "/Promociones", "/Clientes", "/Turnos", "/Peluqueros", "/Insumos", "/Equipamientos" })
                    {
                        var resp = await anon.GetAsync(rutaProtegida);
                        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
                        Assert.Contains("/Identity/Account/Login", resp.Headers.Location?.ToString());
                    }

                    // Autorregistro público habilitado sin inicio de sesión automático previo a confirmar correo
                    var regGet = await anon.GetAsync("/Identity/Account/Register");
                    Assert.Equal(HttpStatusCode.OK, regGet.StatusCode);
                    var regHtml = WebUtility.HtmlDecode(await regGet.Content.ReadAsStringAsync());
                    Assert.Contains("Crear cuenta de cliente", regHtml);
                    Assert.Contains("registerForm", regHtml);

                    var regToken = ExtraerTokenAntiforgery(regHtml);

                    var regPost = await anon.PostAsync("/Identity/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = regToken,
                        ["Input.Nombre"] = "Sofía",
                        ["Input.Apellido"] = "WebL03",
                        ["Input.Dni"] = "42999888",
                        ["Input.Telefono"] = "3518889990",
                        ["Input.FechaNacimiento"] = "1997-04-12",
                        ["Input.Email"] = "sofia.reg.l03@hairapp.local",
                        ["Input.Password"] = "HairAppTest#2026",
                        ["Input.ConfirmPassword"] = "HairAppTest#2026"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, regPost.StatusCode);
                    Assert.Contains("RegisterConfirmation", regPost.Headers.Location?.ToString());
                }

                using (var verifScope = app.Services.CreateScope())
                {
                    var ctxVerif = verifScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    var usuarioReg = await ctxVerif.Usuarios.FirstOrDefaultAsync(u => u.Email == "sofia.reg.l03@hairapp.local");
                    Assert.NotNull(usuarioReg);
                    Assert.False(usuarioReg!.EmailConfirmed);
                    Assert.True(await ctxVerif.Clientes.AnyAsync(c => c.IdUsuario == usuarioReg.Id));
                    Assert.Single(fakeMailer.Sent);
                }

                // 2. Administrador autenticado -> redirección a /Home/Index, returnUrl externa ignorada, acceso a / y logout hacia /
                using (var admClient = CrearClienteHttp(address))
                {
                    var loginExt = await LoginHttpAsync(admClient, "adm.http.l03@hairapp.local", "HairAppTest#2026", "https://evil.example/phish");
                    Assert.Equal(HttpStatusCode.Redirect, loginExt.StatusCode);
                    Assert.Equal("/Home/Index", loginExt.Headers.Location?.ToString());
                    Assert.Equal(HttpStatusCode.OK, (await admClient.GetAsync("/Home/Index")).StatusCode);

                    var rootAdm = WebUtility.HtmlDecode(await (await admClient.GetAsync("/")).Content.ReadAsStringAsync());
                    Assert.Contains("Panel administrativo", rootAdm);
                    Assert.Contains("/Turnos/Create", rootAdm);
                }

                // 3. Peluquero autenticado -> redirección a /Peluqueros/MiPerfil y acceso a / y /Home/Index
                using (var pelClient = CrearClienteHttp(address))
                {
                    var loginPel = await LoginHttpAsync(pelClient, "pel.http.l03@hairapp.local", "HairAppPel#2026", "/");
                    Assert.Equal(HttpStatusCode.Redirect, loginPel.StatusCode);
                    Assert.Equal("/Peluqueros/MiPerfil", loginPel.Headers.Location?.ToString());
                    Assert.Equal(HttpStatusCode.OK, (await pelClient.GetAsync("/Peluqueros/MiPerfil")).StatusCode);
                    Assert.Equal(HttpStatusCode.OK, (await pelClient.GetAsync("/Home/Index")).StatusCode);

                    var rootPel = WebUtility.HtmlDecode(await (await pelClient.GetAsync("/")).Content.ReadAsStringAsync());
                    Assert.Contains("Mi Perfil", rootPel);
                    Assert.Contains("/Turnos/Create", rootPel);
                }

                // 4. Cliente autenticado confirmado -> redirección al portal /Autogestion, navegación en / y bloqueo total en módulos internos
                using (var cliClient = CrearClienteHttp(address))
                {
                    var loginCli = await LoginHttpAsync(cliClient, "cli.http.l03@hairapp.local", "HairAppTest#2026", "/");
                    Assert.Equal(HttpStatusCode.Redirect, loginCli.StatusCode);
                    Assert.Equal("/Autogestion", loginCli.Headers.Location?.ToString());

                    var portalCliResp = await cliClient.GetAsync("/Autogestion");
                    Assert.Equal(HttpStatusCode.OK, portalCliResp.StatusCode);

                    var rootCliResp = await cliClient.GetAsync("/");
                    Assert.Equal(HttpStatusCode.OK, rootCliResp.StatusCode);
                    var rootCliHtml = WebUtility.HtmlDecode(await rootCliResp.Content.ReadAsStringAsync());
                    Assert.Contains("Mi Portal", rootCliHtml);
                    Assert.Contains("/Autogestion/ReservarTurno", rootCliHtml);
                    Assert.DoesNotContain("/Home/Index", rootCliHtml);
                    Assert.DoesNotContain("/Turnos/Create", rootCliHtml);

                    foreach (var rutaAdmin in new[] { "/Home/Index", "/Servicios", "/Promociones", "/Clientes", "/Turnos", "/Peluqueros", "/Insumos", "/Equipamientos" })
                    {
                        var rDenegado = await cliClient.GetAsync(rutaAdmin);
                        Assert.Equal(HttpStatusCode.Redirect, rDenegado.StatusCode);
                        Assert.Contains("AccessDenied", rDenegado.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
                    }

                    // Cierre de sesión -> redirige a / y registra auditoría de Cliente
                    var tokenLogout = ExtraerTokenAntiforgery(rootCliHtml);
                    var logoutResp = await cliClient.PostAsync("/Identity/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenLogout
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, logoutResp.StatusCode);
                    Assert.Equal("/", logoutResp.Headers.Location?.ToString());
                }

                using (var audScope = app.Services.CreateScope())
                {
                    var ctxAud = audScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    Assert.True(await ctxAud.Auditorias.AnyAsync(a => a.TipoAccion == "InicioSesion" && a.EntidadAfectada == "Cliente"));
                    Assert.True(await ctxAud.Auditorias.AnyAsync(a => a.TipoAccion == "CierreSesion" && a.EntidadAfectada == "Cliente"));
                }
            }
            finally
            {
                await app.StopAsync();
            }
        }
    }
}
