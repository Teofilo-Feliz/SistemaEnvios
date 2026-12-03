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
  // Solo el superadministrador (Global) puede pasar usuarioId: lo que lleva encima y los lotes de
  // ese usuario de Trámite. Sin él, lo de todos.
  obtenerPendientes: (usuarioId) =>
    api.get("/tramite/pendientes", { params: usuarioId ? { usuarioId } : {} }),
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
   * Responde como `entregar`. Si soporte técnico ya lo escaneó (lo tomó), responde 409 "Ya lo
   * está recibiendo {nombre}." salvo con `liberar`: entonces genera otro código y quien lo tomó
   * deja de poder confirmar.
   */
  renovarEntrega: (token, { liberar = false } = {}) =>
    api.post(`/tramite/entrega/${encodeURIComponent(token)}/renovar`, null, {
      params: liberar ? { liberar: true } : {},
    }),
  /**
   * Cómo va la entrega en Tecnología de esos envíos (un lote): { estado: "Esperando" |
   * "Escaneado" | "Confirmado" | "Vencido", escaneadoPor, fechaEscaneo, confirmadoPor,
   * fechaConfirmacion, codigoReemplazado }. El panel del QR lo consulta cada pocos segundos
   * mientras está abierto. Con `token` (el del código que muestra), `codigoReemplazado` dice si
   * el lote ya tiene otro código.
   */
  estadoEntrega: (envioIds, token) =>
    api.get("/tramite/entrega/estado", {
      params: token ? { envios: envioIds.join(","), token } : { envios: envioIds.join(",") },
    }),
  /**
   * Lo mismo por envío: para lo entregado antes del QR (lote sin token) y para el superadministrador,
   * que ve los lotes ajenos sin token. Renueva el lote entero de ese envío; `liberar` como arriba.
   */
  renovarEntregaPorEnvio: (envioId, { liberar = false } = {}) =>
    api.post(`/tramite/entrega/envio/${envioId}/renovar`, null, {
      params: liberar ? { liberar: true } : {},
    }),
  /**
   * Por día (aaaa-mm-dd, hora local). Sin fechas, el servidor da los últimos
   * DIAS_HISTORIAL_POR_DEFECTO días (Configuración › Límites de operación).
   */
  obtenerHistorial: (desde, hasta, usuarioId) => {
    const params = {};
    if (desde) params.desde = desde;
    if (hasta) params.hasta = hasta;
    // Solo el superadministrador (Global): el usuario a consultar. Sin él, Global ve el de todos.
    if (usuarioId) params.usuarioId = usuarioId;
    return api.get("/tramite/historial", { params });
  },
  /** Los usuarios para filtrar el historial. Solo Global. */
  usuariosDelHistorial: () => api.get("/tramite/historial/usuarios"),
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
