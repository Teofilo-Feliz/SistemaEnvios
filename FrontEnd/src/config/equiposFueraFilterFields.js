// Filtro de "Equipos fuera de la filial". Las claves las interpreta FiltroAvanzadoCasos en el backend.
export const equiposFueraFilterFields = [
  { key: "numeroSerie", label: "Serial", type: "text" },
  { key: "codigoActivo", label: "Código de activo", type: "text" },
  { key: "marca", label: "Marca", type: "text" },
  { key: "modelo", label: "Modelo", type: "text" },
  { key: "tipoEquipoId", label: "Tipo de equipo", type: "select", source: "types" },
  { key: "numeroTicket", label: "Ticket", type: "text" },
  { key: "estadoEnvioId", label: "Estado", type: "select", source: "states" },
];
