using System;
using System.Collections.Generic;
using System.Text;

namespace SistemaEnvios.Domain.Entities
{
public class EnvioEquipo : AuditoriaEntitie
    {
        public int EnvioEquipoId { get; set; }
        public int EnvioId { get; set; }
        public int EquipoId { get; set; }
        public string NumeroTicket { get; set; } = null!;
        public Guid UsuarioSolicitanteId { get; set; }
        public string Observaciones { get; set; } = null!;

        /// <summary>
        /// Movimiento que abrió el caso. NULL identifica a la apertura, que es la única fila
        /// que puede estrenar un número de ticket; las continuaciones lo heredan de ella.
        /// </summary>
        public int? EnvioEquipoOrigenId { get; set; }

        /// <summary>
        /// Solo en la fila de apertura. El cierre se sella cuando ocurre en vez de deducirse en
        /// cada consulta: así "¿este equipo tiene caso abierto?" es una sola comparación.
        /// </summary>
        public DateTime? FechaCierreCaso { get; set; }
        public string? MotivoCierreCaso { get; set; }

        /// <summary>
        /// El ticket entró sin consultar GLPI porque la validación estaba apagada. Se quita al
        /// revalidarlo desde Configuración.
        /// </summary>
        public bool TicketSinValidar { get; set; }

        /// <summary>Quién y cuándo validó contra GLPI un ticket que había entrado sin validar.</summary>
        public DateTime? FechaValidacionTicket { get; set; }
        public Guid? UsuarioValidacionTicketId { get; set; }

        /// <summary>Por qué GLPI rechazó el último intento de revalidar el ticket; null si no lo rechazó.</summary>
        public string? MotivoRechazoTicket { get; set; }

        /// <summary>
        /// Última vez que se preguntó a GLPI por este ticket (a mano o el proceso automático). Con un
        /// rechazo vigente, el proceso solo vuelve a preguntar una vez al día.
        /// </summary>
        public DateTime? FechaRevisionTicket { get; set; }

        /// <summary>Cuándo se avisó del rechazo en la campana: se avisa una sola vez por ticket.</summary>
        public DateTime? FechaAvisoRechazoTicket { get; set; }

        public Envio Envio { get; set; } = null!;
        public Equipo Equipo { get; set; } = null!;
        public EnvioEquipo? Origen { get; set; }
        public ICollection<EnvioEquipo> Continuaciones { get; set; } = [];
        public RecepcionEquipo? RecepcionEquipo { get; set; }
        public byte[] RowVersion { get; set; } = [];
        public ICollection<Incidencia> Incidencias { get; set; } = [];

    }
}
