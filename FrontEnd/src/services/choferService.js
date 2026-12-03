import api from "./api";

/**
 * Lo que usa el chofer desde su flota. El backend decide sobre qué entregas puede actuar
 * comparando su usuario con el chofer de cada asignación: aquí no se filtra nada.
 */
export const choferService = {
  /** Lo vigente del chofer. El superadministrador (Global) pasa `choferId` para ver el de otro. */
  misEnvios: (choferId) => api.get("/chofer/envios", { params: choferId ? { choferId } : {} }),
  /**
   * Lo terminado entre dos días incluidos (aaaa-mm-dd, hora local). Sin fechas, el servidor da los
   * últimos DIAS_HISTORIAL_POR_DEFECTO días. El chofer ve lo suyo; el superadministrador (Global),
   * lo de todos los choferes o, con `choferId`, lo de uno.
   */
  // todos: quien supervisa pide el de todos los choferes. Sin él ni choferId, el historial propio.
  historial: (desde, hasta, choferId, { todos = false } = {}) => {
    const params = {};
    if (desde) params.desde = desde;
    if (hasta) params.hasta = hasta;
    if (choferId) params.choferId = choferId;
    else if (todos) params.todos = true;
    return api.get("/chofer/historial", { params });
  },
  /** Los choferes para filtrar el historial. Solo Global. */
  choferesDelHistorial: () => api.get("/chofer/historial/choferes"),
  // desde: "lista" cuando se abre desde "Mis envíos": no cuenta como escaneo del QR.
  abrirEntrega: (token, desde) =>
    api.get(`/chofer/entregas/${token}`, { params: desde ? { desde } : {} }),
  /** El QR de una salida: varios envíos entregados juntos. Cada uno se confirma con su token. */
  abrirSalida: (token, desde) =>
    api.get(`/chofer/salidas/${token}`, { params: desde ? { desde } : {} }),
  confirmar: (token, payload) => api.post(`/chofer/entregas/${token}/confirmacion`, payload),
  rechazar: (token, payload) => api.post(`/chofer/entregas/${token}/rechazo`, payload),
  /** Llegó a la sede: entrega en Transportación, de un toque, lo que trae hacia Tecnología. */
  entregarEnTransportacion: (payload) => api.post("/chofer/entregas-transportacion", payload),
  /**
   * Otro QR y código para una entrega en la sede que Transportación aún no confirma. Si el
   * vigente no ha vencido, el backend devuelve ese mismo. Si alguien de Transportación ya lo
   * escaneó (lo tomó), responde 409 "Ya lo está recibiendo {nombre}." salvo con `liberar`:
   * entonces genera otro código y quien lo tomó deja de poder confirmar.
   */
  renovarEntregaSede: (token, { liberar = false } = {}) =>
    api.post(`/chofer/entregas-sede/${token}/renovar`, null, {
      params: liberar ? { liberar: true } : {},
    }),
  /**
   * Cómo va la entrega en la sede de esos envíos (un lote): { estado: "Esperando" | "Escaneado" |
   * "Confirmado" | "Vencido", escaneadoPor, fechaEscaneo, confirmadoPor, fechaConfirmacion }.
   * El panel del QR lo consulta cada pocos segundos mientras está abierto. Con `token` (el del
   * código que muestra), `codigoReemplazado` dice si el lote ya tiene otro código.
   */
  estadoEntregaSede: (envioIds, token) =>
    api.get("/chofer/entregas-sede/estado", {
      params: token ? { envios: envioIds.join(","), token } : { envios: envioIds.join(",") },
    }),
  /**
   * Dejó en una filial estos envíos (todos a la misma filial). La filial todavía tiene que
   * confirmarlo: la respuesta trae { entregados, numerosEnvio, token, codigo, venceEn } para el QR.
   * Lo que ya marcó antes, sin código, solo recibe el código ("Mostrar código"). Renovarlo y su
   * estado van por renovarEntregaSede y estadoEntregaSede, igual que en la sede.
   * payload: { envioIds, latitud, longitud }.
   */
  entregarEnFilial: (payload) => api.post("/chofer/entregas-filial", payload),
  /** Los equipos de un envío que lleva, para indicar cuáles faltan o se dañaron. */
  equiposDeEnvio: (envioId) => api.get(`/chofer/envios/${envioId}/equipos`),
  /** Avisa de un problema en el camino; Transportación decide qué hacer. */
  reportarIncidencia: (envioId, payload) =>
    api.post(`/chofer/envios/${envioId}/incidencias`, payload),
  /** Reconoce que tiene el envío que quien entregó declaró que se llevó sin confirmar. */
  reconocerRetiro: (envioId) => api.post(`/chofer/envios/${envioId}/reconocer-retiro`),
};

/** La URL que va dentro del QR. El token es aleatorio: no revela el envío. */
export function urlDeEntrega(token) {
  return `${window.location.origin}/chofer/entrega/${token}`;
}

/** La URL del QR de una salida (varios envíos con el mismo chofer). */
export function urlDeSalida(token) {
  return `${window.location.origin}/chofer/salida/${token}`;
}

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const RUTA_QR =
  /^\/chofer\/(entrega|salida)\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})$/i;
const RUTA_RECIBIR_TRAMITE = "/tecnologia/recibir-tramite";
const RUTA_RECIBIR_CHOFER_FILIAL = "/filial/recibir-chofer";
// Lo que lee quien recibe con su sesión: el QR es un enlace a su pantalla, con ?token=.
const RECIBE_CON_TOKEN = { tecnologia: RUTA_RECIBIR_TRAMITE, filial: RUTA_RECIBIR_CHOFER_FILIAL };

/**
 * La ruta de un QR leído, solo si es de este mismo LogiTrack y de lo que lee quien escanea:
 *  - "chofer": la entrega de un envío o la salida de varios (/chofer/entrega|salida/<token>).
 *  - "tecnologia": la entrega de Trámite y Archivo en Tecnología
 *    (/tecnologia/recibir-tramite?token=<token>), que soporte confirma con su sesión.
 *  - "filial": la entrega del chofer en una filial (/filial/recibir-chofer?token=<token>), que la
 *    filial de destino confirma con su sesión.
 * Cualquier otro contenido (otra web, texto suelto, el QR del otro lado) devuelve null: el
 * escáner no navega a lugares ajenos.
 */
export function rutaDeQr(texto, destino = "chofer") {
  try {
    const url = new URL(String(texto).trim());
    if (url.origin !== window.location.origin) return null;
    const ruta = RECIBE_CON_TOKEN[destino];
    if (ruta) {
      const token = url.searchParams.get("token") ?? "";
      return url.pathname === ruta && GUID.test(token)
        ? `${ruta}?token=${token.toLowerCase()}`
        : null;
    }
    const partes = url.pathname.match(RUTA_QR);
    return partes ? `/chofer/${partes[1].toLowerCase()}/${partes[2]}` : null;
  } catch {
    return null;
  }
}
