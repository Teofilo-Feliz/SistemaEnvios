import {
  ESTRATEGIA_INSTITUCIONAL,
  ESTRATEGIA_PRIVADA,
  isInternalTransport,
} from "@/utils/transport";

/**
 * Las pantallas de envíos del módulo de Tecnología, en un solo lugar.
 *
 * Antes eran tres tarjetas apiladas en una misma vista y cuatro enlaces de menú que solo se
 * diferenciaban en un `?view=` que el componente nunca leía: elegías una y salían todas.
 *
 * Cada pantalla declara aquí los estados que consulta. Eso importa más de lo que parece: la
 * versión anterior pedía una sola página de diez envíos mezclando los tres estados y filtraba
 * en el cliente, así que una sección podía salir vacía teniendo registros, solo que en otra
 * página. Ahora cada pantalla pagina lo suyo.
 */
/**
 * Dónde Tecnología recibe un envío que Trámite reportó sin equipos: "En revisión", con la sección
 * de respaldo abierta. El aviso TRAMITE_SIN_EQUIPOS_PARA_RECOGER lleva aquí; antes abría el detalle
 * del envío, desde el que no se puede recibir, y la sección estaba plegada al final de la página.
 */
export const RUTA_RESPALDO_TRAMITE = "/tecnologia/revision?respaldo=1";
export const TIPO_SIN_EQUIPOS_PARA_RECOGER = "TRAMITE_SIN_EQUIPOS_PARA_RECOGER";

/**
 * Avisos de Transportación de una entrega del chofer en la sede: la que acaba de marcar
 * (SEDE_POR_RECIBIR) y la que nadie confirma a tiempo (SEDE_SIN_CONFIRMAR). Llevan a la bandeja
 * "Recepción del chofer" con el cursor en "Código del chofer" (?foco=codigo), donde se recibe. El
 * de equipos con problema al recibir (SEDE_PROBLEMA_EN_RECEPCION) nace ya confirmado, cuando el
 * envío salió de la bandeja: abre el detalle del envío, como cualquier otro aviso.
 */
export const RUTA_RECEPCION_CHOFER = "/transportacion/recepcion-chofer?foco=codigo";
export const TIPOS_A_RECEPCION_CHOFER = ["SEDE_POR_RECIBIR", "SEDE_SIN_CONFIRMAR"];

/**
 * Lo que el chofer trae a la filial se recibe en "Recibir envíos" de la filial, con su QR o su
 * código; sin ellos, con motivo. El aviso de que el chofer marcó la entrega (FILIAL_POR_RECIBIR)
 * lleva ahí con el envío y el cursor en el código. Recepciones y la recepción individual también
 * mandan ahí lo que viene hacia la filial (EN_TRANSITO o PENDIENTE_RECEPCION_FILIAL): el servidor
 * ya no lo recibe por la recepción de siempre (RecepcionService.EsDelChofer).
 */
export const RUTA_RECIBIR_CHOFER_FILIAL = "/filial/recibir-chofer";
export const TIPO_POR_RECIBIR_EN_FILIAL = "FILIAL_POR_RECIBIR";
export const rutaRecibirDelChoferEnFilial = (envioId) =>
  envioId ? `${RUTA_RECIBIR_CHOFER_FILIAL}?envio=${envioId}` : RUTA_RECIBIR_CHOFER_FILIAL;
export const ESTADOS_RECIBIR_DEL_CHOFER = ["EN_TRANSITO", "PENDIENTE_RECEPCION_FILIAL"];
export const esRecepcionDelChoferEnFilial = (codigoEstado, { direccion } = {}) =>
  ESTADOS_RECIBIR_DEL_CHOFER.includes(codigoEstado) &&
  (direccion === 2 || String(direccion).toLowerCase() === "haciafilial");

/**
 * Aviso a Transportación de que Tecnología despachó un envío hacia la filial: lleva a "Asignar
 * chofer a envíos" con ese envío ya marcado (?envio=…; varios avisos juntos, ?envios=1,2,3).
 */
export const RUTA_ASIGNAR_CHOFER = "/transportacion/nuevo";
export const TIPO_POR_ASIGNAR_CHOFER = "TRANSPORTACION_POR_ASIGNAR";

/**
 * Aviso a Transportación de que una filial sin chofer hoy pidió un viaje de emergencia: lleva al
 * Plan del día, donde se ven las solicitudes abiertas y se agrega la filial a la ruta de un chofer.
 * No trae envío.
 */
export const RUTA_PLAN_DEL_DIA = "/transportacion/plan-del-dia";
export const TIPO_VIAJE_EMERGENCIA = "TRANSPORTACION_VIAJE_EMERGENCIA";

/**
 * Avisos de Trámite y Archivo que su perfil atiende desde su pantalla (/tramite). Global abre el
 * detalle del envío; Trámite y Archivo no puede (no tiene envios.consultar), así que los
 * informativos —faltante al recoger, equipos con problema al recibir en Tecnología
 * (TRAMITE_PROBLEMA_EN_TECNOLOGIA, que nace ya confirmado)— también lo llevan a /tramite.
 */
export const TIPOS_A_PANTALLA_TRAMITE = [
  "TRAMITE_SIN_RECOGER",
  "TRAMITE_TRASLADO_DEMORADO",
  "TRAMITE_FALTANTE_EN_RECOGIDA",
  "TRAMITE_PROBLEMA_EN_TECNOLOGIA",
];

export const RUTA_RECIBIR_TRAMITE = "/tecnologia/recibir-tramite";
/**
 * "Recibir de Trámite" abierta para un envío (bandeja, avisos, recepción individual). La pantalla
 * pide el QR o el código que muestra Trámite y Archivo: lo que Trámite entregó solo se recibe así.
 * Únicamente si el servidor lo lista como huérfano (pendientes.sinDeclarar: sin traslado de
 * Trámite activo) pasa sola a recibirlo sin código, con motivo (?envios=).
 */
export const rutaRecibirDeTramite = (envioId) => `${RUTA_RECIBIR_TRAMITE}?envio=${envioId}`;

/**
 * Aviso a Tecnología de que Trámite y Archivo dejó el envío (AvisosDeCustodia.
 * DisponibleParaTecnologiaPorTramite): se confirma en "Recibir de Trámite", con el envío marcado.
 * Comparte el tipo ENVIO_DISPONIBLE_TECNOLOGIA con el de los envíos privados, que siguen abriendo
 * el detalle; por eso se distingue por el título, que fija ese método (y su prueba en
 * EntregaTramiteTests). Si el envío ya se confirmó, la pantalla lo dice y lleva a la bandeja.
 */
export const TIPO_DISPONIBLE_TECNOLOGIA = "ENVIO_DISPONIBLE_TECNOLOGIA";
const TITULO_ENTREGADO_POR_TRAMITE = "Envío entregado por Trámite y Archivo";
export const esEntregadoPorTramite = (tipo, titulo) =>
  tipo === TIPO_DISPONIBLE_TECNOLOGIA && titulo === TITULO_ENTREGADO_POR_TRAMITE;

/**
 * Envío que Trámite y Archivo lleva a Tecnología o ya dejó allí sin confirmar. Es la misma regla
 * que RecepcionTramiteService.EsDeTramite en el servidor: institucional, hacia Tecnología y en uno
 * de esos dos estados. Esos envíos ya no se reciben por la recepción individual ni por "Recibir
 * todos conformes" (el servidor los rechaza); solo por "Recibir de Trámite". El institucional que
 * sigue en Transportación (respaldo) no entra: ese sí va por la recepción individual con motivo.
 */
export const ESTADOS_ENTREGA_TRAMITE = ["ENTREGADO_TECNOLOGIA", "RECIBIDO_TRAMITE_ARCHIVO"];
export const esEntregaDeTramite = (codigoEstado, { direccion, estrategiaTransporte } = {}) =>
  ESTADOS_ENTREGA_TRAMITE.includes(codigoEstado) &&
  (direccion === 1 || direccion === "HaciaTecnologia") &&
  isInternalTransport(estrategiaTransporte);

/**
 * Entrega de Trámite y Archivo en Tecnología que nadie confirma (TECNOLOGIA_SIN_CONFIRMAR). El aviso
 * va a los dos lados: Tecnología la confirma en "Recibir de Trámite", con el envío ya marcado;
 * Trámite y Archivo solo puede esperar o volver a mostrar el QR, y eso se hace desde su pantalla.
 */
export const TIPO_TECNOLOGIA_SIN_CONFIRMAR = "TECNOLOGIA_SIN_CONFIRMAR";
export const rutaTecnologiaSinConfirmar = (envioId, perfilNombre) => {
  if (perfilNombre === "TramiteArchivo") return "/tramite";
  return envioId ? rutaRecibirDeTramite(envioId) : RUTA_RECIBIR_TRAMITE;
};

export const VISTAS_TECNOLOGIA = {
  // El transporte privado va de la filial a Tecnología sin pasar por Transportación, así que en
  // cuanto la filial lo entrega el envío queda EN_TRANSITO y es Tecnología quien tiene que
  // registrar su llegada. Ese estado no estaba en ninguna pantalla de este módulo: el envío
  // quedaba en tierra de nadie —fuera de Transportación por diseño, y sin sitio aquí— y solo se
  // podía accionar abriendo su detalle, para lo cual había que saberse el número.
  //
  // Pide la estrategia privada al servidor: un EN_TRANSITO institucional va camino de
  // Transportación y no es asunto de esta pantalla.
  camino: {
    ruta: "/tecnologia/camino",
    titulo: "Por recibir",
    subtitulo: "Envíos por transporte privado que llegan directo desde la filial",
    estados: ["EN_TRANSITO"],
    estrategia: ESTRATEGIA_PRIVADA,
    // Misma acción que el institucional en "En revisión": abre la pantalla de recepción y se
    // marca cada equipo conforme o con incidencia. Antes esta pantalla solo registraba la
    // llegada y el envío tenía que recorrer dos pantallas más para poder recibirse de verdad.
    accion: "verificar",
    textoAccion: "Recibir equipos",
    // Admite recibir todos de una vez, conformes; los que traen incidencias se omiten.
    lote: true,
    columnas: [
      { key: "number", label: "Envío" },
      { key: "description", label: "Descripción" },
      { key: "transport", label: "Transporte" },
      { key: "status", label: "Estado" },
    ],
  },

  pendientes: {
    ruta: "/tecnologia/pendientes",
    titulo: "Equipos pendientes",
    subtitulo: "Envíos disponibles para retirar de Transportación",
    estados: ["ESPERA_TECNOLOGIA"],
    // Retirar el envío de Transportación se hace desde aquí, sin salir de la lista.
    accion: "recibir",
    textoAccion: "Recibir equipos",
    columnas: [
      { key: "number", label: "Envío" },
      { key: "transport", label: "Transporte" },
      { key: "status", label: "Estado" },
    ],
  },

  revision: {
    ruta: "/tecnologia/revision",
    titulo: "En revisión",
    subtitulo: "Listos para verificar equipo por equipo",
    // Lo normal del institucional: Trámite y Archivo lo recoge en Transportación y lo entrega aquí
    // (ENTREGADO_TECNOLOGIA), o viene de camino con ellos (RECIBIDO_TRAMITE_ARCHIVO). Este último
    // se lista para que se vea venir, pero sin acción mientras Trámite lo lleve (TecnologiaEnvios lo
    // sabe por los huérfanos de "Recibir de Trámite"): se recibe cuando marque la entrega. Solo el
    // que quedó sin traslado (huérfano) se recibe ya, con motivo. Lo que sigue en Transportación no
    // es trabajo normal de Tecnología: va en `respaldo`, aparte.
    estados: ["ENTREGADO_TECNOLOGIA", "RECIBIDO_TRAMITE_ARCHIVO", "EN_REVISION"],
    // Verificar exige la pantalla de recepción: se cierra equipo por equipo. Lo que entregó Trámite
    // y Archivo (esEntregaDeTramite) va en cambio a "Recibir de Trámite" y no entra en el lote.
    accion: "verificar",
    textoAccion: "Verificar equipos y completar recepción",
    textoAccionTramite: "Recibir de Trámite (verificar equipos)",
    // Botón arriba que abre "Recibir de Trámite" sin nada marcado: pide el código de la entrega.
    recibirDeTramite: true,
    lote: true,
    columnas: [
      { key: "number", label: "Envío" },
      { key: "description", label: "Descripción" },
      { key: "transport", label: "Transporte" },
      { key: "status", label: "Estado" },
    ],
    // Institucional que Trámite y Archivo aún no ha recogido de Transportación. Tecnología puede
    // recibirlo, pero solo como respaldo y diciendo por qué (lo pide la pantalla de recepción).
    // Consulta propia, con su total y su paginación: no se mezcla con la lista de arriba ni entra
    // en "Recibir todos conformes", que el servidor se lo rechazaría.
    respaldo: {
      titulo: "Sin recoger por Trámite (respaldo)",
      subtitulo:
        "Siguen en Transportación. Recíbelos solo si Trámite y Archivo no puede recogerlos: se pide el motivo.",
      estados: ["RECIBIDO_TRANSPORTACION"],
      estrategia: ESTRATEGIA_INSTITUCIONAL,
      textoAccion: "Recibir sin Trámite (pide el motivo)",
    },
  },

  revisados: {
    ruta: "/tecnologia/revisados",
    titulo: "Revisados",
    subtitulo: "Envíos que Tecnología ya recibió y verificó",
    // Se incluyen los recibidos con incidencia: el envío termina igual, lo que sigue abierto es
    // el caso del equipo. Dejarlos fuera escondería justo los que hay que seguir.
    estados: ["RECIBIDO_TECNOLOGIA", "RECIBIDO_TECNOLOGIA_INCIDENCIA"],
    accion: null,
    columnas: [
      { key: "number", label: "Envío" },
      { key: "description", label: "Descripción" },
      { key: "transport", label: "Transporte" },
      { key: "status", label: "Estado" },
    ],
  },
};

/** Configuración de la vista, o null si el nombre no corresponde a ninguna. */
export const vistaTecnologia = (nombre) => VISTAS_TECNOLOGIA[nombre] ?? null;
