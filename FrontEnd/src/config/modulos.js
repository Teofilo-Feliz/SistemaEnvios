/**
 * Qué módulos ve cada perfil y dónde aterriza al entrar.
 *
 * La regla vive aquí y la usan las tres cosas que dependen de ella: el menú, el guardián de
 * rutas y la redirección de entrada. Si estuviera repartida, el menú podría ocultar un módulo
 * que la URL sigue abriendo, que es justo la clase de hueco que no se ve probando a mano.
 *
 * Los permisos son otra cosa y siguen aplicándose encima: el perfil dice a qué módulo entras,
 * el permiso dice qué puedes hacer dentro.
 */

/** Un perfil sin restricción de módulos. Tecnología es dueña del sistema. */
export const SIN_RESTRICCION = null;

/**
 * Lo único que no abre ni siquiera un perfil sin restricción.
 *
 * "Sin restricción" es cierto para el alcance de datos, pero /filial no es un módulo que se abra
 * por permiso: es la pantalla "Mi filial", construida sobre el affiliate del usuario. Global
 * —Tecnología, en la sede— no tiene una filial propia, así que el backend la rechaza
 * (DashboardService.ObtenerFilialAsync sirve solo a PerfilAlcance.Filial, y de seguir usaría un
 * AffiliateId que no existe). El menú le ofrecía una entrada que nunca podía funcionar, y al
 * abrirla solo salía un 403.
 *
 * No pierde nada: /dashboard ya le cuenta todos los envíos del sistema —también va por
 * FiltrarAsync— y /envios le da el desglose por filial con el selector de puedeFiltrarPorFilial.
 *
 * Se expresa como exclusión y no enumerando lo que Global sí abre, porque esa es la regla real:
 * "todo menos lo que pertenece a una filial concreta". Una lista blanca diría lo mismo hoy y se
 * quedaría obsoleta en silencio al añadir el próximo módulo, dejando fuera justo al perfil que
 * debería verlo todo; olvidarse aquí, en cambio, solo devuelve el síntoma visible de ahora.
 */
export const EXCLUIDO_DE_SIN_RESTRICCION = {
  rutas: ["/filial"],
  grupos: ["filial"],
};

/**
 * Lo de /filial que Global sí abre: "Recibir envíos", que no depende de una filial propia (el
 * backend deja a Global recibir en cualquier filial) y es donde el superadministrador libera un lote
 * tomado, como en la bandeja de Transportación.
 */
const PERMITIDO_A_SIN_RESTRICCION = ["/filial/recibir-chofer"];

/**
 * Un usuario que el backend no supo clasificar: sin posición mapeada, sin rol de este sistema.
 *
 * Existe porque antes no se distinguía de SIN_RESTRICCION. El backend devuelve el perfil
 * "SinAlcance" —literalmente "no tiene alcance"— y como ese nombre no está en el mapa, caía en
 * `?? SIN_RESTRICCION`, que significa lo contrario: acceso a todos los módulos. El mismo
 * agujero se abría cuando /api/perfil fallaba y el perfil quedaba en null.
 *
 * Ahora un perfil desconocido no concede nada: solo la pantalla que le explica por qué.
 */
export const SIN_ACCESO = {
  inicio: "/unauthorized",
  rutas: ["/unauthorized"],
  grupos: [],
};

export const MODULOS_POR_PERFIL = {
  Global: SIN_RESTRICCION,

  // Soporte técnico. En el backend ve los mismos datos que Global —Tecnología está en un
  // extremo de todo envío— pero trabaja dentro de su módulo: no administra catálogos, ni la
  // flota, ni la configuración del sistema. Eso es lo que acota esta entrada.
  Tecnologia: {
    // La raíz del módulo redirige aquí; se apunta directo para no encadenar dos saltos al entrar.
    inicio: "/tecnologia/pendientes",
    // Necesita /envios y /equipos porque desde sus propias pantallas se abre el detalle de un
    // envío y la ficha de un equipo; sin ellas los enlaces de su módulo mueren en /unauthorized.
    rutas: [
      "/tecnologia",
      "/envios",
      "/equipos",
      "/incidencias",
      "/custodia",
      // La campana y "Ver todas" llevan aquí; sin esto el guardián lo devolvía al inicio.
      "/notificaciones",
      "/perfil",
      "/preferencias",
      "/unauthorized",
    ],
    // En el menú solo sus tres módulos. Sin "Envíos": su trabajo con los envíos está en el
    // módulo Tecnología (Por recibir, En revisión, Nuevo envío a filial); la ruta /envios sigue
    // abierta arriba para el detalle que se abre desde allí.
    grupos: ["tecnologia", "equipos", "custodia"],
    // Sin "Dashboard": /dashboard no es suyo y la entrada solo repetía "Por recibir".
    sinDashboard: true,
  },

  Filial: {
    inicio: "/filial",
    // Crear y consultar envíos vive en /envios, pero es parte del trabajo de la filial: son
    // las entradas "Crear envío" y "Mis envíos" de su propio menú.
    // Sin el monitor de custodia: la filial ve la custodia de cada envío en su Resumen.
    rutas: ["/filial", "/envios", "/notificaciones", "/perfil", "/preferencias", "/unauthorized"],
    grupos: ["filial"],
  },

  // El chofer trabaja desde su flota, en una pantalla propia y sin menú. No ve envíos, equipos
  // ni filiales: solo lo que tiene asignado, y eso lo decide el backend.
  Chofer: {
    inicio: "/chofer",
    rutas: ["/chofer", "/unauthorized"],
    grupos: [],
  },

  Transportacion: {
    inicio: "/transportacion",
    // El detalle del envío se abre desde sus propias tablas, así que necesita /envios.
    rutas: [
      "/transportacion",
      "/envios",
      "/custodia",
      "/notificaciones",
      "/perfil",
      "/preferencias",
      "/unauthorized",
    ],
    grupos: ["transportacion", "custodia"],
  },

  // Recoge en Transportación los envíos hacia Tecnología y los entrega allí, desde una pantalla
  // propia sin menú. No ve envíos ni equipos: solo su tramo, y eso lo decide el backend.
  TramiteArchivo: {
    inicio: "/tramite",
    rutas: ["/tramite", "/notificaciones", "/perfil", "/preferencias", "/unauthorized"],
    grupos: ["tramite"],
  },
};

/**
 * Configuración del perfil: null si no tiene restricción, SIN_ACCESO si no se le reconoce.
 *
 * Ojo con el `Object.hasOwn`: el perfil Global vale null a propósito, así que un `??` lo
 * confundiría con "no está en el mapa" y le quitaría el acceso a todo.
 */
export function modulosDe(perfil) {
  if (!perfil) return SIN_ACCESO;
  return Object.hasOwn(MODULOS_POR_PERFIL, perfil) ? MODULOS_POR_PERFIL[perfil] : SIN_ACCESO;
}

/** Dónde debe aterrizar este perfil al entrar al sistema. */
export function inicioDe(perfil) {
  return modulosDe(perfil)?.inicio || "/dashboard";
}

/**
 * Si alguna de las bases cubre la ruta. Una base cubre su propia ruta y todo lo que cuelga de
 * ella, pero no a un hermano con el mismo prefijo: "/filial" no debe cubrir "/filiales".
 */
function cubre(bases, ruta) {
  return bases.some((base) => ruta === base || ruta.startsWith(`${base}/`));
}

/** Si la ruta pertenece a algún módulo que este perfil puede abrir. */
export function rutaPermitida(perfil, ruta) {
  const modulos = modulosDe(perfil);
  if (!modulos)
    return (
      cubre(PERMITIDO_A_SIN_RESTRICCION, ruta) || !cubre(EXCLUIDO_DE_SIN_RESTRICCION.rutas, ruta)
    );
  return cubre(modulos.rutas, ruta);
}

/** Si el menú muestra la entrada "Dashboard" a este perfil. */
export function veDashboard(perfil) {
  return !modulosDe(perfil)?.sinDashboard;
}

/** Si el grupo del menú corresponde a este perfil. */
export function grupoVisible(perfil, clave) {
  const modulos = modulosDe(perfil);
  if (!modulos) return !EXCLUIDO_DE_SIN_RESTRICCION.grupos.includes(clave);
  return modulos.grupos.includes(clave);
}
