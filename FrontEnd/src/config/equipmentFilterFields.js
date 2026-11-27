export const equipmentFilterFields = [
  { key: "numeroSerie", label: "Serial", type: "text" },
  { key: "codigoActivo", label: "Código de activo", type: "text" },
  { key: "marca", label: "Marca", type: "text" },
  { key: "modelo", label: "Modelo", type: "text" },
  { key: "observaciones", label: "Observaciones", type: "text" },
  { key: "tipoEquipoId", label: "Tipo de equipo", type: "select", source: "types" },
  { key: "ubicacionActualId", label: "Ubicación actual", type: "select", source: "locations" },
  // En la filial (en el local) o fuera: en camino desde que el chofer confirma, o en Tecnología.
  { key: "dondeEsta", label: "Dónde está", type: "select", source: "dondeEsta" },
  { key: "equipoId", label: "Identificador", type: "number" },
];
