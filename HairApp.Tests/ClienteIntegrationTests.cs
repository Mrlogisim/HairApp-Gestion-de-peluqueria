using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using HairApp.Controllers;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using HairApp.Security;
using HairApp.Services;
using Microsoft.AspNetCore.Authentication;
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
    public class ClienteDatabaseFixture : IAsyncLifetime
    {
        public const string TestConnectionString =
            "Host=localhost;Port=5432;Database=HairApp_test_clientes;Username=postgres;Password=postgres;Include Error Detail=true";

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
            var rolAdmin = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador pruebas clientes");
            var rolCliente = await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente pruebas");
            AdminRoleId = rolAdmin.Id;
            ClienteRoleId = rolCliente.Id;

            var adminUser = new Usuario
            {
                Nombre = "Admin",
                Apellido = "ClientesTest",
                UserName = "admin.clientes@hairapp.local",
                NormalizedUserName = "ADMIN.CLIENTES@HAIRAPP.LOCAL",
                Email = "admin.clientes@hairapp.local",
                NormalizedEmail = "ADMIN.CLIENTES@HAIRAPP.LOCAL",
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

    public class ClienteIntegrationTests : IClassFixture<ClienteDatabaseFixture>
    {
        private readonly ClienteDatabaseFixture _fixture;

        public ClienteIntegrationTests(ClienteDatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        private async Task<(int IdUsuario, int IdCliente)> CrearClienteWebSeedAsync(
            IServiceScope scope,
            string nombre,
            string apellido,
            string email,
            string password,
            string? dni = null,
            string? telefono = null,
            string estado = EstadosRegistro.Activo,
            DateTimeOffset? lockoutEnd = null)
        {
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
            var rolSvc = scope.ServiceProvider.GetRequiredService<RolService>();
            var rolCli = await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Clientes");

            var user = new Usuario
            {
                Nombre = nombre,
                Apellido = apellido,
                Dni = dni,
                Telefono = telefono,
                Email = email,
                UserName = email,
                IdRol = rolCli.Id,
                Estado = estado,
                EmailConfirmed = true,
                LockoutEnabled = true
            };
            var cr = await userMgr.CreateAsync(user, password);
            Assert.True(cr.Succeeded, string.Join("; ", cr.Errors.Select(e => e.Description)));

            if (lockoutEnd.HasValue)
            {
                user.LockoutEnd = lockoutEnd;
                await ctx.SaveChangesAsync();
            }

            var cliente = new Cliente
            {
                IdUsuario = user.Id,
                FechaNacimiento = new DateOnly(1994, 6, 15)
            };
            ctx.Clientes.Add(cliente);
            await ctx.SaveChangesAsync();
            return (user.Id, cliente.Id);
        }

        [Fact]
        public async Task Prueba01_AltaValidacionesUnicidadYTelefonoCompartido()
        {
            using var scope = _fixture.CreateScope();
            var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            // 1. Alta administrativa presencial con datos completos (sin acceso web)
            var resOk = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Lucía",
                Apellido = "Méndez",
                Dni = "38.100.200",
                Telefono = "351 444-1000",
                Email = "lucia.mendez@ejemplo.local",
                FechaNacimiento = new DateOnly(1996, 4, 20)
            }, _fixture.AdminUserId);

            Assert.True(resOk.Succeeded, resOk.Message);
            Assert.NotNull(resOk.Data);

            var cDb = await ctx.Clientes.AsNoTracking().Include(c => c.Usuario).FirstAsync(c => c.Id == resOk.Data!.Id);
            Assert.Equal("38100200", cDb.Usuario!.Dni);
            Assert.Equal("351 444-1000", cDb.Usuario.Telefono);
            Assert.Equal("lucia.mendez@ejemplo.local", cDb.Usuario.Email);
            Assert.Equal(new DateOnly(1996, 4, 20), cDb.FechaNacimiento);
            Assert.Null(cDb.Usuario.PasswordHash);
            Assert.Null(cDb.Usuario.UserName);
            Assert.Equal(DateTimeOffset.MaxValue, cDb.Usuario.LockoutEnd);
            Assert.Equal(EstadosRegistro.Activo, cDb.Usuario.Estado);

            var auditAlta = await ctx.Auditorias.AsNoTracking()
                .Where(a => a.TipoAccion == "AltaCliente" && a.Descripcion!.Contains($"#{cDb.Id}"))
                .FirstOrDefaultAsync();
            Assert.NotNull(auditAlta);
            Assert.DoesNotContain("PasswordHash", auditAlta!.Descripcion, StringComparison.OrdinalIgnoreCase);

            // 2. Validaciones de campos obligatorios, formatos y fecha de nacimiento futura
            var resSinNombre = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto { Nombre = "   ", Apellido = "Test" }, _fixture.AdminUserId);
            Assert.False(resSinNombre.Succeeded);

            var resDniInvalido = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto { Nombre = "A", Apellido = "B", Dni = "12" }, _fixture.AdminUserId);
            Assert.False(resDniInvalido.Succeeded);

            var resTelInvalido = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto { Nombre = "A", Apellido = "B", Telefono = "abc123" }, _fixture.AdminUserId);
            Assert.False(resTelInvalido.Succeeded);

            var resEmailInvalido = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto { Nombre = "A", Apellido = "B", Email = "no-es-correo" }, _fixture.AdminUserId);
            Assert.False(resEmailInvalido.Succeeded);

            var resFechaFutura = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "A",
                Apellido = "B",
                FechaNacimiento = hoy.AddDays(1)
            }, _fixture.AdminUserId);
            Assert.False(resFechaFutura.Succeeded);

            // 3. Unicidad de DNI contra activo y luego contra inactivo
            var resDupDniActivo = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Otra",
                Apellido = "Persona",
                Dni = "38100200"
            }, _fixture.AdminUserId);
            Assert.False(resDupDniActivo.Succeeded);
            Assert.Contains("DNI", resDupDniActivo.Message);

            var (_, idInactCli) = await CrearClienteWebSeedAsync(
                scope, "Mario", "Inactivo", "mario.p01@hairapp.local", "HairApp#2026",
                dni: "29000111", estado: EstadosRegistro.Inactivo);

            var resDupDniInactivo = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Duplicado",
                Apellido = "Inactivo",
                Dni = "29.000.111"
            }, _fixture.AdminUserId);
            Assert.False(resDupDniInactivo.Succeeded);
            Assert.Contains("inactivo", resDupDniInactivo.Message, StringComparison.OrdinalIgnoreCase);

            // 4. Unicidad de correo electrónico contra usuarios existentes (activos o inactivos)
            var resDupEmail = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Correo",
                Apellido = "Repetido",
                Email = "MARIO.P01@hairapp.local"
            }, _fixture.AdminUserId);
            Assert.False(resDupEmail.Succeeded);

            // 5. Advertencia y confirmación explícita de teléfono compartido sin bloqueo rígido
            var resWarnTel = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Hermana",
                Apellido = "Méndez",
                Telefono = "351-444-1000",
                ConfirmarTelefonoCompartido = false
            }, _fixture.AdminUserId);

            Assert.False(resWarnTel.Succeeded);
            Assert.True(resWarnTel.RequiereConfirmacionTelefono);
            Assert.Contains(resWarnTel.CoincidenciasTelefono, co => co.IdCliente == cDb.Id);

            var resTelConfirmado = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Hermana",
                Apellido = "Méndez",
                Telefono = "351-444-1000",
                ConfirmarTelefonoCompartido = true
            }, _fixture.AdminUserId);
            Assert.True(resTelConfirmado.Succeeded, resTelConfirmado.Message);
            Assert.NotEqual(cDb.Id, resTelConfirmado.Data!.Id);
            Assert.True(idInactCli > 0);
        }

        [Fact]
        public async Task Prueba02_BusquedaFiltrosCombinadosOrdenamientoPaginacionYKpis()
        {
            using var scope = _fixture.CreateScope();
            var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            // Seed controlado para filtros y orden por última visita
            var (_, idWebActivo) = await CrearClienteWebSeedAsync(
                scope, "Analía", "ZeballosP02", "analia.p02@hairapp.local", "HairApp#2026",
                dni: "31200301", telefono: "3516000301", estado: EstadosRegistro.Activo);

            var (_, idWebInactivo) = await CrearClienteWebSeedAsync(
                scope, "Bruno", "AlonsoP02", "bruno.p02@hairapp.local", "HairApp#2026",
                dni: "31200302", telefono: "3516000302", estado: EstadosRegistro.Inactivo);

            var resPresBasico = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Carlos",
                Apellido = "BasicoP02"
            }, _fixture.AdminUserId);
            Assert.True(resPresBasico.Succeeded);

            var resPresIdent = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Diana",
                Apellido = "IdentP02",
                Dni = "31200304",
                Telefono = "3516000304"
            }, _fixture.AdminUserId);
            Assert.True(resPresIdent.Succeeded);

            // Turnos concluidos para verificar orden "ultima_visita_desc"
            ctx.Turnos.AddRange(
                new Turno
                {
                    IdCliente = idWebActivo,
                    Fecha = hoy.AddDays(-10),
                    Hora_Inicio = new TimeOnly(10, 0),
                    Hora_Fin = new TimeOnly(11, 0),
                    Estado = EstadosTurno.Concluido
                },
                new Turno
                {
                    IdCliente = resPresIdent.Data!.Id,
                    Fecha = hoy.AddDays(-1),
                    Hora_Inicio = new TimeOnly(16, 0),
                    Hora_Fin = new TimeOnly(17, 0),
                    Estado = EstadosTurno.ConcluidoConTardanza
                });
            await ctx.SaveChangesAsync();

            // 1. Filtro estado = inactivos + acceso = web
            var resInactWeb = await cliSvc.BuscarAdminAsync(new ClienteFiltroDto
            {
                Busqueda = "P02",
                Estado = "inactivos",
                TipoAcceso = "web"
            });
            Assert.Single(resInactWeb.Items);
            Assert.Equal(idWebInactivo, resInactWeb.Items[0].IdCliente);

            // 2. Filtro presencial + sin identificación (datos básicos)
            var resBasicos = await cliSvc.BuscarAdminAsync(new ClienteFiltroDto
            {
                Busqueda = "P02",
                TipoAcceso = "presencial",
                NivelIdentificacion = "basicos"
            });
            Assert.Single(resBasicos.Items);
            Assert.Equal(resPresBasico.Data!.Id, resBasicos.Items[0].IdCliente);
            Assert.False(resBasicos.Items[0].EsIdentificado);

            // 3. Búsqueda por DNI con formato libre (puntos)
            var resDni = await cliSvc.BuscarAdminAsync(new ClienteFiltroDto { Busqueda = "31.200.304" });
            Assert.Single(resDni.Items);
            Assert.Equal(resPresIdent.Data.Id, resDni.Items[0].IdCliente);

            // 4. Orden por última visita descendente
            var resOrdenVisita = await cliSvc.BuscarAdminAsync(new ClienteFiltroDto
            {
                Busqueda = "P02",
                Orden = "ultima_visita_desc"
            });
            Assert.True(resOrdenVisita.Items.Count >= 2);
            Assert.Equal(resPresIdent.Data.Id, resOrdenVisita.Items[0].IdCliente);
            Assert.Equal(idWebActivo, resOrdenVisita.Items[1].IdCliente);

            // 5. Paginación en servidor (2 por página sobre 4 registros P02)
            var pag1 = await cliSvc.BuscarAdminAsync(new ClienteFiltroDto
            {
                Busqueda = "P02",
                Orden = "nombre_asc",
                Pagina = 1,
                TamPagina = 2
            });
            var pag2 = await cliSvc.BuscarAdminAsync(new ClienteFiltroDto
            {
                Busqueda = "P02",
                Orden = "nombre_asc",
                Pagina = 2,
                TamPagina = 2
            });
            Assert.Equal(4, pag1.TotalRegistros);
            Assert.Equal(2, pag1.TotalPaginas);
            Assert.Equal(2, pag1.Items.Count);
            Assert.Equal(2, pag2.Items.Count);
            Assert.Empty(pag1.Items.Select(i => i.IdCliente).Intersect(pag2.Items.Select(i => i.IdCliente)));
            Assert.True(pag1.TotalClientes >= 4);
            Assert.True(pag1.TotalActivos >= 3);
            Assert.True(pag1.TotalInactivos >= 1);
        }

        [Fact]
        public async Task Prueba03_DetallesHistorialServiciosSolicitadosVsRealizadosVentasYPromociones()
        {
            using var scope = _fixture.CreateScope();
            var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var promoSvc = scope.ServiceProvider.GetRequiredService<PromocionService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            var srv = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio
                {
                    Nombre = "Coloración Premium P03",
                    Precio = 10000m,
                    Duracion = 60,
                    Descripcion = "Servicio prueba P03",
                    Estado = EstadosRegistro.Activo
                }, null, null, _fixture.AdminUserId)).Data!;

            var pelRes = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Valeria",
                Apellido = "EstilistaP03",
                Dni = "33999001",
                Telefono = "3519990001",
                Email = "valeria.p03@hairapp.local",
                Password = "HairAppPel#2026",
                ConfirmPassword = "HairAppPel#2026",
                Estado = EstadosRegistro.Activo,
                FechaContratacion = hoy.AddMonths(-6),
                Comision = 35m,
                ServiciosIds = [srv.Id_servicio],
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddDays(60),
                AgendaEstado = EstadosRegistro.Activo,
                Horarios =
                [
                    new HorarioSemanalInputDto { DiaSemana = 1, TipoTurno = TiposTurnoHorario.Maniana, HoraInicio = new TimeOnly(9, 0), HoraFin = new TimeOnly(13, 0) }
                ]
            }, _fixture.AdminUserId);
            Assert.True(pelRes.Succeeded, pelRes.Message);
            var idPel = pelRes.Data!.Id;

            var cliRes = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Paula",
                Apellido = "HistorialP03",
                Dni = "35888111",
                Telefono = "3518881111"
            }, _fixture.AdminUserId);
            Assert.True(cliRes.Succeeded);
            var idCli = cliRes.Data!.Id;

            var promoRes = await promoSvc.CrearPromocionAsync(new PromocionCrearDto
            {
                Nombre = "Promo Fidelidad P03",
                Descripcion = "Descuento cliente",
                TipoDescuento = TiposDescuentoPromocion.Porcentual,
                Valor = 20m,
                FechaInicio = hoy.AddDays(-5),
                FechaFin = hoy.AddDays(20),
                Estado = EstadosRegistro.Activo,
                ServiciosIds = [srv.Id_servicio]
            }, _fixture.AdminUserId);
            Assert.True(promoRes.Succeeded, promoRes.Message);
            var promo = promoRes.Data!;

            // Turno 1: Concluido con VentaTurno histórica ($8.000 tras $2.000 de descuento, luego subimos precio catálogo a $18.000)
            var tConcluido = new Turno
            {
                IdCliente = idCli,
                Fecha = hoy.AddDays(-7),
                Hora_Inicio = new TimeOnly(10, 0),
                Hora_Fin = new TimeOnly(11, 0),
                Estado = EstadosTurno.Concluido
            };
            ctx.Turnos.Add(tConcluido);

            var tCancelado = new Turno
            {
                IdCliente = idCli,
                Fecha = hoy.AddDays(-2),
                Hora_Inicio = new TimeOnly(14, 0),
                Hora_Fin = new TimeOnly(15, 0),
                Estado = EstadosTurno.Cancelado
            };
            ctx.Turnos.Add(tCancelado);

            var tAusente = new Turno
            {
                IdCliente = idCli,
                Fecha = hoy.AddDays(-1),
                Hora_Inicio = new TimeOnly(15, 0),
                Hora_Fin = new TimeOnly(16, 0),
                Estado = EstadosTurno.Ausente
            };
            ctx.Turnos.Add(tAusente);

            var tPendiente = new Turno
            {
                IdCliente = idCli,
                Fecha = hoy.AddDays(3),
                Hora_Inicio = new TimeOnly(11, 0),
                Hora_Fin = new TimeOnly(12, 0),
                Estado = EstadosTurno.Reservado
            };
            ctx.Turnos.Add(tPendiente);
            await ctx.SaveChangesAsync();

            foreach (var idT in new[] { tConcluido.Id_Turno, tCancelado.Id_Turno, tAusente.Id_Turno, tPendiente.Id_Turno })
            {
                ctx.TurnoDetalles.Add(new TurnoDetalles { Id_Turno = idT, Id_Servicio = srv.Id_servicio, Id_Peluquero = idPel });
            }

            var venta = new VentaTurno
            {
                IdTurno = tConcluido.Id_Turno,
                Comprobante = "FAC-P03-001",
                Seña = 0m,
                FechaHora = DateTime.UtcNow.AddDays(-7),
                Subtotal = 10000m,
                Descuento = 2000m,
                Total = 8000m,
                Estado = EstadosVentaTurno.Pagada
            };
            ctx.VentasTurno.Add(venta);
            await ctx.SaveChangesAsync();

            ctx.VentasDetalle.Add(new VentaDetalle
            {
                IdVentaTurno = venta.IdVentaTurno,
                IdServicio = srv.Id_servicio,
                PrecioServicio = 10000m
            });

            ctx.ClientePromociones.Add(new ClientePromocion
            {
                IdPromocion = promo.Id_Promocion,
                IdCliente = idCli,
                Estado = EstadosClientePromocion.Disponible,
                AnioBeneficio = hoy.Year,
                FechaAsignacion = hoy.AddDays(-3)
            });
            await ctx.SaveChangesAsync();

            // Cambiar precio del servicio en catálogo a 18000: la venta histórica NO debe recalcularse
            var srvEntity = await ctx.Servicios.FirstAsync(s => s.Id_servicio == srv.Id_servicio);
            srvEntity.Precio = 18000m;
            await ctx.SaveChangesAsync();

            var detalle = await cliSvc.ObtenerDetalleAdminAsync(idCli, "todos", 1, 10, _fixture.AdminUserId, registrarAuditoria: true);
            Assert.NotNull(detalle);
            Assert.Equal(1, detalle!.TurnosConcluidos);
            Assert.Equal(1, detalle.TurnosPendientes);
            Assert.Equal(8000m, detalle.TotalVentasRegistradas);
            Assert.Equal(1, detalle.PromocionesDisponibles);
            Assert.Equal(tConcluido.Fecha.ToDateTime(tConcluido.Hora_Inicio), detalle.UltimaVisitaConcluida);
            Assert.Single(detalle.PromocionesAsociadas);
            Assert.Equal("Promo Fidelidad P03", detalle.PromocionesAsociadas[0].NombrePromocion);

            // Orden cronológico descendente (más reciente primero): Pendiente (hoy+3), Ausente (hoy-1), Cancelado (hoy-2), Concluido (hoy-7)
            Assert.Equal(4, detalle.HistorialTurnos.Count);
            Assert.Equal(tPendiente.Id_Turno, detalle.HistorialTurnos[0].IdTurno);
            Assert.Equal(tAusente.Id_Turno, detalle.HistorialTurnos[1].IdTurno);
            Assert.Equal(tCancelado.Id_Turno, detalle.HistorialTurnos[2].IdTurno);
            Assert.Equal(tConcluido.Id_Turno, detalle.HistorialTurnos[3].IdTurno);

            // Distinción solicitados vs realizados e importes históricos
            Assert.Empty(detalle.HistorialTurnos[1].ServiciosRealizados); // Ausente
            Assert.Single(detalle.HistorialTurnos[1].ServiciosSolicitados);
            Assert.Empty(detalle.HistorialTurnos[2].ServiciosRealizados); // Cancelado
            Assert.Single(detalle.HistorialTurnos[3].ServiciosRealizados); // Concluido
            Assert.Equal(10000m, detalle.HistorialTurnos[3].ServiciosRealizados[0].PrecioAplicado); // Histórico de VentaDetalle, no $18.000
            Assert.Equal(8000m, detalle.HistorialTurnos[3].MontoVentaHistorico);

            // Auditoría de consulta de detalles
            Assert.True(await ctx.Auditorias.AsNoTracking().AnyAsync(a => a.TipoAccion == "ConsultaDetalleCliente"));

            // Paginación y filtro por estado del historial
            var soloConcluidos = await cliSvc.ObtenerDetalleAdminAsync(idCli, "concluidos", 1, 2, _fixture.AdminUserId, registrarAuditoria: false);
            Assert.Single(soloConcluidos!.HistorialTurnos);
            Assert.Equal(tConcluido.Id_Turno, soloConcluidos.HistorialTurnos[0].IdTurno);
        }

        [Fact]
        public async Task Prueba04_EdicionPreservandoHistorialYCuentasWebProtegidas()
        {
            using var scope = _fixture.CreateScope();
            var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // 1. Cliente presencial editado: persiste DNI y FechaNacimiento y preserva turnos/ID
            var resCrear = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Sofía",
                Apellido = "OriginalP04",
                Dni = "36111001",
                Telefono = "3511110001",
                Email = "sofia.p04@hairapp.local",
                FechaNacimiento = new DateOnly(1998, 2, 10)
            }, _fixture.AdminUserId);
            Assert.True(resCrear.Succeeded);
            var idCliPres = resCrear.Data!.Id;

            var turnoHistorico = new Turno
            {
                IdCliente = idCliPres,
                Fecha = new DateOnly(2025, 11, 10),
                Hora_Inicio = new TimeOnly(9, 0),
                Hora_Fin = new TimeOnly(10, 0),
                Estado = EstadosTurno.Concluido
            };
            ctx.Turnos.Add(turnoHistorico);
            await ctx.SaveChangesAsync();

            var resEditPres = await cliSvc.ModificarAdministrativoAsync(new ClienteEditarDto
            {
                Id = idCliPres,
                Nombre = "Sofía Editada",
                Apellido = "NuevoApellidoP04",
                Dni = "36.111.999",
                Telefono = "3511119999",
                Email = "sofia.nueva.p04@hairapp.local",
                FechaNacimiento = new DateOnly(1997, 8, 25)
            }, _fixture.AdminUserId);

            Assert.True(resEditPres.Succeeded, resEditPres.Message);

            var cPresDb = await ctx.Clientes.AsNoTracking().Include(c => c.Usuario).FirstAsync(c => c.Id == idCliPres);
            Assert.Equal("Sofía Editada", cPresDb.Usuario!.Nombre);
            Assert.Equal("36111999", cPresDb.Usuario.Dni);
            Assert.Equal("3511119999", cPresDb.Usuario.Telefono);
            Assert.Equal("sofia.nueva.p04@hairapp.local", cPresDb.Usuario.Email);
            Assert.Equal(new DateOnly(1997, 8, 25), cPresDb.FechaNacimiento);
            Assert.Null(cPresDb.Usuario.PasswordHash);
            Assert.True(await ctx.Turnos.AsNoTracking().AnyAsync(t => t.Id_Turno == turnoHistorico.Id_Turno && t.IdCliente == idCliPres));

            // 2. Cliente con cuenta web: email de login protegido contra modificación administrativa
            var (_, idCliWeb) = await CrearClienteWebSeedAsync(
                scope, "Tomás", "WebP04", "tomas.web.p04@hairapp.local", "HairApp#2026", dni: "36222001");

            var hashOriginal = (await ctx.Clientes.AsNoTracking().Include(c => c.Usuario).FirstAsync(c => c.Id == idCliWeb)).Usuario!.PasswordHash;

            var resEditWeb = await cliSvc.ModificarAdministrativoAsync(new ClienteEditarDto
            {
                Id = idCliWeb,
                Nombre = "Tomás Mod",
                Apellido = "WebP04",
                Dni = "36222888",
                Telefono = "3512228888",
                Email = "intento.cambio@hairapp.local", // Debe ser ignorado para cuenta web
                FechaNacimiento = new DateOnly(1992, 1, 5)
            }, _fixture.AdminUserId);
            Assert.True(resEditWeb.Succeeded, resEditWeb.Message);

            var cWebDb = await ctx.Clientes.AsNoTracking().Include(c => c.Usuario).FirstAsync(c => c.Id == idCliWeb);
            Assert.Equal("tomas.web.p04@hairapp.local", cWebDb.Usuario!.Email);
            Assert.Equal("tomas.web.p04@hairapp.local", cWebDb.Usuario.UserName);
            Assert.Equal(hashOriginal, cWebDb.Usuario.PasswordHash);
            Assert.Equal("36222888", cWebDb.Usuario.Dni);
            Assert.Equal(new DateOnly(1992, 1, 5), cWebDb.FechaNacimiento);
            Assert.True(await ctx.Auditorias.AsNoTracking().AnyAsync(a => a.TipoAccion == "ModificacionCliente" && a.Descripcion!.Contains($"#{idCliWeb}")));
        }

        [Fact]
        public async Task Prueba05_BajaLogicaBloqueosReactivacionConcurrenciaEIntegracionTurnos()
        {
            using var scope = _fixture.CreateScope();
            var cliSvc = scope.ServiceProvider.GetRequiredService<ClienteService>();
            var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
            var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
            var turnoSvc = scope.ServiceProvider.GetRequiredService<TurnoService>();
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            // 1. Bloqueo de baja lógica por turno pendiente vencido (fecha pasada) sin resolver
            var resCli = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Elena",
                Apellido = "BajaP05",
                Dni = "37500100",
                Telefono = "3515001000"
            }, _fixture.AdminUserId);
            Assert.True(resCli.Succeeded);
            var idCli = resCli.Data!.Id;

            var turnoVencidoPend = new Turno
            {
                IdCliente = idCli,
                Fecha = hoy.AddDays(-4),
                Hora_Inicio = new TimeOnly(10, 0),
                Hora_Fin = new TimeOnly(10, 45),
                Estado = EstadosTurno.Confirmado
            };
            ctx.Turnos.Add(turnoVencidoPend);
            await ctx.SaveChangesAsync();

            var resBajaBloqVencido = await cliSvc.DarDeBajaAdministrativoAsync(idCli, _fixture.AdminUserId);
            Assert.False(resBajaBloqVencido.Succeeded);
            Assert.Single(resBajaBloqVencido.TurnosBloqueantes);
            Assert.True(resBajaBloqVencido.TurnosBloqueantes[0].EstaVencidoSinResolver);

            // Confirmar que el turno NO fue cancelado automáticamente
            var turnoCheck = await ctx.Turnos.AsNoTracking().FirstAsync(t => t.Id_Turno == turnoVencidoPend.Id_Turno);
            Assert.Equal(EstadosTurno.Confirmado, turnoCheck.Estado);

            // 2. Resolución a Ausente (estado final) -> ya permite baja lógica conservando historial
            var tTracked = await ctx.Turnos.FirstAsync(t => t.Id_Turno == turnoVencidoPend.Id_Turno);
            tTracked.Estado = EstadosTurno.Ausente;
            await ctx.SaveChangesAsync();

            var resBajaOk = await cliSvc.DarDeBajaAdministrativoAsync(idCli, _fixture.AdminUserId);
            Assert.True(resBajaOk.Succeeded, resBajaOk.Message);

            var cliInactDb = await ctx.Clientes.AsNoTracking().Include(c => c.Usuario).FirstAsync(c => c.Id == idCli);
            Assert.Equal(EstadosRegistro.Inactivo, cliInactDb.Usuario!.Estado);
            Assert.True(await ctx.Turnos.AsNoTracking().AnyAsync(t => t.Id_Turno == turnoVencidoPend.Id_Turno));
            Assert.True(await ctx.Auditorias.AsNoTracking().AnyAsync(a => a.TipoAccion == "BajaLogicaCliente" && a.Descripcion!.Contains($"#{idCli}")));

            // 3. Integración con Turnos: no se puede reservar con cliente inactivo, ni duplicar su DNI, ni contradecir DNI vs teléfono
            var srv = (await srvSvc.CrearConAsociacionesAsync(
                new Servicio
                {
                    Nombre = "Corte Integración P05",
                    Precio = 5000m,
                    Duracion = 30,
                    Descripcion = "Corte P05",
                    Estado = EstadosRegistro.Activo
                }, null, null, _fixture.AdminUserId)).Data!;

            var fechaFut = hoy.AddDays(5);
            var pelRes = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
            {
                Nombre = "Nico",
                Apellido = "P05",
                Dni = "34500500",
                Telefono = "3515005000",
                Email = "nico.p05@hairapp.local",
                Password = "HairAppPel#2026",
                ConfirmPassword = "HairAppPel#2026",
                Estado = EstadosRegistro.Activo,
                FechaContratacion = hoy.AddDays(-10),
                Comision = 30m,
                ServiciosIds = [srv.Id_servicio],
                AgendaFechaDesde = hoy,
                AgendaFechaHasta = hoy.AddDays(30),
                AgendaEstado = EstadosRegistro.Activo,
                Horarios = DiasSemanaIso.Todos.Select(d => new HorarioSemanalInputDto
                {
                    DiaSemana = d,
                    TipoTurno = TiposTurnoHorario.JornadaCompleta,
                    HoraInicio = new TimeOnly(8, 0),
                    HoraFin = new TimeOnly(20, 0)
                }).ToList()
            }, _fixture.AdminUserId);
            Assert.True(pelRes.Succeeded);
            var idPel = pelRes.Data!.Id;

            var resTurnoCliInactId = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                IdClienteExistente = idCli,
                Fecha = fechaFut,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = idPel }]
            }, _fixture.AdminUserId);
            Assert.False(resTurnoCliInactId.Succeeded);

            var resTurnoDniInact = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Elena",
                ClienteApellido = "Duplicado",
                ClienteDni = "37500100", // DNI de cliente inactivo
                Fecha = fechaFut,
                HoraInicio = new TimeOnly(10, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = idPel }]
            }, _fixture.AdminUserId);
            Assert.False(resTurnoDniInact.Succeeded);

            // 4. Reactivar cliente presencial -> vuelve a Activo sin acceso web y ya puede recibir turno
            var resReactPres = await cliSvc.ReactivarAdministrativoAsync(idCli, _fixture.AdminUserId);
            Assert.True(resReactPres.Succeeded, resReactPres.Message);
            var cliReactDb = await ctx.Clientes.AsNoTracking().Include(c => c.Usuario).FirstAsync(c => c.Id == idCli);
            Assert.Equal(EstadosRegistro.Activo, cliReactDb.Usuario!.Estado);
            Assert.Null(cliReactDb.Usuario.PasswordHash);
            Assert.Null(cliReactDb.Usuario.UserName);
            Assert.Equal(DateTimeOffset.MaxValue, cliReactDb.Usuario.LockoutEnd);
            Assert.True(await ctx.Auditorias.AsNoTracking().AnyAsync(a => a.TipoAccion == "ReactivacionCliente" && a.Descripcion!.Contains($"#{idCli}")));

            // Contradicción DNI vs teléfono sobre cliente activo con DNI 37500100 y teléfono 3515001000
            var resContradiccion = await turnoSvc.ReservarTurnoAsync(new TurnoCrearDto
            {
                ClienteNombre = "Elena",
                ClienteApellido = "BajaP05",
                ClienteDni = "99888777",
                ClienteTelefono = "351-500-1000",
                Fecha = fechaFut,
                HoraInicio = new TimeOnly(11, 0),
                Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = idPel }]
            }, _fixture.AdminUserId);
            Assert.False(resContradiccion.Succeeded);

            // 5. Reactivación de cuenta web respeta LockoutEnd independiente de seguridad Identity
            var lockIndep = DateTimeOffset.UtcNow.AddHours(6);
            var (_, idWebLock) = await CrearClienteWebSeedAsync(
                scope, "Marcos", "LockP05", "marcos.lock.p05@hairapp.local", "HairApp#2026",
                dni: "37500222", estado: EstadosRegistro.Activo, lockoutEnd: lockIndep);

            var bajaWeb = await cliSvc.DarDeBajaAdministrativoAsync(idWebLock, _fixture.AdminUserId);
            Assert.True(bajaWeb.Succeeded);
            var reactWeb = await cliSvc.ReactivarAdministrativoAsync(idWebLock, _fixture.AdminUserId);
            Assert.True(reactWeb.Succeeded);

            var webLockDb = await ctx.Clientes.AsNoTracking().Include(c => c.Usuario).FirstAsync(c => c.Id == idWebLock);
            Assert.Equal(EstadosRegistro.Activo, webLockDb.Usuario!.Estado);
            Assert.NotNull(webLockDb.Usuario.LockoutEnd);
            Assert.True(webLockDb.Usuario.LockoutEnd!.Value >= lockIndep.AddSeconds(-5));

            // 6. Concurrencia entre baja lógica y reserva de turno simultánea (pg_advisory_xact_lock)
            var resCliConc = await cliSvc.CrearAdministrativoAsync(new ClienteCrearDto
            {
                Nombre = "Concurrencia",
                Apellido = "P05",
                Dni = "37900900",
                Telefono = "3519009000"
            }, _fixture.AdminUserId);
            Assert.True(resCliConc.Succeeded);
            var idCliConc = resCliConc.Data!.Id;

            var tBaja = Task.Run(async () =>
            {
                using var s1 = _fixture.CreateScope();
                var cs1 = s1.ServiceProvider.GetRequiredService<ClienteService>();
                return await cs1.DarDeBajaAdministrativoAsync(idCliConc, _fixture.AdminUserId);
            });

            var tReserva = Task.Run(async () =>
            {
                using var s2 = _fixture.CreateScope();
                var ts2 = s2.ServiceProvider.GetRequiredService<TurnoService>();
                return await ts2.ReservarTurnoAsync(new TurnoCrearDto
                {
                    IdClienteExistente = idCliConc,
                    Fecha = fechaFut.AddDays(1),
                    HoraInicio = new TimeOnly(12, 0),
                    Asignaciones = [new AsignacionServicioPeluqueroDto { IdServicio = srv.Id_servicio, IdPeluquero = idPel }]
                }, _fixture.AdminUserId);
            });

            var rBajaConc = await tBaja;
            var rReservaConc = await tReserva;

            using var verifyScope = _fixture.CreateScope();
            var vCtx = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var cliFinal = await vCtx.Clientes.AsNoTracking().Include(c => c.Usuario).FirstAsync(c => c.Id == idCliConc);
            var cantTurnosPend = await vCtx.Turnos.AsNoTracking()
                .CountAsync(t => t.IdCliente == idCliConc && EstadosTurno.Activos.Contains(t.Estado));

            // Invariante estricto: nunca pueden quedar ambos exitosos a la vez (inactivo + turno pendiente activo)
            Assert.False(rBajaConc.Succeeded && rReservaConc.Succeeded);
            Assert.True(rBajaConc.Succeeded || rReservaConc.Succeeded);
            if (cliFinal.Usuario!.Estado == EstadosRegistro.Inactivo)
                Assert.Equal(0, cantTurnosPend);
            else
                Assert.Equal(1, cantTurnosPend);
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
                ApplicationName = typeof(ClientesController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            builder.Services.AddDbContext<ApplicationDbContext>(opt =>
                opt.UseNpgsql(ClienteDatabaseFixture.TestConnectionString));
            builder.Services.AddDefaultIdentity<Usuario>(o => o.SignIn.RequireConfirmedAccount = false)
                .AddRoles<Rol>()
                .AddEntityFrameworkStores<ApplicationDbContext>();
            builder.Services.ConfigureApplicationCookie(o =>
            {
                o.LoginPath = "/Identity/Account/Login";
                o.AccessDeniedPath = "/Identity/Account/AccessDenied";

                var prev = o.Events.OnValidatePrincipal;
                o.Events.OnValidatePrincipal = async context =>
                {
                    if (prev != null)
                        await prev(context);
                    else
                        await SecurityStampValidator.ValidatePrincipalAsync(context);

                    if (context.Principal?.Identity?.IsAuthenticated != true)
                        return;

                    var idClaim = context.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
                    if (!int.TryParse(idClaim, out var uid) || uid <= 0)
                    {
                        context.RejectPrincipal();
                        await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                        return;
                    }

                    var db = context.HttpContext.RequestServices.GetService<ApplicationDbContext>();
                    if (db == null)
                        return;

                    var estado = await db.Usuarios.AsNoTracking()
                        .Where(u => u.Id == uid)
                        .Select(u => u.Estado)
                        .FirstOrDefaultAsync();

                    if (!string.Equals(estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                    {
                        context.RejectPrincipal();
                        await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    }
                };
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
            builder.Services.AddScoped<LandingService>();
            builder.Services.AddControllersWithViews()
                .AddApplicationPart(typeof(ClientesController).Assembly);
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
        public async Task Prueba06_IntegracionHttpReal_AutorizacionSesionInvalidaYLoginInactivo()
        {
            await using var app = CrearServidorHttpPrueba();
            int idCliWeb;
            var hoy = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            using (var scope = app.Services.CreateScope())
            {
                var rolSvc = scope.ServiceProvider.GetRequiredService<RolService>();
                var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
                var pelSvc = scope.ServiceProvider.GetRequiredService<PeluqueroService>();
                var srvSvc = scope.ServiceProvider.GetRequiredService<ServicioService>();
                var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                var rolAdm = await rolSvc.ObtenerOCrearAsync(NombresRol.Administrador, "Administrador");
                var rolCli = await rolSvc.ObtenerOCrearAsync(NombresRol.Cliente, "Cliente");

                async Task EnsureUserAsync(string email, Rol rol, string estado = EstadosRegistro.Activo)
                {
                    if (await userMgr.FindByEmailAsync(email) != null) return;
                    var u = new Usuario
                    {
                        UserName = email,
                        Email = email,
                        Nombre = rol.Name ?? "User",
                        Apellido = "HttpP06",
                        IdRol = rol.Id,
                        Estado = estado,
                        EmailConfirmed = true
                    };
                    var cr = await userMgr.CreateAsync(u, "HairAppTest#2026");
                    Assert.True(cr.Succeeded);
                }

                await EnsureUserAsync("adm.p06@hairapp.local", rolAdm, EstadosRegistro.Activo);
                await EnsureUserAsync("adm.inact.p06@hairapp.local", rolAdm, EstadosRegistro.Inactivo);

                var uCliWeb = new Usuario
                {
                    UserName = "cli.web.p06@hairapp.local",
                    Email = "cli.web.p06@hairapp.local",
                    Nombre = "Camila",
                    Apellido = "WebHttpP06",
                    Dni = "39555666",
                    Telefono = "3515556666",
                    IdRol = rolCli.Id,
                    Estado = EstadosRegistro.Activo,
                    EmailConfirmed = true
                };
                Assert.True((await userMgr.CreateAsync(uCliWeb, "HairAppTest#2026")).Succeeded);
                var cliEntity = new Cliente { IdUsuario = uCliWeb.Id };
                ctx.Clientes.Add(cliEntity);
                await ctx.SaveChangesAsync();
                idCliWeb = cliEntity.Id;

                var srv = (await srvSvc.CrearConAsociacionesAsync(
                    new Servicio
                    {
                        Nombre = "Lavado Http P06",
                        Precio = 3000m,
                        Duracion = 20,
                        Descripcion = "Lavado P06",
                        Estado = EstadosRegistro.Activo
                    }, null, null, _fixture.AdminUserId)).Data!;

                var pel = await pelSvc.CrearPeluqueroAsync(new PeluqueroCrearDto
                {
                    Nombre = "Leo",
                    Apellido = "HttpP06",
                    Dni = "39111222",
                    Telefono = "3511112222",
                    Email = "pel.p06@hairapp.local",
                    Password = "HairAppTest#2026",
                    ConfirmPassword = "HairAppTest#2026",
                    Estado = EstadosRegistro.Activo,
                    FechaContratacion = hoy,
                    Comision = 25m,
                    ServiciosIds = [srv.Id_servicio],
                    AgendaFechaDesde = hoy,
                    AgendaFechaHasta = hoy.AddDays(10),
                    AgendaEstado = EstadosRegistro.Activo,
                    Horarios = [new HorarioSemanalInputDto { DiaSemana = 1, TipoTurno = TiposTurnoHorario.Maniana, HoraInicio = new TimeOnly(9, 0), HoraFin = new TimeOnly(12, 0) }]
                }, _fixture.AdminUserId);
                Assert.True(pel.Succeeded);
            }

            await app.StartAsync();
            try
            {
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

                // 1. Anónimo -> Login
                using (var anonClient = CrearClienteHttp(address))
                {
                    var rAnon = await anonClient.GetAsync("/Clientes");
                    Assert.Equal(HttpStatusCode.Redirect, rAnon.StatusCode);
                    Assert.Contains("/Identity/Account/Login", rAnon.Headers.Location?.ToString());
                }

                // 1b. Administrador inactivo -> denegado al acceder al módulo de Clientes
                using (var inactAdmClient = CrearClienteHttp(address))
                {
                    await LoginHttpAsync(inactAdmClient, "adm.inact.p06@hairapp.local", "HairAppTest#2026");
                    var rInactCli = await inactAdmClient.GetAsync("/Clientes");
                    Assert.Equal(HttpStatusCode.Redirect, rInactCli.StatusCode);
                    var loc = rInactCli.Headers.Location?.ToString() ?? string.Empty;
                    Assert.True(
                        loc.Contains("AccessDenied", StringComparison.OrdinalIgnoreCase) ||
                        loc.Contains("/Identity/Account/Login", StringComparison.OrdinalIgnoreCase),
                        $"Destino inesperado: {loc}");
                }

                // 2. Peluquero -> AccessDenied y enlace Clientes oculto
                using (var pelClient = CrearClienteHttp(address))
                {
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginHttpAsync(pelClient, "pel.p06@hairapp.local", "HairAppTest#2026")).StatusCode);
                    var rPel = await pelClient.GetAsync("/Clientes");
                    Assert.Equal(HttpStatusCode.Redirect, rPel.StatusCode);
                    Assert.Contains("AccessDenied", rPel.Headers.Location?.ToString());

                    var perfilHtml = await (await pelClient.GetAsync("/Peluqueros/MiPerfil")).Content.ReadAsStringAsync();
                    Assert.DoesNotContain("href=\"/Clientes\"", perfilHtml, StringComparison.OrdinalIgnoreCase);
                }

                // 3. Cliente web activo: inicia sesión, denegado en /Home/Index y /Clientes; navega seguro en /Landing/Index sin menú Clientes
                var cliWebClient = CrearClienteHttp(address);
                using (cliWebClient)
                {
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginHttpAsync(cliWebClient, "cli.web.p06@hairapp.local", "HairAppTest#2026")).StatusCode);
                    var rHomeAntes = await cliWebClient.GetAsync("/Home/Index");
                    Assert.Equal(HttpStatusCode.Redirect, rHomeAntes.StatusCode);
                    Assert.Contains("AccessDenied", rHomeAntes.Headers.Location?.ToString());

                    var rLandingAntes = await cliWebClient.GetAsync("/Landing/Index");
                    Assert.Equal(HttpStatusCode.OK, rLandingAntes.StatusCode);
                    var landingHtml = await rLandingAntes.Content.ReadAsStringAsync();
                    Assert.DoesNotContain("href=\"/Clientes\"", landingHtml, StringComparison.OrdinalIgnoreCase);

                    var rCliPanel = await cliWebClient.GetAsync("/Clientes");
                    Assert.Equal(HttpStatusCode.Redirect, rCliPanel.StatusCode);
                    Assert.Contains("AccessDenied", rCliPanel.Headers.Location?.ToString());

                    // 4. Administrador activo accede al módulo, crea cliente presencial y da de baja al cliente web
                    using var admClient = CrearClienteHttp(address);
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginHttpAsync(admClient, "adm.p06@hairapp.local", "HairAppTest#2026")).StatusCode);

                    var idxGet = await admClient.GetAsync("/Clientes");
                    Assert.Equal(HttpStatusCode.OK, idxGet.StatusCode);
                    var idxHtml = await idxGet.Content.ReadAsStringAsync();
                    Assert.Contains("Gestión de Clientes", idxHtml);
                    Assert.DoesNotContain("Eliminar cliente", idxHtml);

                    // Verificar alta, detalles, edición y pantalla de baja lógica HTTP
                    var crGet = await admClient.GetAsync("/Clientes/Create");
                    Assert.Equal(HttpStatusCode.OK, crGet.StatusCode);
                    var tokenCr = ExtraerTokenAntiforgery(await crGet.Content.ReadAsStringAsync());
                    var crPost = await admClient.PostAsync("/Clientes/Create", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenCr,
                        ["Nombre"] = "Sofía",
                        ["Apellido"] = "VistaHttpP06",
                        ["Dni"] = "39777888",
                        ["Telefono"] = "3517778888",
                        ["FechaNacimiento"] = "1995-05-10"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, crPost.StatusCode);
                    var detLoc = crPost.Headers.Location?.ToString();
                    Assert.NotNull(detLoc);

                    var detGet = await admClient.GetAsync(detLoc!);
                    Assert.Equal(HttpStatusCode.OK, detGet.StatusCode);
                    var detHtml = WebUtility.HtmlDecode(await detGet.Content.ReadAsStringAsync());
                    Assert.Contains("Sofía VistaHttpP06", detHtml);

                    var matchId = Regex.Match(detLoc!, @"/Clientes/Details/(\d+)");
                    Assert.True(matchId.Success);
                    var idWalkHttp = int.Parse(matchId.Groups[1].Value);

                    var edGet = await admClient.GetAsync($"/Clientes/Edit/{idWalkHttp}");
                    Assert.Equal(HttpStatusCode.OK, edGet.StatusCode);
                    var tokenEd = ExtraerTokenAntiforgery(await edGet.Content.ReadAsStringAsync());
                    var edPost = await admClient.PostAsync($"/Clientes/Edit/{idWalkHttp}", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenEd,
                        ["Id"] = idWalkHttp.ToString(),
                        ["Nombre"] = "Sofía Editada",
                        ["Apellido"] = "VistaHttpP06",
                        ["Dni"] = "39777888",
                        ["Telefono"] = "3517778888",
                        ["FechaNacimiento"] = "1995-05-10"
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, edPost.StatusCode);

                    var delGet = await admClient.GetAsync($"/Clientes/Delete/{idWalkHttp}");
                    Assert.Equal(HttpStatusCode.OK, delGet.StatusCode);
                    Assert.Contains("Dar de baja cliente", await delGet.Content.ReadAsStringAsync());

                    var tokenAdm = ExtraerTokenAntiforgery(idxHtml);
                    var bajaPost = await admClient.PostAsync("/Clientes/DarDeBaja", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenAdm,
                        ["id"] = idCliWeb.ToString()
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, bajaPost.StatusCode);

                    // 5. Sesión activa del cliente web dado de baja queda invalidada inmediatamente
                    var rHomeDespuesBaja = await cliWebClient.GetAsync("/Home/Index");
                    Assert.Equal(HttpStatusCode.Redirect, rHomeDespuesBaja.StatusCode);
                    Assert.Contains("/Identity/Account/Login", rHomeDespuesBaja.Headers.Location?.ToString());

                    // 6. Nuevo intento de login del cliente web inactivo es rechazado con mensaje claro
                    using var cliReintento = CrearClienteHttp(address);
                    var loginInact = await LoginHttpAsync(cliReintento, "cli.web.p06@hairapp.local", "HairAppTest#2026");
                    Assert.Equal(HttpStatusCode.OK, loginInact.StatusCode);
                    Assert.Contains("Su cuenta se encuentra inactiva", await loginInact.Content.ReadAsStringAsync());

                    // 7. Reactivación por Admin -> cliente web vuelve a poder iniciar sesión
                    var idxInactGet = await admClient.GetAsync("/Clientes?Estado=inactivos");
                    var tokenReact = ExtraerTokenAntiforgery(await idxInactGet.Content.ReadAsStringAsync());
                    var reactPost = await admClient.PostAsync("/Clientes/Reactivar", new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = tokenReact,
                        ["id"] = idCliWeb.ToString()
                    }));
                    Assert.Equal(HttpStatusCode.Redirect, reactPost.StatusCode);

                    using var cliReactClient = CrearClienteHttp(address);
                    Assert.Equal(HttpStatusCode.Redirect, (await LoginHttpAsync(cliReactClient, "cli.web.p06@hairapp.local", "HairAppTest#2026")).StatusCode);
                    Assert.Equal(HttpStatusCode.OK, (await cliReactClient.GetAsync("/Landing/Index")).StatusCode);
                    var rHomeReact = await cliReactClient.GetAsync("/Home/Index");
                    Assert.Equal(HttpStatusCode.Redirect, rHomeReact.StatusCode);
                    Assert.Contains("AccessDenied", rHomeReact.Headers.Location?.ToString());
                }
            }
            finally
            {
                await app.StopAsync();
            }
        }
    }
}
