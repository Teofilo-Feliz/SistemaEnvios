using System;
using System.Collections.Generic;
using System.Text;

namespace SistemaEnvios.Domain.Entities
{
    public class Incidencia : AuditoriaEntitie
    {
        public int IncidenciaId { get; set; }
        public int EnvioId { get; set; }
        public int? EnvioEquipoId { get; set; }
        public int? TransporteId { get; set; }
        public string Descripcion { get; set; } = null!;

        /// <summary>
        /// Código del catálogo <see cref="Entities.TipoIncidencia"/>. Null en las incidencias de
        /// recepción anteriores a la custodia por chofer y en las generales que no lo indican.
        /// </summary>
        public string? Tipo { get; set; }

        public TipoIncidencia? TipoIncidencia { get; set; }

        public Envio Envio { get; set; } = null!;
        public EnvioEquipo? EnvioEquipo { get; set; }
        public Transporte? Transporte { get; set; }

    }
}
