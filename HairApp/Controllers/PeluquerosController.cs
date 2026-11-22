using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HairApp.Controllers
{
    [Authorize]
    public class PeluquerosController : Controller
    {
        private readonly PeluqueroService _peluqueroService;

        public PeluquerosController(PeluqueroService peluqueroService)
        {
            _peluqueroService = peluqueroService;
        }

        // GET: Peluqueros (con paginación y búsqueda)
        public async Task<IActionResult> Index(string search, int pagina = 1, int cantidadPorPagina = 10, bool? activo = null)
        {
            try
            {
                // Obtener datos paginados
                var (peluqueros, totalCount, totalPages) = await _peluqueroService.ObtenerPaginadosAsync(
                    pagina, cantidadPorPagina, search, activo);

                // Pasar datos a la vista
                ViewBag.PaginaActual = pagina;
                ViewBag.TotalPaginas = totalPages;
                ViewBag.TotalRegistros = totalCount;
                ViewBag.CantidadPorPagina = cantidadPorPagina;
                ViewBag.Search = search;
                ViewBag.ActivoFiltro = activo;

                // Calcular rangos para mostrar
                ViewBag.RegistroInicio = totalCount == 0 ? 0 : ((pagina - 1) * cantidadPorPagina) + 1;
                ViewBag.RegistroFin = Math.Min(pagina * cantidadPorPagina, totalCount);

                return View(peluqueros);
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error al cargar los peluqueros: " + ex.Message;
                return View(new List<Peluquero>());
            }
        }

        // GET: Peluqueros/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                TempData["Error"] = "ID de peluquero no especificado";
                return RedirectToAction(nameof(Index));
            }

            var peluquero = await _peluqueroService.ObtenerPorIdAsync(id.Value);
            if (peluquero == null)
            {
                TempData["Error"] = "Peluquero no encontrado";
                return RedirectToAction(nameof(Index));
            }

            return View(peluquero);
        }

     

        // POST: Peluqueros/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Peluquero peluquero)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    TempData["Error"] = "Verifique los datos ingresados.";
                    return RedirectToAction(nameof(Index));
                }

                // Validar unicidad de teléfono
                if (await _peluqueroService.ExisteTelefonoAsync(peluquero.Telefono))
                {
                    ModelState.AddModelError("Telefono", "Ya existe un peluquero con este teléfono.");
                    return RedirectToAction(nameof(Index));
                }

                // Validar unicidad de email (si se proporcionó)
                if (!string.IsNullOrEmpty(peluquero.Email) &&
                    await _peluqueroService.ExisteEmailAsync(peluquero.Email))
                {
                    ModelState.AddModelError("Email", "Ya existe un peluquero con este email.");
                    return RedirectToAction(nameof(Index));
                }

                await _peluqueroService.CrearAsync(peluquero);
                TempData["Success"] = "Peluquero creado correctamente";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error al crear el peluquero: " + ex.Message;
                return View(peluquero);
            }
        }

        // GET: Peluqueros/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                TempData["Error"] = "ID de peluquero no especificado";
                return RedirectToAction(nameof(Index));
            }

            var peluquero = await _peluqueroService.ObtenerPorIdAsync(id.Value);
            if (peluquero == null)
            {
                TempData["Error"] = "Peluquero no encontrado";
                return RedirectToAction(nameof(Index));
            }

            return View(peluquero);
        }

        // POST: Peluqueros/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Peluquero peluquero)
        {
            if (id != peluquero.Id)
            {
                TempData["Error"] = "El ID del peluquero no coincide";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                if (!ModelState.IsValid)
                {
                    TempData["Error"] = "Datos inválidos. Corrija e intente nuevamente.";
                    return View(peluquero);
                }

                // Validar unicidad de teléfono (excluyendo el actual)
                if (await _peluqueroService.ExisteTelefonoAsync(peluquero.Telefono, id))
                {
                    ModelState.AddModelError("Telefono", "Ya existe otro peluquero con este teléfono.");
                    return View(peluquero);
                }

                // Validar unicidad de email (si se proporcionó)
                if (!string.IsNullOrEmpty(peluquero.Email) &&
                    await _peluqueroService.ExisteEmailAsync(peluquero.Email, id))
                {
                    ModelState.AddModelError("Email", "Ya existe otro peluquero con este email.");
                    return View(peluquero);
                }

                await _peluqueroService.ActualizarAsync(peluquero);
                TempData["Success"] = "Peluquero actualizado correctamente";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error al actualizar el peluquero: " + ex.Message;
                return View(peluquero);
            }
        }

        // GET: Peluqueros/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                TempData["Error"] = "ID de peluquero no especificado";
                return RedirectToAction(nameof(Index));
            }

            var peluquero = await _peluqueroService.ObtenerPorIdAsync(id.Value);
            if (peluquero == null)
            {
                TempData["Error"] = "Peluquero no encontrado";
                return RedirectToAction(nameof(Index));
            }

            return View(peluquero);
        }

        // POST: Peluqueros/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            try
            {
                var peluquero = await _peluqueroService.ObtenerPorIdAsync(id);
                if (peluquero == null)
                {
                    TempData["Error"] = "Peluquero no encontrado";
                    return RedirectToAction(nameof(Index));
                }

                await _peluqueroService.EliminarAsync(id);
                TempData["Success"] = "Peluquero eliminado exitosamente";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error al eliminar el peluquero: " + ex.Message;
                return RedirectToAction(nameof(Index));
            }
        }

        // POST: Peluqueros/CambiarEstado/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CambiarEstado(int id, bool activo)
        {
            try
            {
                await _peluqueroService.CambiarEstadoAsync(id, activo);

                var estado = activo ? "activado" : "desactivado";
                TempData["Success"] = $"Peluquero {estado} correctamente";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error al cambiar el estado del peluquero: " + ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        // GET: Peluqueros/VerificarTelefono
        public async Task<JsonResult> VerificarTelefono(string telefono, int id = 0)
        {
            try
            {
                var existe = await _peluqueroService.ExisteTelefonoAsync(telefono, id);
                return Json(new { existe = existe });
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        // GET: Peluqueros/VerificarEmail
        public async Task<JsonResult> VerificarEmail(string email, int id = 0)
        {
            try
            {
                var existe = await _peluqueroService.ExisteEmailAsync(email, id);
                return Json(new { existe = existe });
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }
    }
}
