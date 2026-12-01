import api from "./api";

/**
 * Lo que usa Trámite y Archivo: recoger en Transportación los envíos que van hacia Tecnología y
 * entregarlos allí. El backend decide qué envíos le tocan y compara el usuario con quien lleva
 * cada uno: aquí no se filtra nada.
 */
export const tramiteService = {
  /**
   * { porRecoger, llevoEncima, deCompaneros, porConfirmar }: las tres primeras, envíos con sus
   * equipos; porConfirmar, lotes entregados que Tecnología aún no confirma: [{ token, codigo,
   * venceEn, vencido, entregadoPor, envios, tieneCodigo }]. Lo entregado antes del QR llega sin token
   * (token, codigo y venceEn nulos, vencido y tieneCodigo false): para mostrarle un código se renueva
   * por envío. El superadministrador (Global) recibe los lotes de todos, para poder renovarlos, pero
   * los ajenos sin token ni código (tieneCodigo dice si hay): los obtiene al renovar, y queda registrado.
   */
  obtenerPendientes: () => api.get("/tramite/pendientes"),
  /**
   * Recoge varios envíos juntos. payload: { envios: [{ envioId, equipos: [{ envioEquipoId,
   * resultado, comentario }] }], latitud, longitud }. Responde { recogidos }. La lista de equipos
   * de un envío puede ir vacía si Transportación los reportó todos como faltantes.
   */
  recoger: (payload) => api.post("/tramite/recoger", payload),
  /**
   * "Entregué en Tecnología": solo lo que el usuario lleva encima. Responde { entregados,
   * numerosEnvio, token, codigo, venceEn }: el QR y el código que soporte técnico usa para
   * confirmar. Hasta que confirme, quien entregó sigue respondiendo por los equipos.
   */
  entregar: (envioIds, ubicacion) =>
    api.post("/tramite/entregar", {
      envioIds,
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    }),
  /**
   * Entrega lo que lleva un compañero; el motivo queda en el registro. Responde igual que
   * `entregar`: { entregados, numerosEnvio, token, codigo, venceEn }.
   */
  entregarEnNombre: (envioId, motivo) =>
    api.post("/tramite/entregar-en-nombre", { envioId, motivo }),
  /**
   * Vuelve a mostrar el código de un lote por confirmar; si venció, el servidor genera otro. Lo
   * puede hacer quien entregó, el dueño del traslado o el superadministrador.
   * Responde como `entregar`.
   */
  renovarEntrega: (token) => api.post(`/tramite/entrega/${encodeURIComponent(token)}/renovar`),
  /** Lo mismo para lo entregado antes del QR (lote sin token): genera el código de ese envío. */
  renovarEntregaPorEnvio: (envioId) => api.post(`/tramite/entrega/envio/${envioId}/renovar`),
  /**
   * Por día (aaaa-mm-dd, hora local). Sin fechas, el servidor da los últimos
   * DIAS_HISTORIAL_POR_DEFECTO días (Configuración › Límites de operación).
   */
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
