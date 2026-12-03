import {
  RUTA_ASIGNAR_CHOFER,
  RUTA_PLAN_DEL_DIA,
  RUTA_RECEPCION_CHOFER,
  RUTA_RECIBIR_CHOFER_FILIAL,
  RUTA_RECIBIR_TRAMITE,
  RUTA_RESPALDO_TRAMITE,
  TIPO_POR_ASIGNAR_CHOFER,
  TIPO_POR_RECIBIR_EN_FILIAL,
  TIPO_SIN_EQUIPOS_PARA_RECOGER,
  TIPO_TECNOLOGIA_SIN_CONFIRMAR,
  TIPO_VIAJE_EMERGENCIA,
  TIPOS_A_PANTALLA_TRAMITE,
  TIPOS_A_RECEPCION_CHOFER,
  esEntregadoPorTramite,
  rutaRecibirDeTramite,
  rutaRecibirDelChoferEnFilial,
  rutaTecnologiaSinConfirmar,
} from "@/config/vistasTecnologia";

/** "Recibir de Trámite" desde un aviso: con el cursor en el código de la entrega. */
const conFocoEnCodigo = (ruta) =>
  ruta.startsWith(RUTA_RECIBIR_TRAMITE)
    ? `${ruta}${ruta.includes("?") ? "&" : "?"}foco=codigo`
    : ruta;

/**
 * A dónde lleva una notificación. Una sola regla para la campana, el toast de llegada y la lista
 * de notificaciones.
 *
 * Los equipos por recoger se recogen desde la vista de Trámite y Archivo. Un aviso sin envío
 * ("GLPI responde de nuevo") lleva a donde se actúa: Configuración. El envío sin equipos para
 * recoger es de Tecnología: lleva a donde se recibe (En revisión, sección de respaldo abierta).
 * Lo que el chofer dejó en la sede (por recibir o sin confirmar): a la bandeja, con el cursor en el
 * código (el problema al recibirlo, al detalle).
 * Lo que el chofer dejó en la filial: a "Recibir envíos" de la filial, con el envío y el cursor
 * en el código.
 * Lo que Tecnología despachó hacia la filial: a "Asignar chofer a envíos", con el envío marcado.
 * El viaje de emergencia que pidió una filial (sin envío): al Plan del día, donde se atiende.
 * Los avisos de TIPOS_A_PANTALLA_TRAMITE: Trámite y Archivo a su pantalla (no puede abrir el
 * detalle); Global, al detalle del envío.
 * Lo que Trámite entregó en Tecnología (recién o sin confirmar): Tecnología a "Recibir de Trámite"
 * con el envío y el cursor en el código, Trámite y Archivo a su pantalla. El problema al recibirlo
 * (TRAMITE_PROBLEMA_EN_TECNOLOGIA): Trámite y Archivo a /tramite, Global al detalle.
 */
export function destinoNotificacion(item, perfilNombre) {
  if (item.tipo === "ENVIO_DISPONIBLE_TRAMITE") return "/tramite";
  if (item.envioId && esEntregadoPorTramite(item.tipo, item.titulo))
    return conFocoEnCodigo(rutaRecibirDeTramite(item.envioId));
  if (item.tipo === TIPO_SIN_EQUIPOS_PARA_RECOGER) return RUTA_RESPALDO_TRAMITE;
  if (TIPOS_A_RECEPCION_CHOFER.includes(item.tipo)) return RUTA_RECEPCION_CHOFER;
  if (item.tipo === TIPO_POR_RECIBIR_EN_FILIAL)
    return `${rutaRecibirDelChoferEnFilial(item.envioId)}${item.envioId ? "&" : "?"}foco=codigo`;
  if (item.tipo === TIPO_POR_ASIGNAR_CHOFER)
    return item.envioId ? `${RUTA_ASIGNAR_CHOFER}?envio=${item.envioId}` : RUTA_ASIGNAR_CHOFER;
  if (item.tipo === TIPO_TECNOLOGIA_SIN_CONFIRMAR)
    return conFocoEnCodigo(rutaTecnologiaSinConfirmar(item.envioId, perfilNombre));
  if (perfilNombre === "TramiteArchivo" && TIPOS_A_PANTALLA_TRAMITE.includes(item.tipo))
    return "/tramite";
  if (item.tipo === TIPO_VIAJE_EMERGENCIA) return RUTA_PLAN_DEL_DIA;
  return item.envioId ? `/envios/${item.envioId}` : "/administracion/configuracion?seccion=glpi";
}

/**
 * A dónde lleva "Ver todas" cuando llegan varias juntas. Si todas se atienden en la misma pantalla
 * (5 por asignar chofer, 3 entregas por recibir…), a esa pantalla de trabajo; si son de pantallas
 * distintas, a la lista de notificaciones.
 */
export function destinoDeVarias(items, perfilNombre) {
  const destinos = items.map((item) => destinoNotificacion(item, perfilNombre));
  if (new Set(destinos).size === 1) return destinos[0];
  const rutas = new Set(destinos.map((destino) => destino.split("?")[0]));
  if (rutas.size !== 1) return "/notificaciones";
  const [ruta] = rutas;
  if (ruta === RUTA_ASIGNAR_CHOFER) {
    const ids = [...new Set(items.map((item) => item.envioId).filter(Boolean))];
    return ids.length ? `${ruta}?envios=${ids.join(",")}` : ruta;
  }
  // "Recibir de Trámite" sin un envío pide el código de la entrega, que trae el lote completo.
  if (ruta === RUTA_RECIBIR_TRAMITE) return conFocoEnCodigo(ruta);
  // Igual "Recibir envíos" de la filial: varios envíos, su bandeja con el cursor en el código.
  if (ruta === RUTA_RECIBIR_CHOFER_FILIAL) return `${ruta}?foco=codigo`;
  // El detalle de un envío solo sirve para uno: varios distintos van a la lista.
  if (ruta.startsWith("/envios/")) return "/notificaciones";
  return ruta;
}

/** Título con el número de envío cuando lo tiene: "Envío recibido · ENV-0123". */
export const tituloNotificacion = (item) =>
  item.numeroEnvio ? `${item.titulo} · ${item.numeroEnvio}` : item.titulo;
