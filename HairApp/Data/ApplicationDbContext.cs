using HairApp.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Data
{
    /// <summary>
    /// Contexto único de la aplicación. Identity unificado: IdentityDbContext&lt;Usuario, Rol, int&gt; (decisión D-01).
    /// Cubre las 30 entidades del modelo oficial 2026.
    /// </summary>
    public class ApplicationDbContext : IdentityDbContext<Usuario, Rol, int>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options) { }

        // 1. Seguridad, roles y auditoría (Usuario y Rol se exponen por Users / Roles de IdentityDbContext)
        public DbSet<Usuario> Usuarios { get; set; }
        public DbSet<Permisos> Permisos { get; set; }
        public DbSet<Rol_Permiso> RolPermisos { get; set; }
        public DbSet<Auditoria> Auditorias { get; set; }

        // 2. Clientes y peluqueros
        public DbSet<Cliente> Clientes { get; set; }
        public DbSet<Peluquero> Peluqueros { get; set; }

        // 3. Agenda y disponibilidad
        public DbSet<AgendaPeluquero> AgendasPeluquero { get; set; }
        public DbSet<HorarioSemanalDetalle> HorariosSemanalDetalle { get; set; }
        public DbSet<ExcepcionHorario> ExcepcionesHorario { get; set; }

        // 4. Turnos, ventas y reseñas
        public DbSet<Turno> Turnos { get; set; }
        public DbSet<TurnoDetalles> TurnoDetalles { get; set; }
        public DbSet<Reseña> Reseñas { get; set; }
        public DbSet<VentaTurno> VentasTurno { get; set; }
        public DbSet<VentaDetalle> VentasDetalle { get; set; }

        // 5. Servicios y promociones
        public DbSet<Servicio> Servicios { get; set; }
        public DbSet<PeluqueroServicio> PeluqueroServicios { get; set; }
        public DbSet<Promocion> Promociones { get; set; }
        public DbSet<PromoServicio> PromoServicios { get; set; }
        public DbSet<ClientePromocion> ClientePromociones { get; set; }

        // 6. Inventario (TipoInsumo -> LoteInsumo -> Insumo) y equipamiento
        public DbSet<TipoInsumo> TiposInsumo { get; set; }
        public DbSet<Compra> Compras { get; set; }
        public DbSet<LoteInsumo> LotesInsumo { get; set; }
        public DbSet<Insumo> Insumos { get; set; }
        public DbSet<MovimientoInventario> MovimientosInventario { get; set; }
        public DbSet<ServicioInsumo> ServicioInsumo { get; set; }
        public DbSet<TipoEquipamiento> TiposEquipamiento { get; set; }
        public DbSet<Equipamiento> Equipamientos { get; set; }
        public DbSet<DetalleEquipamiento> DetallesEquipamiento { get; set; }
        public DbSet<ServicioEquipamiento> ServicioEquipamientos { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // ------------------------------------------------------------------
            // Identity unificado (claves int). Se conservan los nombres físicos
            // "Usuarios" / "Roles" ya existentes. Las tablas auxiliares usan nombres
            // propios para no colisionar con las tablas heredadas AspNet* (clave string),
            // que se conservan intactas en la base de datos (no se eliminan).
            // ------------------------------------------------------------------
            modelBuilder.Entity<Usuario>(b =>
            {
                b.ToTable("Usuarios");
                b.HasIndex(u => u.NormalizedUserName).HasDatabaseName("UX_Usuarios_NormalizedUserName").IsUnique();
                b.HasIndex(u => u.NormalizedEmail).HasDatabaseName("IX_Usuarios_NormalizedEmail");

                // Rol (1) ─── (N) Usuario: ya no hay índice UNIQUE sobre IdRol
                b.HasOne(u => u.Rol)
                    .WithMany(r => r.Usuarios)
                    .HasForeignKey(u => u.IdRol)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Rol>(b =>
            {
                b.ToTable("Roles");
                b.HasIndex(r => r.NormalizedName).HasDatabaseName("UX_Roles_NormalizedName").IsUnique();
            });

            modelBuilder.Entity<IdentityUserClaim<int>>().ToTable("UsuarioClaims");
            modelBuilder.Entity<IdentityUserRole<int>>().ToTable("UsuarioRoles");
            modelBuilder.Entity<IdentityUserLogin<int>>().ToTable("UsuarioLogins");
            modelBuilder.Entity<IdentityUserToken<int>>().ToTable("UsuarioTokens");
            modelBuilder.Entity<IdentityRoleClaim<int>>().ToTable("RolClaims");

            // ------------------------------------------------------------------
            // Tablas asociativas con clave compuesta
            // ------------------------------------------------------------------
            modelBuilder.Entity<Rol_Permiso>(b =>
            {
                b.HasKey(rp => new { rp.Id_Rol, rp.Id_Permiso });
                b.HasOne(rp => rp.Rol).WithMany(r => r.Rol_permisos).HasForeignKey(rp => rp.Id_Rol);
                b.HasOne(rp => rp.Permiso).WithMany(p => p.Rol_permisos).HasForeignKey(rp => rp.Id_Permiso);
            });

            modelBuilder.Entity<PeluqueroServicio>(b =>
            {
                b.HasKey(ps => new { ps.PeluqueroId, ps.ServicioId });
                b.HasOne(ps => ps.Peluquero).WithMany(p => p.PeluqueroServicios).HasForeignKey(ps => ps.PeluqueroId);
                b.HasOne(ps => ps.Servicio).WithMany(s => s.PeluqueroServicios).HasForeignKey(ps => ps.ServicioId);
            });

            // TurnoDetalles: PK (id_peluquero, id_turno, id_servicio). Id_Servicio ahora apunta a Servicio (antes a Cliente).
            modelBuilder.Entity<TurnoDetalles>(b =>
            {
                b.HasKey(td => new { td.Id_Turno, td.Id_Servicio, td.Id_Peluquero });
                b.HasOne(td => td.Turno).WithMany(t => t.Detalles).HasForeignKey(td => td.Id_Turno);
                b.HasOne(td => td.Servicio).WithMany(s => s.TurnoDetalles).HasForeignKey(td => td.Id_Servicio);
                b.HasOne(td => td.Peluquero).WithMany(p => p.TurnoDetalles).HasForeignKey(td => td.Id_Peluquero);
            });

            // ServicioInsumo: PK (id_tipoInsumo, id_servicio) -> receta por tipo de producto
            modelBuilder.Entity<ServicioInsumo>(b =>
            {
                b.HasKey(si => new { si.Id_TipoInsumo, si.Id_Servicio });
                b.HasOne(si => si.TipoInsumo).WithMany(t => t.ServicioInsumo).HasForeignKey(si => si.Id_TipoInsumo);
                b.HasOne(si => si.Servicio).WithMany(s => s.ServicioInsumo).HasForeignKey(si => si.Id_Servicio);
            });

            modelBuilder.Entity<DetalleEquipamiento>(b =>
            {
                b.HasKey(x => new { x.IdTipoEquipamiento, x.IdEquipamiento });
                b.HasOne(x => x.TipoEquipamiento)
                    .WithMany(t => t.DetalleEquipamientos)
                    .HasForeignKey(x => x.IdTipoEquipamiento)
                    .OnDelete(DeleteBehavior.Cascade);
                b.HasOne(x => x.Equipamiento)
                    .WithMany(e => e.DetalleEquipamientos)
                    .HasForeignKey(x => x.IdEquipamiento)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ServicioEquipamiento>(b =>
            {
                b.HasKey(x => new { x.IdServicio, x.IdEquipamiento });
                b.HasOne(x => x.Servicio)
                    .WithMany(s => s.ServicioEquipamientos)
                    .HasForeignKey(x => x.IdServicio)
                    .OnDelete(DeleteBehavior.Restrict);
                b.HasOne(x => x.Equipamiento)
                    .WithMany(e => e.ServicioEquipamientos)
                    .HasForeignKey(x => x.IdEquipamiento)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PromoServicio>(b =>
            {
                b.HasKey(x => new { x.IdServicio, x.IdPromocion });
                b.HasOne(x => x.Servicio).WithMany(s => s.PromoServicios).HasForeignKey(x => x.IdServicio);
                b.HasOne(x => x.Promocion).WithMany(p => p.PromoServicios).HasForeignKey(x => x.IdPromocion);
            });

            // ------------------------------------------------------------------
            // Perfiles: Usuario (1) ─── (N) Cliente / Peluquero (sin UNIQUE: V-04 pendiente)
            // ------------------------------------------------------------------
            modelBuilder.Entity<Cliente>()
                .HasOne(c => c.Usuario).WithMany(u => u.Clientes).HasForeignKey(c => c.IdUsuario);

            modelBuilder.Entity<Peluquero>()
                .HasOne(p => p.Usuario).WithMany(u => u.Peluqueros).HasForeignKey(p => p.IdUsuario);

            // Agenda: Peluquero (1) ─── (N) AgendaPeluquero (un peluquero puede tener múltiples agendas)
            modelBuilder.Entity<AgendaPeluquero>(b =>
            {
                b.HasOne(a => a.Peluquero)
                    .WithMany(p => p.Agendas)
                    .HasForeignKey(a => a.IdPeluquero)
                    .OnDelete(DeleteBehavior.Restrict);
                b.HasIndex(a => a.IdPeluquero).IsUnique(false);
            });

            // ------------------------------------------------------------------
            // Datos históricos / trazabilidad: sin borrado en cascada (Restrict), salvo
            // las tablas asociativas ya existentes y las auxiliares de Identity.
            // ------------------------------------------------------------------
            var conCascada = new HashSet<Type>
            {
                typeof(Rol_Permiso), typeof(PeluqueroServicio),
                typeof(IdentityUserClaim<int>), typeof(IdentityUserRole<int>), typeof(IdentityUserLogin<int>),
                typeof(IdentityUserToken<int>), typeof(IdentityRoleClaim<int>)
            };

            foreach (var fk in modelBuilder.Model.GetEntityTypes()
                         .Where(e => !conCascada.Contains(e.ClrType))
                         .SelectMany(e => e.GetForeignKeys()))
            {
                // Preservar cascada controlada en DetalleEquipamiento -> TipoEquipamiento
                // para desvincular asociaciones al eliminar una clasificación sin borrar Equipamiento.
                if (fk.DeclaringEntityType.ClrType == typeof(DetalleEquipamiento)
                    && fk.PrincipalEntityType.ClrType == typeof(TipoEquipamiento))
                {
                    continue;
                }

                fk.DeleteBehavior = DeleteBehavior.Restrict;
            }
        }
    }
}
