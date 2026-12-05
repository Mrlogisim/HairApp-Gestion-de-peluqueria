using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HairApp.Controllers
{
    [AllowAnonymous]
    public class LandingController : Controller
    {
        private readonly LandingService _landingService;

        public LandingController(LandingService landingService)
        {
            _landingService = landingService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var vm = await _landingService.ObtenerDatosLandingAsync(User);
            if (TempData["LandingInfo"] is string msg && !string.IsNullOrWhiteSpace(msg))
            {
                vm.MensajeInformativo = msg;
            }
            return View(vm);
        }
    }
}
