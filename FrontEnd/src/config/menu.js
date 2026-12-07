import {
  AlertTriangle,
  Archive,
  ArrowRightLeft,
  Bell,
  Boxes,
  Building,
  Building2,
  CalendarDays,
  Car,
  CheckCheck,
  ClipboardCheck,
  Cpu,
  History,
  Inbox,
  LayoutDashboard,
  List,
  Monitor,
  PackageCheck,
  PackagePlus,
  PackageSearch,
  Radar,
  Route,
  ScanSearch,
  Send,
  Settings,
  ShieldCheck,
  SlidersHorizontal,
  Smartphone,
  SquarePlus,
  Trash2,
  Truck,
  UserRoundPlus,
  Users,
} from "lucide-vue-next";

/**
 * El menú lateral: los módulos y sus pantallas.
 *
 * Vive aquí y no dentro de AppSidebar porque la miga de pan necesita los mismos nombres. Cuando
 * estaba en el componente, la miga leía route.meta.title —que solo tenían 4 de 46 rutas— y decía
 * "Inicio" en casi todo el sistema. La alternativa era repetir cuarenta y dos etiquetas en el
 * router y mantenerlas a mano en dos sitios.
 *
 * El campo `permission` lo resuelve el menú con auth.can(); la miga no lo mira, porque solo
 * nombra la pantalla en la que el usuario ya está.
 */
export const GRUPOS = [
  {
    key: "envios",
    label: "Envíos",
    icon: PackageSearch,
    items: [
      { label: "Todos los envíos", icon: List, to: "/envios" },
      {
        label: "Crear envío",
        icon: PackagePlus,
        to: "/envios/nuevo",
        permission: "canCreateShipment",
      },
    ],
  },
  {
    key: "equipos",
    label: "Equipos",
    icon: Boxes,
    items: [
      { label: "Todos los equipos", icon: Monitor, to: "/equipos" },
      // El inventario lo gobierna Tecnología: la filial no registra equipos, se los asignan.
      {
        label: "Registrar equipo",
        icon: SquarePlus,
        to: "/equipos/nuevo",
        permission: "equipos.gestionar",
      },
      {
        label: "Descarte de equipos",
        icon: Trash2,
        to: "/equipos/descartes",
        permission: "equipos.gestionar",
      },
    ],
  },
  {
    key: "transportacion",
    label: "Transportación",
    icon: Truck,
    items: [
      { label: "Dashboard", icon: LayoutDashboard, to: "/transportacion" },
      {
        label: "Recepción del chofer",
        icon: PackageCheck,
        to: "/transportacion/recepcion-chofer",
        permission: "transportes.confirmar",
      },
      {
        label: "Envíos en ruta",
        icon: Route,
        to: "/transportacion/en-ruta",
        permission: "transportes.gestionar",
      },
      {
        label: "Asignar chofer a envíos",
        icon: UserRoundPlus,
        to: "/transportacion/nuevo",
        permission: "transportes.gestionar",
      },
      {
        label: "Transporte",
        icon: Car,
        to: "/transportacion/vehiculos",
        permission: "transportes.administrar",
      },
      {
        label: "Choferes",
        icon: Users,
        to: "/transportacion/choferes-internos",
        permission: "transportes.administrar",
      },
      {
        label: "Plan del día",
        icon: CalendarDays,
        to: "/transportacion/plan-del-dia",
        permission: "transportes.administrar",
      },
      // La pantalla de cualquier chofer y su historial, en solo consulta (Transportación y el
      // superadministrador; el grupo solo lo ven ellos).
      { label: "Vista del chofer", icon: Smartphone, to: "/transportacion/choferes" },
      {
        label: "Historial de los choferes",
        icon: History,
        to: "/transportacion/choferes/historial",
      },
    ],
  },
  {
    key: "tecnologia",
    label: "Tecnología",
    icon: ClipboardCheck,
    items: [
      { label: "Notificaciones", icon: Bell, to: "/notificaciones" },
      {
        label: "Nuevo envío a filial",
        icon: Send,
        to: "/tecnologia/envios/nuevo",
        permission: "canCreateShipment",
      },
      // El orden es el del recorrido real de un equipo que llega. Las dos primeras son las dos
      // formas de recibir: el privado llega solo desde la filial, el institucional llega por
      // Transportación. Desde cualquiera de las dos se marca conforme o con incidencia.
      {
        label: "Por recibir",
        icon: Inbox,
        to: "/tecnologia/camino",
        permission: "recepciones.gestionar",
      },
      { label: "En revisión", icon: ScanSearch, to: "/tecnologia/revision" },
      { label: "Revisados", icon: CheckCheck, to: "/tecnologia/revisados" },
      { label: "Equipos en Tecnología", icon: Cpu, to: "/tecnologia/equipos" },
      { label: "Incidencias", icon: AlertTriangle, to: "/incidencias" },
    ],
  },
  {
    // Un grupo propio y no una entrada en cada módulo: Global ve todos los grupos y la vería tres veces.
    key: "custodia",
    label: "Custodia",
    icon: ShieldCheck,
    items: [{ label: "Monitor de custodia", icon: Radar, to: "/custodia/monitor" }],
  },
  {
    key: "filial",
    label: "Filial",
    icon: Building2,
    items: [
      // Sin "Mi filial": es el tablero de la filial y ya se abre desde "Dashboard" (AppSidebar).
      {
        label: "Crear envío",
        icon: PackagePlus,
        to: "/envios/nuevo",
        permission: "canCreateShipment",
      },
      { label: "Mis envíos", icon: List, to: "/envios" },
      // Todo lo que llega a la filial lo trae un chofer: se recibe con su QR o su código (o sin
      // ellos, con motivo). Antes había además "Recibir del chofer", que era lo mismo.
      {
        label: "Recibir envíos",
        icon: PackageCheck,
        to: "/filial/recibir-chofer",
        permission: "canReceiveShipment",
      },
      { label: "Mis equipos", icon: Monitor, to: "/filial/equipos" },
      // "Equipos fuera" (/filial/equipos-fuera) se abre solo desde el tablero de la filial.
    ],
  },
  {
    // Trámite y Archivo trabaja en su pantalla sin menú (TramiteLayout). Este grupo es para
    // cuando abre sus avisos —/notificaciones va dentro del layout general— y quiere volver.
    // Sin permiso de grupo: lo acota config/modulos.js (solo TramiteArchivo y Global lo ven), y
    // Global entra a supervisar en solo consulta.
    key: "tramite",
    label: "Trámite y Archivo",
    icon: Archive,
    items: [
      // Quien traslada abre su pantalla de teléfono; el superadministrador, la supervisión dentro
      // del sistema. `global` elige a cuál de los dos ve (igual en "Historial").
      { label: "Por recoger y en traslado", icon: ArrowRightLeft, to: "/tramite", global: false },
      {
        label: "Por recoger y en traslado",
        icon: ArrowRightLeft,
        to: "/tramite-archivo",
        global: true,
      },
      // Un solo "Historial": quien traslada abre el suyo (pantalla del teléfono); el
      // superadministrador, el de todos dentro del sistema. `global` elige a cuál de los dos ve.
      { label: "Historial", icon: History, to: "/tramite/historial", global: false },
      { label: "Historial", icon: History, to: "/tramite-archivo/historial", global: true },
    ],
  },
  {
    key: "catalogos",
    label: "Catálogos",
    icon: Building2,
    permission: "canManageCatalogs",
    // Solo filiales. Las demás entradas apuntaban a la pantalla de "módulo en construcción":
    // ofrecían un catálogo que no existía y no había forma de saberlo hasta entrar.
    items: [{ label: "Filiales", icon: Building, to: "/catalogos/filiales" }],
  },
  {
    // Solo lo ve el perfil Global: ningún otro perfil tiene el grupo "admin" en config/modulos.js.
    // Antes lo ocultaba un permiso que no existía (canViewAudit) y no lo veía nadie. Auditoría e
    // Integraciones se quitaron: llevaban a la pantalla de "módulo en construcción".
    key: "admin",
    label: "Administración",
    icon: Settings,
    items: [
      { label: "Configuración", icon: SlidersHorizontal, to: "/administracion/configuracion" },
    ],
  },
];

/**
 * Pantallas que no van en el menú pero que la miga de pan nombra. "Recibir del chofer" se abre con
 * el QR del chofer, desde la bandeja o desde En ruta; sin esto la miga diría "Dashboard", porque
 * /transportacion/recibir cuelga de /transportacion.
 */
const PANTALLAS_SIN_MENU = [
  { grupo: "transportacion", label: "Recibir del chofer", to: "/transportacion/recibir" },
];

/**
 * Dónde está el usuario, para la miga de pan: ["Módulo", "Pantalla"].
 *
 * Una pantalla puede estar en dos módulos —"Crear envío" aparece en Envíos y en Filial— y aquí
 * gana el primero. Da igual cuál: el nombre de la pantalla es el mismo y es lo que el usuario
 * reconoce.
 */
export function migaDeRuta(path, titulo = "") {
  const sinMenu = PANTALLAS_SIN_MENU.find((pantalla) => pantalla.to === path);
  if (sinMenu) return [GRUPOS.find((g) => g.key === sinMenu.grupo).label, sinMenu.label];

  for (const grupo of GRUPOS) {
    const exacta = grupo.items.find((item) => item.to === path);
    if (exacta) return [grupo.label, exacta.label];
  }

  // Las pantallas de detalle no están en el menú: /envios/123 cuelga de /envios. Se busca el
  // prefijo más largo para que /tecnologia/envios/nuevo no acabe bajo /tecnologia.
  let mejor = null;
  for (const grupo of GRUPOS) {
    for (const item of grupo.items) {
      if (!path.startsWith(`${item.to}/`)) continue;
      if (!mejor || item.to.length > mejor.item.to.length) mejor = { grupo, item };
    }
  }
  if (mejor) return [mejor.grupo.label, mejor.item.label, titulo].filter(Boolean);

  // Y si la ruta no cuelga de ninguna entrada -/tecnologia/recepciones/9 no está en el menú-,
  // al menos se nombra el módulo por el primer tramo de la URL.
  const modulo = path.split("/").filter(Boolean)[0];
  const raiz = `/${modulo}`;
  const grupo = modulo
    ? GRUPOS.find((g) => g.items.some((item) => item.to === raiz || item.to.startsWith(`${raiz}/`)))
    : null;
  if (grupo) return [grupo.label, titulo].filter(Boolean);

  return titulo ? [titulo] : [];
}
