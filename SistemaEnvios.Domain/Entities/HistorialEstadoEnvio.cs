using System;
using System.Collections.Generic;
using System.Text;

namespace SistemaEnvios.Domain.Entities
{
    public class HistorialEstadoEnvio : AuditoriaEntitie
    {
        public int HistorialEstadoEnvioId { get; set; }
        public int EnvioId { get; set; }
        public int EstadoEnvioId { get; set; }
        public DateTime Fecha { get; set; }
        public int UbicacionId { get; set; }
        public Guid UsuarioId { get; set; }
        public string? Observaciones { get; set; }
        /// <summary>
        /// El nombre que el estado tenía cuando ocurrió el movimiento. Lo pone
        /// SelloNombreEstadoInterceptor al guardar y no se vuelve a escribir: si después se
        /// renombra el estado, el historial se sigue leyendo como se vio en su momento.
        /// Opcional en el modelo: entre la primera corrida de 20261209_NombresEstados.sql y la
        /// publicación del código, el código viejo inserta movimientos sin él. Quien lo lee usa
        /// <c>NombreEstado ?? EstadoEnvio.Nombre</c>.
        /// </summary>
        public string? NombreEstado { get; set; }

        public Envio Envio { get; set; } = null!;
        public EstadoEnvio EstadoEnvio { get; set; } = null!;
        public Ubicacion Ubicacion { get; set; } = null!;
    }
}
