import { ESTRATEGIA_INSTITUCIONAL, ESTRATEGIA_PRIVADA } from "@/utils/transport";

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
 * Aviso de Transportación de una entrega del chofer en la sede que nadie confirma: lleva a la
 * bandeja "Recepción del chofer", donde se recibe. El de equipos con problema al recibir
 * (SEDE_PROBLEMA_EN_RECEPCION) nace ya confirmado, cuando el envío salió de la bandeja: abre el
 * detalle del envío, como cualquier otro aviso.
 */
export const RUTA_RECEPCION_CHOFER = "/transportacion/recepcion-chofer";
export const TIPOS_A_RECEPCION_CHOFER = ["SEDE_SIN_CONFIRMAR"];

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
    // (ENTREGADO_TECNOLOGIA), o viene de camino con ellos (RECIBIDO_TRAMITE_ARCHIVO). Lo que sigue
    // en Transportación no es trabajo normal de Tecnología: va en `respaldo`, aparte.
    estados: ["ENTREGADO_TECNOLOGIA", "RECIBIDO_TRAMITE_ARCHIVO", "EN_REVISION"],
    // Verificar exige la pantalla de recepción: se cierra equipo por equipo.
    accion: "verificar",
    textoAccion: "Verificar equipos y completar recepción",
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
