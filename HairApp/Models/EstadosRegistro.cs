namespace HairApp.Models
{
    /// <summary>
    /// Valores de texto usados por las columnas "estado" (varchar). El modelo oficial 2026 no define
    /// un catálogo cerrado: no se usa ENUM de PostgreSQL ni CHECK; estas constantes solo evitan "magic strings"
    /// y se conservan los valores usados por el sistema.
    /// </summary>
    public static class EstadosRegistro
    {
        public const string Activo = "Activo";
        public const string Inactivo = "Inactivo";
    }

    public static class EstadosInsumo
    {
        public const string Cerrado = "Cerrado";
        public const string Abierto = "Abierto";
        public const string Agotado = "Agotado";
        public const string Inactivo = "Inactivo";

        public static readonly string[] Todos = [Cerrado, Abierto, Agotado, Inactivo];
    }

    public static class TiposMovimientoInventario
    {
        public const string Ingreso = "Ingreso";
        public const string Consumo = "Consumo";
        public const string AjustePositivo = "AjustePositivo";
        public const string AjusteNegativo = "AjusteNegativo";
        public const string Baja = "Baja";

        public static readonly string[] Todos = [Ingreso, Consumo, AjustePositivo, AjusteNegativo, Baja];
    }

    public static class ResultadosAuditoria
    {
        public const string Exito = "Exito";
        public const string Error = "Error";
    }

    public static class EstadosEquipamiento
    {
        public const string Activo = "Activo";
        public const string EnMantenimiento = "En mantenimiento";
        public const string Inactivo = "Inactivo";
        public const string Eliminado = "Eliminado";

        public static readonly string[] Todos = [Activo, EnMantenimiento, Inactivo, Eliminado];
        public static readonly string[] PermitidosEnAlta = [Activo, EnMantenimiento, Inactivo];
        public static readonly string[] PermitidosEnEdicion = [Activo, EnMantenimiento, Inactivo, Eliminado];

        public static bool EsEstadoDesactivacion(string? estado)
        {
            if (string.IsNullOrWhiteSpace(estado))
                return false;

            var trimmed = estado.Trim();
            return string.Equals(trimmed, Inactivo, StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, Eliminado, StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "Suspendido", StringComparison.OrdinalIgnoreCase);
        }

        public static string? Normalizar(string? estado)
        {
            if (string.IsNullOrWhiteSpace(estado))
                return null;

            var trimmed = estado.Trim();
            foreach (var permitido in Todos)
            {
                if (string.Equals(trimmed, permitido, StringComparison.OrdinalIgnoreCase))
                    return permitido;
            }
            return null;
        }
    }

    public static class TiposDescuentoPromocion
    {
        public const string Porcentual = "Porcentual";
        public const string MontoFijo = "MontoFijo";

        public static readonly string[] Todos = [Porcentual, MontoFijo];

        public static string? Normalizar(string? tipo)
        {
            if (string.IsNullOrWhiteSpace(tipo))
                return null;

            var t = tipo.Trim();
            if (string.Equals(t, Porcentual, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "Porcentaje", StringComparison.OrdinalIgnoreCase))
            {
                return Porcentual;
            }

            if (string.Equals(t, MontoFijo, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "Monto fijo", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "Importe fijo", StringComparison.OrdinalIgnoreCase))
            {
                return MontoFijo;
            }

            return null;
        }
    }

    public static class EstadosClientePromocion
    {
        public const string Disponible = "Disponible";
        public const string Reservada = "Reservada";
        public const string Utilizada = "Utilizada";
        public const string Vencida = "Vencida";
        public const string Cancelada = "Cancelada";
    }

    public static class TiposTurnoHorario
    {
        public const string Maniana = "Mañana";
        public const string Tarde = "Tarde";
        public const string Noche = "Noche";
        public const string JornadaCompleta = "Jornada Completa";
        public const string Personalizado = "Personalizado";

        public static readonly string[] Todos =
        [
            Maniana,
            Tarde,
            Noche,
            JornadaCompleta,
            Personalizado
        ];

        public static string? Normalizar(string? tipo)
        {
            if (string.IsNullOrWhiteSpace(tipo))
                return null;

            var t = tipo.Trim();
            if (string.Equals(t, Maniana, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "Manana", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "Maniana", StringComparison.OrdinalIgnoreCase))
            {
                return Maniana;
            }

            if (string.Equals(t, Tarde, StringComparison.OrdinalIgnoreCase))
                return Tarde;

            if (string.Equals(t, Noche, StringComparison.OrdinalIgnoreCase))
                return Noche;

            if (string.Equals(t, JornadaCompleta, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "JornadaCompleta", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "Corrido", StringComparison.OrdinalIgnoreCase))
            {
                return JornadaCompleta;
            }

            if (string.Equals(t, Personalizado, StringComparison.OrdinalIgnoreCase))
                return Personalizado;

            return null;
        }
    }

    public static class DiasSemanaIso
    {
        public const short Lunes = 1;
        public const short Martes = 2;
        public const short Miercoles = 3;
        public const short Jueves = 4;
        public const short Viernes = 5;
        public const short Sabado = 6;
        public const short Domingo = 7;

        public static readonly short[] Todos = [Lunes, Martes, Miercoles, Jueves, Viernes, Sabado, Domingo];

        public static bool EsValido(short dia) => dia >= Lunes && dia <= Domingo;

        public static string Nombre(short dia) => dia switch
        {
            Lunes => "Lunes",
            Martes => "Martes",
            Miercoles => "Miércoles",
            Jueves => "Jueves",
            Viernes => "Viernes",
            Sabado => "Sábado",
            Domingo => "Domingo",
            _ => $"Día {dia}"
        };

        public static short DesdeDayOfWeek(DayOfWeek dow) => dow == DayOfWeek.Sunday ? Domingo : (short)dow;
    }

    public static class SituacionTemporalAgenda
    {
        public const string Programada = "Programada";
        public const string Vigente = "Vigente";
        public const string Finalizada = "Finalizada";
        public const string Inactiva = "Inactiva";

        public static string Calcular(
            string? estadoAlmacenado,
            DateOnly fechaDesde,
            DateOnly? fechaHasta,
            DateOnly hoyLocal)
        {
            if (!string.Equals(estadoAlmacenado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                return Inactiva;

            if (fechaDesde > hoyLocal)
                return Programada;

            if (fechaHasta.HasValue && fechaHasta.Value < hoyLocal)
                return Finalizada;

            return Vigente;
        }
    }

    public static class EstadosTurno
    {
        public const string Reservado = "Reservado";
        public const string Confirmado = "Confirmado";
        public const string EnProceso = "En proceso";
        public const string Concluido = "Concluido";
        public const string ConcluidoConTardanza = "Concluido con tardanza";
        public const string Cancelado = "Cancelado";
        public const string Ausente = "Ausente";

        public static readonly string[] Todos =
        [
            Reservado,
            Confirmado,
            EnProceso,
            Concluido,
            ConcluidoConTardanza,
            Cancelado,
            Ausente
        ];

        public static readonly string[] Activos =
        [
            Reservado,
            Confirmado,
            EnProceso
        ];

        public static readonly string[] Finales =
        [
            Concluido,
            ConcluidoConTardanza,
            Cancelado,
            Ausente
        ];

        public static bool EsActivo(string? estado)
        {
            var norm = Normalizar(estado);
            return norm == Reservado || norm == Confirmado || norm == EnProceso;
        }

        public static bool EsFinalizado(string? estado)
        {
            var norm = Normalizar(estado);
            return norm == Concluido || norm == ConcluidoConTardanza;
        }

        public static bool EsFinal(string? estado)
        {
            var norm = Normalizar(estado);
            return norm != null && Finales.Contains(norm);
        }

        public static string? Normalizar(string? estado)
        {
            if (string.IsNullOrWhiteSpace(estado))
                return null;

            var t = estado.Trim();
            foreach (var permitido in Todos)
            {
                if (string.Equals(t, permitido, StringComparison.OrdinalIgnoreCase))
                    return permitido;
            }

            if (string.Equals(t, "EnProceso", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "En curso", StringComparison.OrdinalIgnoreCase))
            {
                return EnProceso;
            }

            if (string.Equals(t, "Programado", StringComparison.OrdinalIgnoreCase))
                return Reservado;

            if (string.Equals(t, "ConcluidoConTardanza", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "Concluido tardanza", StringComparison.OrdinalIgnoreCase))
            {
                return ConcluidoConTardanza;
            }

            return null;
        }
    }

    public static class SituacionTemporalTurno
    {
        public const string Programado = "Programado";
        public const string Proximo = "Próximo a comenzar";
        public const string EnCurso = "En curso";
        public const string PorConcluir = "Por concluir";
        public const string Finalizado = "Finalizado";
        public const string Cerrado = "Cerrado";

        public static string Calcular(
            string? estadoPersistido,
            DateOnly fecha,
            TimeOnly horaInicio,
            TimeOnly horaFin,
            DateTime ahoraSalonLocal)
        {
            var estado = EstadosTurno.Normalizar(estadoPersistido) ?? estadoPersistido ?? string.Empty;
            if (EstadosTurno.EsFinalizado(estado))
                return Finalizado;

            if (estado == EstadosTurno.Cancelado || estado == EstadosTurno.Ausente)
                return Cerrado;

            var inicio = fecha.ToDateTime(horaInicio);
            var fin = fecha.ToDateTime(horaFin);

            if (estado == EstadosTurno.EnProceso)
                return ahoraSalonLocal >= fin ? PorConcluir : EnCurso;

            if (ahoraSalonLocal >= fin)
                return PorConcluir;

            if (ahoraSalonLocal >= inicio)
                return EnCurso;

            if (ahoraSalonLocal >= inicio.AddMinutes(-30))
                return Proximo;

            return Programado;
        }
    }

    public static class EstadosVentaTurno
    {
        public const string Pagada = "Pagada";
        public const string Pendiente = "Pendiente";
        public const string Anulada = "Anulada";
    }
}
