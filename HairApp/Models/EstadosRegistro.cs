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
}
