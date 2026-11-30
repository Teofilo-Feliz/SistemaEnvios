using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using SistemaEnvios.Domain.Enums;

namespace SistemaEnvios.Domain.Entities
{
    public class Equipo : AuditoriaEntitie
    {
        public int EquipoId { get; set; }
        public string? CodigoActivo { get; set; }
        public string? NumeroSerie { get; set; }
        public int TipoEquipoId { get; set; }
        public int UbicacionActualId { get; set; }
        public string Marca { get; set; } = null!;
        public string Modelo { get; set; } = null!;
        public string? Observaciones { get; set; }
        public byte[] RowVersion { get; set; } = [];

        /// <summary>La filial dueña del equipo. NULL = sin filial (en Tecnología, disponible para asignar).</summary>
        public int? UbicacionAsignadaId { get; set; }
        public EstadoInventarioEquipoEnum EstadoInventario { get; set; } = EstadoInventarioEquipoEnum.Activo;
        public DateTime? FechaBaja { get; set; }
        /// <summary>Quién lo descartó. NULL en los descartados por la carga inicial.</summary>
        public Guid? UsuarioBajaId { get; set; }

        // Vínculo con GLPI (se llena cuando GLPI esté conectado).
        public int? GlpiItemId { get; set; }
        /// <summary>Tipo de activo en GLPI: Computer, Monitor...</summary>
        public string? GlpiItemType { get; set; }
        public bool ValidadoEnGlpi { get; set; }
        public DateTime? FechaValidacionGlpi { get; set; }

        public TipoEquipo TipoEquipo { get; set; } = null!;
        public Ubicacion UbicacionActual { get; set; } = null!;
        public Ubicacion? UbicacionAsignada { get; set; }
        public ICollection<EnvioEquipo> Envios { get; set; } = [];

    }
}
