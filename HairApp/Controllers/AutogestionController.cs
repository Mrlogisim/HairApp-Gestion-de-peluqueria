using HairApp.Models;
using HairApp.Models.ViewModels;
using HairApp.Security;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace HairApp.Controllers
{
    [Authorize(Policy = PoliticasAutogestion.PolicyAutogestionCliente)]
    public class AutogestionController : Controller
    {
        private readonly AutogestionClienteService _autogestionService;
        private readonly AutogestionCuentaService _cuentaService;
        private readonly TurnoService _turnoService;
        private readonly ResenaService _resenaService;
        private readonly UserManager<Usuario> _userManager;
        private readonly SignInManager<Usuario> _signInManager;

        public AutogestionController(
            AutogestionClienteService autogestionService,
            AutogestionCuentaService cuentaService,
            TurnoService turnoService,
            ResenaService resenaService,
            UserManager<Usuario> userManager,
            SignInManager<Usuario> signInManager)
        {
            _autogestionService = autogestionService;
            _cuentaService = cuentaService;
            _turnoService = turnoService;
            _resenaService = resenaService;
            _userManager = userManager;
            _signInManager = signInManager;
        }

        private int? ObtenerUsuarioId()
        {
            var raw = _userManager.GetUserId(User);
            return int.TryParse(raw, out var id) && id > 0 ? id : null;
        }

        private async Task<ClienteContextoAutenticadoVm?> ObtenerContextoAsync()
        {
            var idUsuario = ObtenerUsuarioId();
            if (!idUsuario.HasValue)
                return null;

            var ctx = await _autogestionService.ObtenerContextoClienteAsync(idUsuario.Value);
            if (ctx != null)
            {
                ViewData["ClienteContexto"] = ctx;
            }
            return ctx;
        }

        private void CargarErroresServicio(ServiceResult resultado, string? prefix = null)
        {
            if (resultado.FieldErrors.Count > 0)
            {
                foreach (var kv in resultado.FieldErrors)
                {
                    var key = string.IsNullOrEmpty(prefix) || string.IsNullOrEmpty(kv.Key)
                        ? kv.Key
                        : $"{prefix}.{kv.Key}";
                    ModelState.AddModelError(key, kv.Value);
                }
            }

            if (!string.IsNullOrWhiteSpace(resultado.Message))
            {
                ModelState.AddModelError(string.Empty, resultado.Message);
            }
        }

        private string PrimerErrorModelState(string fallback) =>
            ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? fallback;

        // ==================================================================
        // Dashboard del cliente
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var vm = await _autogestionService.ObtenerDashboardAsync(ctx.IdUsuario);
            if (vm == null)
                return Forbid();

            return View(vm);
        }

        // ==================================================================
        // Perfil personal (UC-14 / UC-21)
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> MiPerfil()
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var vm = await _autogestionService.ObtenerPerfilAsync(ctx.IdUsuario);
            if (vm == null)
                return Forbid();

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> EditarPerfil()
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var vm = await _autogestionService.ObtenerPerfilAsync(ctx.IdUsuario);
            if (vm == null)
                return Forbid();

            return View(vm.Editar);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditarPerfil(AutogestionEditarPerfilDto dto)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            if (!ModelState.IsValid)
                return View(dto);

            var res = await _autogestionService.ActualizarPerfilAsync(ctx.IdUsuario, dto);
            if (!res.Succeeded)
            {
                CargarErroresServicio(res);
                return View(dto);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(MiPerfil));
        }

        // ==================================================================
        // Reservar y Modificar Turnos (UC-15, UC-16, UC-18)
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> ReservarTurno(int? idPromocion = null)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var vm = await _autogestionService.PrepararReservaClienteAsync(ctx.IdUsuario);
            if (vm == null)
                return Forbid();

            if (idPromocion.HasValue && idPromocion.Value > 0)
            {
                vm.InputCrear.IdPromocionSeleccionada = idPromocion.Value;
            }

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReservarTurno([Bind(Prefix = "InputCrear")] AutogestionReservaTurnoDto dto)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            if (!ModelState.IsValid)
            {
                var vmErr = await ReconstruirPaginaReservaAsync(ctx, dto);
                return View(vmErr);
            }

            var res = await _turnoService.ReservarTurnoClienteAsync(dto, ctx.IdUsuario, ctx.IdCliente);
            if (!res.Succeeded || res.Data == null)
            {
                ModelState.AddModelError(string.Empty, res.Message);
                var vmErr = await ReconstruirPaginaReservaAsync(ctx, dto);
                return View(vmErr);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(DetalleTurno), new { id = res.Data.Id_Turno });
        }

        private async Task<AutogestionReservaPaginaVm> ReconstruirPaginaReservaAsync(
            ClienteContextoAutenticadoVm ctx,
            AutogestionReservaTurnoDto dto)
        {
            var vm = await _autogestionService.PrepararReservaClienteAsync(ctx.IdUsuario)
                ?? new AutogestionReservaPaginaVm { Cliente = ctx };

            vm.EsEdicion = false;
            vm.InputCrear = dto;
            vm.TieneHoraInicioDefinida = dto.HoraInicio != default;
            vm.CatalogoInicial = await _turnoService.ConsultarCatalogoServiciosClienteAsync(new ServicioDisponibilidadRequestDto
            {
                Fecha = dto.Fecha == default ? null : dto.Fecha,
                HoraInicio = dto.HoraInicio == default ? null : dto.HoraInicio,
                AsignacionesSeleccionadas = dto.Asignaciones ?? new()
            });

            if (dto.Fecha != default && dto.Asignaciones != null && dto.Asignaciones.Any(a => a.IdServicio > 0))
            {
                vm.SimulacionInicial = await _turnoService.SimularReservaClienteAsync(new TurnoSimulacionRequestDto
                {
                    Fecha = dto.Fecha,
                    HoraInicio = dto.HoraInicio == default ? null : dto.HoraInicio,
                    IdPromocionSeleccionada = dto.IdPromocionSeleccionada,
                    Asignaciones = dto.Asignaciones
                }, ctx.IdCliente);
            }

            return vm;
        }

        [HttpGet]
        public async Task<IActionResult> ModificarTurno(int id)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var vm = await _autogestionService.PrepararEdicionClienteAsync(ctx.IdUsuario, id);
            if (vm == null)
            {
                var propio = await _autogestionService.ObtenerDetalleTurnoAsync(ctx.IdUsuario, id);
                if (propio == null)
                    return NotFound();

                TempData["Error"] = "Solo podés modificar tus turnos futuros en estado Reservado.";
                return RedirectToAction(nameof(DetalleTurno), new { id });
            }

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ModificarTurno([Bind(Prefix = "InputEditar")] AutogestionModificarTurnoDto dto)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            if (!ModelState.IsValid)
            {
                var vmErr = await ReconstruirPaginaEdicionAsync(ctx, dto);
                if (vmErr == null)
                    return NotFound();
                return View(vmErr);
            }

            var res = await _turnoService.ModificarTurnoClienteAsync(dto, ctx.IdUsuario, ctx.IdCliente);
            if (!res.Succeeded || res.Data == null)
            {
                ModelState.AddModelError(string.Empty, res.Message);
                var vmErr = await ReconstruirPaginaEdicionAsync(ctx, dto);
                if (vmErr == null)
                {
                    TempData["Error"] = res.Message;
                    return RedirectToAction(nameof(MisTurnos));
                }
                return View(vmErr);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(DetalleTurno), new { id = res.Data.Id_Turno });
        }

        private async Task<AutogestionReservaPaginaVm?> ReconstruirPaginaEdicionAsync(
            ClienteContextoAutenticadoVm ctx,
            AutogestionModificarTurnoDto dto)
        {
            var vm = await _autogestionService.PrepararEdicionClienteAsync(ctx.IdUsuario, dto.IdTurno);
            if (vm == null)
                return null;

            vm.EsEdicion = true;
            vm.InputEditar = dto;
            vm.TieneHoraInicioDefinida = dto.HoraInicio != default;
            vm.CatalogoInicial = await _turnoService.ConsultarCatalogoServiciosClienteAsync(new ServicioDisponibilidadRequestDto
            {
                IdTurnoExcluir = dto.IdTurno,
                Fecha = dto.Fecha == default ? null : dto.Fecha,
                HoraInicio = dto.HoraInicio == default ? null : dto.HoraInicio,
                AsignacionesSeleccionadas = dto.Asignaciones ?? new()
            });

            if (dto.Fecha != default && dto.Asignaciones != null && dto.Asignaciones.Any(a => a.IdServicio > 0))
            {
                vm.SimulacionInicial = await _turnoService.SimularReservaClienteAsync(new TurnoSimulacionRequestDto
                {
                    IdTurnoExcluir = dto.IdTurno,
                    Fecha = dto.Fecha,
                    HoraInicio = dto.HoraInicio == default ? null : dto.HoraInicio,
                    IdPromocionSeleccionada = dto.IdPromocionSeleccionada,
                    Asignaciones = dto.Asignaciones
                }, ctx.IdCliente);
            }

            return vm;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelarTurno(int id, string? motivo, string? returnUrl = null)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var res = await _turnoService.CancelarTurnoClienteAsync(id, ctx.IdUsuario, ctx.IdCliente, motivo);
            if (!res.Succeeded)
                TempData["Error"] = res.Message;
            else
                TempData["Success"] = res.Message;

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);

            return RedirectToAction(nameof(DetalleTurno), new { id });
        }

        // ==================================================================
        // Consultas de Turnos, Calendario, Detalle, Historial, Promociones
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> MisTurnos([FromQuery] AutogestionTurnoFiltroDto? filtro)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var vm = await _autogestionService.ObtenerMisTurnosAsync(ctx.IdUsuario, filtro);
            if (vm == null)
                return Forbid();

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Calendario(int? anio = null, int? mes = null)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var hoyLocal = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var y = anio is >= 2020 and <= 2100 ? anio.Value : hoyLocal.Year;
            var m = mes is >= 1 and <= 12 ? mes.Value : hoyLocal.Month;

            var eventos = await _autogestionService.ObtenerEventosCalendarioAsync(ctx.IdUsuario, y, m);
            ViewData["CalendarioAnio"] = y;
            ViewData["CalendarioMes"] = m;
            return View(eventos);
        }

        [HttpGet]
        public async Task<IActionResult> EventosCalendario(int anio, int mes)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var hoyLocal = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var y = anio is >= 2020 and <= 2100 ? anio : hoyLocal.Year;
            var m = mes is >= 1 and <= 12 ? mes : hoyLocal.Month;

            var eventos = await _autogestionService.ObtenerEventosCalendarioAsync(ctx.IdUsuario, y, m);
            return Json(eventos);
        }

        [HttpGet]
        public async Task<IActionResult> DetalleTurno(int id)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var vm = await _autogestionService.ObtenerDetalleTurnoAsync(ctx.IdUsuario, id);
            if (vm == null)
                return NotFound();

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Historial()
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var items = await _autogestionService.ObtenerHistorialServiciosAsync(ctx.IdUsuario);
            return View(items);
        }

        [HttpGet]
        public async Task<IActionResult> MisPromociones()
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var vm = await _autogestionService.ObtenerMisPromocionesAsync(ctx.IdUsuario);
            if (vm == null)
                return Forbid();

            return View(vm);
        }

        // ==================================================================
        // Reseñas (UC-20)
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> MisResenas(int? idTurno = null)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var vm = await _resenaService.ObtenerMisResenasAsync(ctx.IdCliente, idTurno);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearResena([Bind(Prefix = "Input")] CrearResenaDto dto)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            if (!ModelState.IsValid)
            {
                var vmErr = await _resenaService.ObtenerMisResenasAsync(ctx.IdCliente, dto?.IdTurno);
                vmErr.Input = dto ?? new CrearResenaDto();
                return View(nameof(MisResenas), vmErr);
            }

            var res = await _resenaService.CrearResenaAsync(dto, ctx.IdUsuario, ctx.IdCliente);
            if (!res.Succeeded)
            {
                CargarErroresServicio(res, prefix: "Input");
                var vmErr = await _resenaService.ObtenerMisResenasAsync(ctx.IdCliente, dto.IdTurno);
                vmErr.Input = dto;
                return View(nameof(MisResenas), vmErr);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(MisResenas));
        }

        // ==================================================================
        // Configuración de cuenta, cambio de correo/contraseña y baja (UC-21..23)
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> ConfiguracionCuenta()
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var vm = await _autogestionService.ObtenerConfiguracionCuentaAsync(ctx.IdUsuario);
            if (vm == null)
                return Forbid();

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SolicitarCambioCorreo([Bind(Prefix = "CambioCorreo")] AutogestionSolicitarCambioCorreoDto dto)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Revisá los datos ingresados para cambiar tu correo.");
                return RedirectToAction(nameof(ConfiguracionCuenta));
            }

            var res = await _autogestionService.SolicitarCambioCorreoAsync(
                ctx.IdUsuario,
                dto,
                (userId, email, code) => Url.Action(
                    nameof(ConfirmarCambioCorreo),
                    "Autogestion",
                    new { userId, email, code },
                    Request.Scheme) ?? string.Empty);

            if (!res.Succeeded)
                TempData["Error"] = res.Message;
            else
                TempData["Success"] = res.Message;

            return RedirectToAction(nameof(ConfiguracionCuenta));
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> ConfirmarCambioCorreo(int userId, string email, string code)
        {
            var res = await _autogestionService.ConfirmarCambioCorreoAsync(userId, email, code);
            if (res.Succeeded && User.Identity?.IsAuthenticated == true && ObtenerUsuarioId() == userId)
            {
                var u = await _userManager.FindByIdAsync(userId.ToString());
                if (u != null)
                {
                    await _signInManager.RefreshSignInAsync(u);
                }
            }

            ViewData["CambioCorreoExitoso"] = res.Succeeded;
            ViewData["CambioCorreoMensaje"] = res.Message;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CambiarContrasena([Bind(Prefix = "CambioPassword")] AutogestionCambiarContrasenaDto dto)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Revisá los datos ingresados para cambiar tu contraseña.");
                return RedirectToAction(nameof(ConfiguracionCuenta));
            }

            var res = await _autogestionService.CambiarContrasenaAsync(ctx.IdUsuario, dto);
            if (!res.Succeeded)
            {
                TempData["Error"] = res.Message;
                return RedirectToAction(nameof(ConfiguracionCuenta));
            }

            var user = await _userManager.FindByIdAsync(ctx.IdUsuario.ToString());
            if (user != null)
            {
                await _signInManager.RefreshSignInAsync(user);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(ConfiguracionCuenta));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DarDeBajaCuenta([Bind(Prefix = "BajaVoluntaria")] AutogestionBajaVoluntariaDto dto)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            if (!dto.ConfirmacionExpresa)
            {
                TempData["Error"] = "Debés confirmar expresamente que comprendés los efectos de la baja voluntaria de tu cuenta.";
                return RedirectToAction(nameof(ConfiguracionCuenta));
            }

            if (string.IsNullOrWhiteSpace(dto.PasswordActual))
            {
                TempData["Error"] = "Ingresá tu contraseña actual para confirmar la baja.";
                return RedirectToAction(nameof(ConfiguracionCuenta));
            }

            var res = await _cuentaService.DarDeBajaVoluntariaAsync(ctx.IdUsuario, dto.PasswordActual, dto.Motivo);
            if (!res.Succeeded)
            {
                TempData["Error"] = res.Message;
                return RedirectToAction(nameof(ConfiguracionCuenta));
            }

            await _signInManager.SignOutAsync();
            TempData["LandingInfo"] = res.Message;
            return RedirectToAction("Index", "Landing");
        }

        // ==================================================================
        // Endpoints JSON para reserva y edición dinámica
        // ==================================================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CatalogoServiciosDisponibilidad([FromBody] ServicioDisponibilidadRequestDto? dto)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var cat = await _turnoService.ConsultarCatalogoServiciosClienteAsync(dto ?? new ServicioDisponibilidadRequestDto());
            return Json(cat);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HorariosDisponibles([FromBody] AutogestionHorariosRequestDto? dto)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            if (dto == null || dto.Fecha == default || dto.Asignaciones == null || dto.Asignaciones.Count == 0)
                return Json(Array.Empty<HorarioDisponibleSlotVm>());

            var slots = await _turnoService.ObtenerHorariosDisponiblesClienteAsync(
                dto.Fecha,
                dto.Asignaciones,
                ctx.IdCliente,
                dto.IdTurnoExcluir);
            return Json(slots);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SimularReserva([FromBody] TurnoSimulacionRequestDto? dto)
        {
            var ctx = await ObtenerContextoAsync();
            if (ctx == null)
                return Forbid();

            var sim = await _turnoService.SimularReservaClienteAsync(
                dto ?? new TurnoSimulacionRequestDto(),
                ctx.IdCliente);
            return Json(sim);
        }
    }

    public class AutogestionHorariosRequestDto
    {
        public DateOnly Fecha { get; set; }
        public int? IdTurnoExcluir { get; set; }
        public List<AsignacionServicioPeluqueroDto> Asignaciones { get; set; } = new();
    }
}
