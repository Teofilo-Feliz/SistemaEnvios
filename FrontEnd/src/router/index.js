import { createRouter, createWebHistory } from "vue-router";
import AppLayout from "@/layouts/AppLayout.vue";
import { useAuthStore } from "@/stores/authStore";
import { useReglasStore } from "@/stores/reglasStore";
import { useEstadosStore } from "@/stores/estadosStore";
import { rutaPermitida } from "@/config/modulos";
import { userManager } from "@/services/authService";
const PlaceholderView = () => import("@/views/PlaceholderView.vue");
const routes = [
  {
    path: "/callback",
    name: "Callback",
    component: () => import("@/views/auth/OidcCallbackView.vue"),
  },
  {
    path: "/silent-renew",
    name: "SilentRenew",
    component: () => import("@/views/auth/OidcSilentRenewView.vue"),
  },
  {
    path: "/signed-out",
    name: "SignedOut",
    component: () => import("@/views/auth/SignedOutView.vue"),
  },
  { path: "/logout", name: "Logout", component: () => import("@/views/auth/LogoutView.vue") },
  {
    path: "/unauthorized",
    name: "Unauthorized",
    component: () => import("@/views/auth/UnauthorizedView.vue"),
  },
  // AuthManager no responde: se explica en vez de dejar la pantalla en blanco. Pública, porque
  // justamente no hay sesión posible.
  {
    path: "/servicio-no-disponible",
    name: "AuthNoDisponible",
    component: () => import("@/views/auth/AuthNoDisponibleView.vue"),
  },
  {
    path: "/login",
    name: "login",
    component: () => import("@/views/auth/LoginView.vue"),
  },
  // La raíz no decide aquí a dónde va el usuario. Un `redirect` se evalúa al resolver la ruta,
  // antes de que el guard cargue el perfil, así que siempre veía perfilNombre en null y elegía
  // el destino equivocado. Ahora solo aterriza, y el guard —que sí tiene el perfil— redirige.
  // El guard siempre redirige desde aquí, así que este componente no llega a verse; es solo
  // para que la ruta resuelva. No puede ser una pantalla con lógica propia.
  {
    path: "/",
    name: "inicio",
    component: { template: '<div class="page-loading">Entrando…</div>' },
  },
  {
    path: "/",
    component: AppLayout,
    children: [
      {
        path: "dashboard",
        name: "dashboard",
        component: () => import("@/views/dashboard/DashboardView.vue"),
        meta: { permission: "envios.consultar" },
      },
      {
        path: "envios",
        name: "envios",
        component: () => import("@/views/envios/EnviosList.vue"),
        meta: { permission: "envios.consultar" },
      },
      {
        path: "envios/nuevo",
        name: "envio-create",
        component: () => import("@/views/envios/EnvioCreate.vue"),
        meta: { permission: "envios.crear" },
      },
      {
        path: "envios/:id",
        name: "envio-detail",
        component: () => import("@/views/envios/EnvioDetail.vue"),
        meta: { permission: "envios.consultar", title: "Detalle del envío" },
      },
      {
        path: "tecnologia/envios/nuevo",
        name: "technology-shipment-create",
        component: () => import("@/views/envios/EnvioCreate.vue"),
        meta: { permission: "envios.crear" },
      },
      {
        // "Mis equipos" de la filial: la pantalla de Equipos, que el backend acota a los suyos.
        path: "filial/equipos",
        name: "filial-equipos",
        component: () => import("@/views/equipos/EquiposList.vue"),
        meta: { permission: "envios.consultar", title: "Mis equipos" },
      },
      {
        path: "filial/equipos-fuera",
        name: "filial-equipos-fuera",
        component: () => import("@/views/filial/FilialEquiposFuera.vue"),
        meta: { permission: "envios.consultar", title: "Equipos fuera de la filial" },
      },
      {
        // La lista de antes: ahora se recibe todo en "Recibir envíos". Se deja la ruta para los
        // enlaces y marcadores que la usaban.
        path: "filial/recepciones",
        name: "filial-receptions",
        redirect: "/filial/recibir-chofer",
      },
      {
        path: "envios/:id/editar",
        name: "envio-edit",
        component: () => import("@/views/envios/EnvioCreate.vue"),
        meta: { permission: "envios.editar", title: "Editar envío" },
      },
      {
        path: "equipos",
        name: "equipos",
        component: () => import("@/views/equipos/EquiposList.vue"),
        meta: { permission: "envios.consultar" },
      },
      {
        path: "equipos/nuevo",
        name: "equipo-create",
        component: () => import("@/views/equipos/EquipoCreate.vue"),
        meta: { permission: "equipos.gestionar" },
      },
      {
        // Quitar un equipo de su filial o descartarlo: inventario de Tecnología.
        path: "equipos/descartes",
        name: "equipos-descartes",
        component: () => import("@/views/equipos/EquiposDescartes.vue"),
        meta: { permission: "equipos.gestionar" },
      },
      {
        path: "equipos/:id",
        name: "equipo-detail",
        component: () => import("@/views/equipos/EquipoDetail.vue"),
        meta: { permission: "envios.consultar", title: "Detalle del equipo" },
      },
      {
        path: "transportacion",
        name: "transportacion",
        component: () => import("@/views/transportacion/TransportacionDashboard.vue"),
        meta: { permission: "envios.consultar" },
      },
      {
        // Qué pasó con la custodia: escaneos, confirmaciones, alertas. El chofer no entra (modulos.js).
        path: "custodia/monitor",
        name: "custodia-monitor",
        component: () => import("@/views/custodia/MonitorCustodia.vue"),
        meta: { permission: "envios.consultar", title: "Monitor de custodia" },
      },
      {
        // La pantalla de cualquier chofer y su historial, en solo consulta, dentro del sistema
        // (no en la pantalla del teléfono del chofer). Transportación y el superadministrador.
        path: "transportacion/choferes",
        name: "transportacion-choferes",
        component: () => import("@/views/transportacion/TransportacionChoferes.vue"),
        meta: {
          permission: ["transportes.gestionar", "transportes.confirmar", "envios.consultar"],
          title: "Vista del chofer",
        },
      },
      {
        path: "transportacion/choferes/historial",
        name: "transportacion-choferes-historial",
        component: () => import("@/views/transportacion/TransportacionHistorialChoferes.vue"),
        meta: {
          permission: ["transportes.gestionar", "transportes.confirmar", "envios.consultar"],
          title: "Historial de los choferes",
        },
      },
      {
        // Lo pendiente de todo Trámite y Archivo (por recoger, en traslado, por confirmar), dentro
        // del sistema y filtrable por usuario. Solo el superadministrador: la vista manda a
        // cualquier otro a /tramite, su pantalla de teléfono.
        path: "tramite-archivo",
        name: "tramite-archivo",
        component: () => import("@/views/tramite/TramiteSupervision.vue"),
        meta: { permission: "envios.consultar", title: "Por recoger y en traslado" },
      },
      {
        // El historial de todo Trámite y Archivo, dentro del sistema (no en la pantalla del
        // teléfono de Trámite). Solo el superadministrador: la vista manda a cualquier otro a
        // /tramite/historial, y el servidor solo le da a Global lo de los demás.
        path: "tramite-archivo/historial",
        name: "tramite-archivo-historial",
        component: () => import("@/views/tramite/TramiteHistorialSupervision.vue"),
        meta: { permission: "envios.consultar", title: "Historial de Trámite y Archivo" },
      },
      {
        // Lo que va en camino: problemas que reportan los choferes y cambios de chofer.
        path: "transportacion/en-ruta",
        name: "transportacion-en-ruta",
        component: () => import("@/views/transportacion/TransportacionEnRuta.vue"),
        meta: { permission: "transportes.gestionar" },
      },
      {
        // Transportación confirma lo que el chofer dejó en la sede. Se llega por el QR del chofer
        // (?token=), desde la bandeja (?envios=1,2) o desde En ruta (?envios=1&respaldo=1).
        path: "transportacion/recibir",
        name: "transportacion-recibir",
        component: () => import("@/views/transportacion/TransportacionRecibirChofer.vue"),
        meta: { permission: "transportes.confirmar" },
      },
      // "Operaciones" se quitó: repetía lo que ya hacen el tablero, Recepción del chofer, En ruta
      // y Asignar chofer. La ruta vieja lleva al tablero para no romper enlaces guardados.
      { path: "transportacion/operaciones", redirect: "/transportacion" },
      {
        path: "transportacion/nuevo",
        name: "transportacion-create",
        component: () => import("@/views/transportacion/TransportacionCreate.vue"),
        meta: { permission: "transportes.gestionar" },
      },
      {
        // Los vehículos de la institución (pantalla Transporte): también es mantener la flota.
        path: "transportacion/vehiculos",
        name: "transportacion-vehiculos",
        component: () => import("@/views/transportacion/TransportacionVehiculos.vue"),
        meta: { permission: "transportes.administrar", title: "Transporte" },
      },
      {
        // Los choferes son de Transportación, no un catálogo general de Tecnología. Exige
        // 'transportes.administrar', que es mantener la flota; 'transportes.gestionar' es otra
        // cosa y lo tienen las filiales para sus envíos.
        path: "transportacion/choferes-internos",
        name: "transportacion-choferes-internos",
        component: () => import("@/views/transportacion/TransportacionChoferesInternos.vue"),
        meta: { permission: "transportes.administrar" },
      },
      {
        // Solo la planificación del día: con qué vehículo sale cada chofer y qué filiales visita.
        path: "transportacion/plan-del-dia",
        name: "transportacion-plan-del-dia",
        component: () => import("@/views/transportacion/TransportacionPlanDelDia.vue"),
        meta: { permission: "transportes.administrar", title: "Plan del día" },
      },
      // La pantalla vieja de "Transportes y choferes" redirige para no romper enlaces guardados.
      { path: "transportacion/catalogos", redirect: "/transportacion/vehiculos" },
      // El descarte de casos desapareció: se quita de la filial o se descarta desde Equipos.
      // La ruta vieja redirige para no romper enlaces guardados.
      { path: "tecnologia/descartes", redirect: "/equipos/descartes" },
      {
        // Una sola bandeja para todos los perfiles: el servidor decide qué avisos le tocan a
        // cada uno. La ruta vieja de Tecnología redirige aquí para no romper enlaces guardados.
        path: "notificaciones",
        name: "notificaciones",
        // Trámite y Archivo solo tiene tramite.traslado: entra igual (en el backend, la política
        // notificaciones.propias de api/notificaciones/mias, lo único que llama esta pantalla).
        component: () => import("@/views/tecnologia/TecnologiaNotificaciones.vue"),
        meta: { permission: ["envios.consultar", "tramite.traslado"] },
      },
      { path: "tecnologia/notificaciones", redirect: "/notificaciones" },
      // Una sola pantalla de recepción para las dos direcciones del flujo: el backend ya
      // distingue por dirección qué estados admiten recibir y verificar.
      {
        path: "tecnologia/recepciones/:envioId",
        name: "tecnologia-reception",
        component: () => import("@/views/recepciones/RecepcionEnvio.vue"),
        meta: { permission: "recepciones.gestionar", title: "Recepción" },
      },
      {
        // Tablero propio de la filial. Consultar envíos basta: el resto del módulo son las
        // pantallas que ya existen, acotadas por el alcance del backend.
        path: "filial",
        name: "filial",
        component: () => import("@/views/filial/FilialDashboard.vue"),
        meta: { permission: "envios.consultar", title: "Dashboard" },
      },
      {
        // La filial confirma lo que el chofer le dejó: con el QR de su teléfono (?token=), con el
        // código corto (?codigo= o escrito aquí) o sin ellos (?envios=1,2, con motivo). Sin nada,
        // la bandeja. El QR lo abre la cámara del teléfono sin pasar por el menú.
        path: "filial/recibir-chofer",
        name: "filial-recibir-chofer",
        component: () => import("@/views/filial/FilialRecibirChofer.vue"),
        meta: { permission: "recepciones.gestionar", title: "Recibir envíos" },
      },
      {
        path: "filial/recepciones/:envioId",
        name: "filial-reception",
        component: () => import("@/views/recepciones/RecepcionEnvio.vue"),
        meta: { permission: "recepciones.gestionar", title: "Recepción" },
      },
      // Las cuatro pantallas del modulo apilaban su contenido en una sola vista y se
      // distinguian por un "?view=" que el componente nunca leia: elegias una y salian todas.
      // Con ruta propia cada una carga lo suyo y el menu marca la activa sin ambiguedad.
      { path: "tecnologia", redirect: "/tecnologia/pendientes" },
      {
        // Soporte confirma lo que entrega Trámite y Archivo: con el QR de su teléfono (?token=),
        // con el código corto (?codigo= o escrito aquí) o desde la bandeja sin código
        // (?envios=1,2, con motivo). El QR lo abre la cámara del teléfono sin pasar por el menú:
        // si no hay sesión, el guardián vuelve aquí con la misma URL tras iniciar sesión.
        path: "tecnologia/recibir-tramite",
        name: "tecnologia-recibir-tramite",
        component: () => import("@/views/tecnologia/TecnologiaRecibirTramite.vue"),
        meta: { permission: "recepciones.gestionar", title: "Recibir de Trámite" },
      },
      {
        // Los envios por transporte privado no pasan por Transportacion: llegan directo desde la
        // filial, y es Tecnologia quien registra su llegada. Sin esta pantalla el envio quedaba
        // EN_TRANSITO sin aparecer en ningun modulo.
        path: "tecnologia/camino",
        name: "tecnologia-camino",
        component: () => import("@/views/tecnologia/TecnologiaEnvios.vue"),
        meta: { permission: "recepciones.gestionar", vista: "camino" },
      },
      {
        path: "tecnologia/pendientes",
        name: "tecnologia-pendientes",
        component: () => import("@/views/tecnologia/TecnologiaEnvios.vue"),
        meta: { permission: "envios.consultar", vista: "pendientes" },
      },
      {
        path: "tecnologia/revision",
        name: "tecnologia-revision",
        component: () => import("@/views/tecnologia/TecnologiaEnvios.vue"),
        meta: { permission: "envios.consultar", vista: "revision" },
      },
      {
        path: "tecnologia/revisados",
        name: "tecnologia-revisados",
        component: () => import("@/views/tecnologia/TecnologiaEnvios.vue"),
        meta: { permission: "envios.consultar", vista: "revisados" },
      },
      {
        path: "tecnologia/equipos",
        name: "tecnologia-equipos",
        component: () => import("@/views/tecnologia/TecnologiaEquipos.vue"),
        meta: { permission: "envios.consultar" },
      },
      {
        path: "incidencias",
        name: "incidencias",
        component: () => import("@/views/incidencias/IncidenciasView.vue"),
        meta: { permission: "envios.consultar" },
      },
      {
        // La ruta vieja vivía en Catálogos. Se conserva como redirección para que no se
        // rompan los enlaces guardados ni las pestañas que alguien tenga abiertas.
        path: "catalogos/transportes",
        redirect: "/transportacion/vehiculos",
      },
      {
        path: "catalogos/filiales",
        name: "catalogos-filiales",
        component: () => import("@/views/catalogos/FilialesCatalogo.vue"),
        meta: { permission: "catalogos.administrar", title: "Filiales" },
      },
      {
        // Los tiempos de alertas pasaron al módulo de Configuración. Se conserva la ruta vieja
        // para no romper enlaces guardados.
        path: "catalogos/parametros",
        redirect: { name: "administracion-configuracion", query: { seccion: "alertas" } },
      },
      {
        // Filiales es el único catálogo con pantalla; el resto de secciones que existían
        // llevaban al "módulo en construcción". Cualquier otra URL bajo /catalogos aterriza
        // aquí en vez de mostrar una pantalla vacía.
        path: "catalogos/:section?",
        redirect: { name: "catalogos-filiales" },
      },
      {
        // Solo el perfil Global llega aquí: ningún otro perfil tiene /administracion entre sus
        // rutas (config/modulos.js), y el backend lo vuelve a exigir en cada cambio.
        path: "administracion/configuracion",
        name: "administracion-configuracion",
        component: () => import("@/views/administracion/ConfiguracionView.vue"),
        meta: { permission: "envios.consultar", title: "Configuración" },
      },
      {
        path: "administracion/:section?",
        redirect: { name: "administracion-configuracion" },
      },
      {
        path: "perfil",
        name: "profile",
        component: PlaceholderView,
        // api/perfil no exige permiso (solo sesión); aquí basta cualquiera de los dos.
        meta: { permission: ["envios.consultar", "tramite.traslado"], title: "Mi perfil" },
      },
      {
        path: "preferencias",
        name: "preferences",
        // Preferencias de este dispositivo (hoy, el sonido de las notificaciones). Cualquier
        // usuario con la campana la necesita: también Trámite y Archivo (tramite.traslado), que
        // además tiene el mismo interruptor al pie de su panel de avisos.
        component: () => import("@/views/perfil/PreferenciasView.vue"),
        meta: { permission: ["envios.consultar", "tramite.traslado"], title: "Preferencias" },
      },
    ],
  },
  // El chofer trabaja desde su flota en una pantalla propia, sin el menú del sistema. La ruta de
  // la entrega es la que va dentro del QR: si el chofer no tiene sesión, el guard lo manda a
  // iniciarla con esta misma dirección y AuthManager lo devuelve aquí.
  {
    path: "/chofer",
    component: () => import("@/layouts/ChoferLayout.vue"),
    children: [
      {
        path: "",
        name: "chofer-envios",
        component: () => import("@/views/chofer/ChoferMisEnvios.vue"),
        meta: { permission: "transportes.chofer" },
      },
      {
        path: "historial",
        name: "chofer-historial",
        component: () => import("@/views/chofer/ChoferHistorial.vue"),
        meta: { permission: "transportes.chofer" },
      },
      {
        path: "envios/:id(\\d+)/problema",
        name: "chofer-problema",
        component: () => import("@/views/chofer/ChoferReportarProblema.vue"),
        meta: { permission: "transportes.chofer" },
      },
      {
        path: "entrega/:token",
        name: "chofer-entrega",
        component: () => import("@/views/chofer/ChoferEntrega.vue"),
        meta: { permission: "transportes.chofer" },
      },
      {
        // QR de una salida: varios envíos que Transportación le entregó juntos.
        path: "salida/:token",
        name: "chofer-salida",
        component: () => import("@/views/chofer/ChoferSalida.vue"),
        meta: { permission: "transportes.chofer" },
      },
    ],
  },
  // Trámite y Archivo recoge en Transportación y entrega en Tecnología desde el teléfono: la misma
  // pantalla sin menú que el chofer. "Recoger" recibe los envíos elegidos en ?envios=1,2,3.
  {
    path: "/tramite",
    component: () => import("@/layouts/TramiteLayout.vue"),
    children: [
      {
        path: "",
        name: "tramite-inicio",
        component: () => import("@/views/tramite/TramiteInicio.vue"),
        // El superadministrador (Global) la abre en solo consulta para supervisar: el backend le
        // deja leer (política tramite.consulta) pero no operar; sí volver a mostrar o generar el
        // código de una entrega por confirmar (política tramite.renovar), para destrabar la ajena.
        meta: { permission: ["tramite.traslado", "envios.consultar"] },
      },
      {
        path: "recoger",
        name: "tramite-recoger",
        component: () => import("@/views/tramite/TramiteRecoger.vue"),
        meta: { permission: "tramite.traslado" },
      },
      {
        path: "historial",
        name: "tramite-historial",
        component: () => import("@/views/tramite/TramiteHistorial.vue"),
        // Como el inicio: el superadministrador (Global) lo consulta sin operar, el de todos.
        meta: { permission: ["tramite.traslado", "envios.consultar"] },
      },
    ],
  },
  // Igual que la raíz: una URL inexistente aterriza y el guard decide con el perfil ya cargado.
  {
    path: "/:pathMatch(.*)*",
    name: "no-encontrado",
    component: { template: '<div class="page-loading">Entrando…</div>' },
  },
];
// "Recepción del chofer": lo entregado a un chofer que aún no confirma; Transportación puede
// confirmar en su nombre. La bandeja de llegadas se retiró en la Fase 7: el chofer da el envío
// por entregado en la sede desde su teléfono.
routes
  .find((route) => route.component === AppLayout)
  ?.children.push({
    path: "transportacion/recepcion-chofer",
    name: "transportacion-custodia",
    component: () => import("@/views/transportacion/TransportacionBandeja.vue"),
    meta: { permission: "transportes.confirmar" },
  });
const router = createRouter({
  history: createWebHistory(),
  routes,
  scrollBehavior: () => ({ top: 0 }),
});
const publicRoutes = ["Callback", "SilentRenew", "Logout", "SignedOut", "AuthNoDisponible"];
router.beforeEach(async (to) => {
  const auth = useAuthStore();
  if (publicRoutes.includes(to.name)) return true;
  if (!auth.isAuthenticated) await auth.checkSession();
  // Los permisos efectivos los resuelve el backend a partir de la posicion: sin el perfil
  // cargado, auth.can() responderia con los permisos de otra aplicacion que trae el token.
  // Las reglas configurables (mínimo de un motivo, topes, días del historial) llegan antes de abrir
  // la primera pantalla, para que la que calcula un rango inicial o avisa un mínimo ya use el valor
  // vigente; van a la par con el perfil, que no las necesita. Después se actualizan en segundo
  // plano al navegar, sin esperar (reglasStore). Si fallan, quedan los valores de siempre.
  if (auth.isAuthenticated) {
    await Promise.all([auth.perfil ? null : auth.cargarPerfil(), useReglasStore().cargar()]);
    // Los nombres de los estados, una vez por sesión y sin esperarlos: mientras llegan, las
    // etiquetas usan los de siempre, que son los mismos que la base tiene sembrados.
    useEstadosStore().cargar();
  }
  // Con AuthManager configurado, /login no es una pantalla: se inicia sesión en AuthManager.
  // Un enlace o marcador viejo a /login mostraba el botón "Continuar con AuthManager" en vez de
  // llevar directo. Excepción: si se llegó aquí porque falló el retorno de AuthManager
  // (?error=callback), redirigir otra vez podría entrar en bucle; ahí sí se muestra la pantalla.
  if (to.name === "login") {
    if (!userManager || to.query.error) return true;
    if (auth.isAuthenticated) return { name: "inicio" };
    await auth.forceLogoutAndRedirectToLogin();
    return false;
  }
  if (!auth.isAuthenticated) {
    if (userManager) {
      await auth.forceLogoutAndRedirectToLogin(to.fullPath);
      return false;
    }
    return { name: "login" };
  }
  if (to.name === "Unauthorized") return true;

  // "Llévame a donde me toca". Se resuelve aquí y no en un redirect de la ruta porque este es
  // el primer punto donde el perfil ya está cargado. Un perfil que el backend no supo
  // clasificar aterriza en /unauthorized, no en el tablero general.
  if (to.name === "inicio" || to.name === "no-encontrado") return { path: auth.moduloInicio };

  // QR de un solo uso: abrir el QR o su código sin permiso lo rechaza el servidor, que registra el
  // intento (ESCANEO_NO_AUTORIZADO). Por eso estas pantallas, solo cuando traen el QR o el
  // código, pasan con cualquier sesión: la vista muestra el 403 del servidor con "Volver" y no ve
  // nada del lote. Sin ?token=/?codigo= (bandeja, ?envios=) siguen el perfil y el permiso de siempre.
  // La sede solo admite ?token=: su código se escribe en la bandeja.
  const conValor = (k) => typeof to.query[k] === "string" && to.query[k].trim() !== "";
  const conQrOCodigo = conValor("token") || conValor("codigo");
  const abreQr =
    (to.path === "/transportacion/recibir" && conValor("token")) ||
    (to.path === "/tecnologia/recibir-tramite" && conQrOCodigo) ||
    (to.path === "/filial/recibir-chofer" && conQrOCodigo);
  if (abreQr) return true;

  // Cada perfil trabaja dentro de su módulo. Ocultarlo del menú no basta: la URL escrita a
  // mano o un enlace viejo llegarían igual.
  // La pantalla del chofer va por permiso, no por perfil: alguien con rol de Transportación (o de
  // filial) y además de chofer resuelve al perfil mayor, pero sigue siendo chofer al escanear.
  const esPantallaDeChofer = to.path === "/chofer" || to.path.startsWith("/chofer/");
  const choferAutorizado = esPantallaDeChofer && auth.can("transportes.chofer");
  if (!choferAutorizado && !rutaPermitida(auth.perfilNombre, to.path)) {
    const inicio = auth.moduloInicio;
    return { path: inicio === to.path ? "/unauthorized" : inicio };
  }

  // meta.permission es un permiso o una lista de permisos de la que basta uno.
  const permission = to.meta.permission;
  if (!permission || [].concat(permission).some((p) => auth.can(p))) return true;
  const inicio = auth.moduloInicio;
  return { path: inicio === to.path ? "/unauthorized" : inicio };
});
export default router;
