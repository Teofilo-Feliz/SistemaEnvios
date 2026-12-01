import api from "./api";

/**
 * Lo que usa Trámite y Archivo: recoger en Transportación los envíos que van hacia Tecnología y
 * entregarlos allí. El backend decide qué envíos le tocan y compara el usuario con quien lleva
 * cada uno: aquí no se filtra nada.
 */
export const tramiteService = {
  /** { porRecoger, llevoEncima, deCompaneros }: cada uno, envíos con sus equipos. */
  obtenerPendientes: () => api.get("/tramite/pendientes"),
  /**
   * Recoge varios envíos juntos. payload: { envios: [{ envioId, equipos: [{ envioEquipoId,
   * resultado, comentario }] }], latitud, longitud }. Responde { recogidos }. La lista de equipos
   * de un envío puede ir vacía si Transportación los reportó todos como faltantes.
   */
  recoger: (payload) => api.post("/tramite/recoger", payload),
  /** "Entregué en Tecnología": solo lo que el usuario lleva encima. */
  entregar: (envioIds, ubicacion) =>
    api.post("/tramite/entregar", {
      envioIds,
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    }),
  /** Entrega lo que lleva un compañero; el motivo queda en el registro. */
  entregarEnNombre: (envioId, motivo) =>
    api.post("/tramite/entregar-en-nombre", { envioId, motivo }),
  /** Por día (aaaa-mm-dd, hora local). Sin fechas, el servidor da los últimos siete días. */
  obtenerHistorial: (desde, hasta) => {
    const params = {};
    if (desde) params.desde = desde;
    if (hasta) params.hasta = hasta;
    return api.get("/tramite/historial", { params });
  },
};

/**
 * Lo que se encontró de cada equipo al recoger. El backend serializa los enums por nombre
 * (JsonStringEnumConverter en Program.cs); el valor es el nombre del enum, sin tilde.
 */
// Primero lo que está y se lleva (Recibido, Incompleto, Dañado); al final lo que no está (Falta).
// Incompleto: el equipo está pero le falta la fuente, el cargador, un cable… Se lleva igual.
export const RESULTADOS_EQUIPO = [
  { valor: "Recibido", texto: "Recibido" },
  { valor: "Incompleto", texto: "Incompleto" },
  { valor: "Danado", texto: "Dañado" },
  { valor: "Falta", texto: "Falta" },
];
