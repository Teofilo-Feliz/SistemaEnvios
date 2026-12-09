using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SistemaEnvios.Domain.Entities
{
    public class EstadoEnvio : AuditoriaEntitie
    {
        public int EstadoEnvioId { get; set; }
        public string Codigo { get; set; } = null!;
        public string Nombre { get; set; } = null!;
        public string? Descripcion { get; set; }
        public bool EsFinal { get; set; }
        public bool Activo { get; set; }

        /// <summary>
        /// Horas en la etapa a partir de las cuales el envío pide atención (semáforo amarillo).
        /// Null = sin ese aviso. Solo los estados no finales lo usan.
        /// </summary>
        public int? HorasAtencion { get; set; }

        /// <summary>
        /// Horas en la etapa a partir de las cuales el envío está atrasado (semáforo rojo). Si hay
        /// los dos, es mayor que <see cref="HorasAtencion"/> (CHECK en la base).
        /// </summary>
        public int? HorasAtrasado { get; set; }

        public ICollection<Envio> Envios { get; set; } = [];
        public ICollection<TransicionEstadoEnvio> TransicionesOrigen { get; set; } = [];
        public ICollection<TransicionEstadoEnvio> TransicionesDestino { get; set; } = [];

    }
}
