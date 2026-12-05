using System.Security.Claims;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.Options;
using HairApp.Security;
using HairApp.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;


var builder = WebApplication.CreateBuilder(args);

// Código duplicado:
// builder.Services.AddControllersWithViews();


// NUEVO: Implementación de autenticación obligatoria
//builder.Services.AddAuthentication(options =>
//{
//    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
//    options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
//})
//.AddCookie(options => // Este método configura el esquema de autenticación basado en cookies.
//                      // Aquí defines cómo se manejarán las cookies de autenticación.
//{
//    // LoginPath: Especifica la ruta a la que se redirigirá al usuario cuando intente acceder a una página protegida sin estar autenticado.
//    // LogoutPath: Define la ruta que se utilizará para cerrar sesión. 
//    options.LoginPath = "/Identity/Account/Login"; 
//    options.LogoutPath = "/Identity/Account/Logout";
//});


// Con esto puedo ver los cambios con solo actualizar la pagina
builder.Services.AddRazorPages().AddRazorRuntimeCompilation(); 

// Configurar EF Core con PostgreSQL
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.Configure<AutogestionClientesOptions>(
    builder.Configuration.GetSection(AutogestionClientesOptions.SectionName));
builder.Services.Configure<SmtpOptions>(
    builder.Configuration.GetSection(SmtpOptions.SectionName));

// Configurar Identity (usuarios, roles, etc.)
// Identity unificado: Usuario (IdentityUser<int>) y Rol (IdentityRole<int>) del modelo oficial 2026
builder.Services.AddDefaultIdentity<Usuario>(options =>
{
    options.SignIn.RequireConfirmedAccount = false; // No requiere email confirmado 
})
.AddRoles<Rol>()
.AddEntityFrameworkStores<ApplicationDbContext>();

// Autorización por políticas y permisos del sistema (PermisoService / RolPermisos)
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(PermisosSistema.PolicyGestionInventario, policy =>
        policy.Requirements.Add(new GestionInventarioRequirement()));
    options.AddPolicy(PoliticasPeluqueros.PolicyGestionPeluqueros, policy =>
        policy.Requirements.Add(new GestionPeluquerosRequirement()));
    options.AddPolicy(PoliticasPeluqueros.PolicyPerfilPeluquero, policy =>
        policy.Requirements.Add(new PerfilPeluqueroRequirement()));
    options.AddPolicy(PoliticasTurnos.PolicyGestionTurnos, policy =>
        policy.Requirements.Add(new GestionTurnosRequirement()));
    options.AddPolicy(PoliticasClientes.PolicyGestionClientes, policy =>
        policy.Requirements.Add(new GestionClientesRequirement()));
    options.AddPolicy(PoliticasAutogestion.PolicyAutogestionCliente, policy =>
        policy.Requirements.Add(new AutogestionClienteRequirement()));
});
builder.Services.AddScoped<IAuthorizationHandler, GestionInventarioHandler>();
builder.Services.AddScoped<IAuthorizationHandler, GestionPeluquerosHandler>();
builder.Services.AddScoped<IAuthorizationHandler, PerfilPeluqueroHandler>();
builder.Services.AddScoped<IAuthorizationHandler, GestionTurnosHandler>();
builder.Services.AddScoped<IAuthorizationHandler, GestionClientesHandler>();
builder.Services.AddScoped<IAuthorizationHandler, AutogestionClienteHandler>();

// Agregar soporte para controladores con vistas
builder.Services.AddControllersWithViews();

// Aca estoy registrando los servicios en un contenedor de dependencias de ASP.NET Core (usando builder.Services)
// AddScoped define el ciclo de vida de los servicios. | AddScoped: Se crea una nueva instancia del servicio por cada solicitud HTTP. Es ideal para servicios que necesitan mantener estado durante la solicitud, pero no deben compartirlo entre solicitudes.
// Con esto puedo usar los servicios en los controladores(?) 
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
builder.Services.AddScoped<SmtpEmailDeliveryService>();
builder.Services.AddScoped<IEmailDeliveryService>(sp => sp.GetRequiredService<SmtpEmailDeliveryService>());
builder.Services.AddScoped<IEmailSender>(sp => sp.GetRequiredService<SmtpEmailDeliveryService>());
builder.Services.AddScoped<CuentaClienteAuditoriaService>();
builder.Services.AddScoped<AutogestionCuentaService>();
builder.Services.AddScoped<ResenaService>();
builder.Services.AddScoped<AutogestionClienteService>();


// Para que primero aparezca el login. Esto es de Identity.Application (?)
// Antes esto estaba como comentario y el que se encargaba del login
// era el builder.Services.AddAuthentication(options =>
builder.Services.ConfigureApplicationCookie(options =>
{
    // Ruta a donde se redirige si el usuario no está autenticado
    options.LoginPath = "/Identity/Account/Login";

    // Ruta a donde se redirige si no tiene permisos (por ejemplo, rol incorrecto)
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";

    options.Cookie.Name = "HairAppAuth";

    // (Opcional) Tiempo de expiración de la cookie
    options.ExpireTimeSpan = TimeSpan.FromMinutes(60);

    // (Opcional) Redirige automáticamente si la sesión expira
    options.SlidingExpiration = true;

    var previousOnValidatePrincipal = options.Events.OnValidatePrincipal;
    options.Events.OnValidatePrincipal = async context =>
    {
        if (previousOnValidatePrincipal != null)
            await previousOnValidatePrincipal(context);
        else
            await SecurityStampValidator.ValidatePrincipalAsync(context);

        if (context.Principal?.Identity?.IsAuthenticated != true)
            return;

        var idClaim = context.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(idClaim, out var userId) || userId <= 0)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        var db = context.HttpContext.RequestServices.GetService<ApplicationDbContext>();
        if (db == null)
            return;

        var estado = await db.Usuarios
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Estado)
            .FirstOrDefaultAsync();

        if (!string.Equals(estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    };
});




var app = builder.Build();

// Middleware de la app
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// Habilitar autenticaci�n y autorizacion
app.UseAuthentication();
app.UseAuthorization();


/*
app.MapGet("/", context =>
{
    context.Response.Redirect("/Identity/Account/Login");
    return Task.CompletedTask;
});
*/


/*
app.MapGet("/", context =>
{
    if (context.User?.Identity?.IsAuthenticated ?? false)
    {
        context.Response.Redirect("/Home/Index");
    }
    else
    {
        context.Response.Redirect("/Identity/Account/Login");
    }
    return Task.CompletedTask;
});
*/


// Configurar rutas
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Landing}/{action=Index}/{id?}")
    .WithStaticAssets();

// (Opcional, si usas Razor Pages para Identity)
app.MapRazorPages();

app.Run();

