<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import Swal from "sweetalert2";
import {
  MapPin,
  Package,
  Pencil,
  Printer,
  RefreshCw,
  Route,
  Send,
  Undo2,
  UserRoundCog,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import StatusBadge from "@/components/common/StatusBadge.vue";
import ShipmentTimeline from "@/components/envios/ShipmentTimeline.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import EquipoInfoCard from "@/components/equipos/EquipoInfoCard.vue";
import ModalCard from "@/components/common/ModalCard.vue";
import PanelEntregaChofer from "@/components/custodia/PanelEntregaChofer.vue";
import LineaDeTiempoEnvio from "@/components/custodia/LineaDeTiempoEnvio.vue";
import { envioService } from "@/services/envioService";
import { custodiaService } from "@/services/custodiaService";
import { equipoService } from "@/services/equipoService";
import { transporteService } from "@/services/transporteService";
import { catalogoService } from "@/services/catalogoService";
import { filas } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { isInternalTransport, isPrivateTransport } from "@/utils/transport";
import { TIPO_CEDULA, etiquetaDocumento } from "@/utils/documento";
import { planDiaService } from "@/services/planDiaService";
import { pedirViajeEmergencia, textoSolicitudAbierta } from "@/utils/viajeEmergencia";
import { confirmAction, escapeHtml, notifyNotificationsChanged } from "@/utils/confirm";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { useAvisoSinPlan } from "@/composables/useAvisoSinPlan";
import { AMBITO_TRAMO, cargarTiposIncidencia, tiposActivos } from "@/utils/tiposIncidencia";
// El diálogo de entrega usa .confirm-overlay/.confirm-dialog, que viven en esta hoja. Sin el
// import, al abrir el detalle directamente (sin pasar antes por una pantalla de crear) el
// diálogo salía sin estilos.
import "@/assets/styles/shipment-create.css";

const route = useRoute();
const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
const { confirmarSinPlan } = useAvisoSinPlan();
const deliveryOpen = ref(false);
const delivering = ref(false);
const registeringArrival = ref(false);
const cambiandoChofer = ref(false);
const tab = ref("summary");
const loading = ref(true);
const shipment = ref(null);
const locations = ref([]);
const states = ref([]);
const equipment = ref([]);
const equipoDetails = ref({});
const equipoTypes = ref([]);
const selectedEquipoId = ref(null);
const history = ref([]);
const transport = ref(null);
const reception = ref(null);
const incidents = ref([]);
// Equipos marcados con incidencia al recibirlos, que es lo que explica el estado en rojo.
const incidenciasRecepcion = ref([]);
const tabs = [
  ["summary", "Resumen"],
  ["equipment", "Equipos"],
  ["transport", "Transportación"],
  ["reception", "Recepción"],
  ["history", "Historial"],
  ["linea", "Línea de tiempo"],
  ["incidents", "Incidencias"],
];
const equipCols = [
  { key: "equipment", label: "Equipo" },
  { key: "serial", label: "Serial" },
  { key: "asset", label: "Código activo" },
  { key: "ticket", label: "Ticket" },
  { key: "observations", label: "Observaciones" },
];
const locationName = (id) =>
  locations.value.find((x) => x.ubicacionId === id)?.nombre || `Ubicación #${id}`;
const stateCode = (id) => states.value.find((x) => x.estadoEnvioId === id)?.codigo || "";
const stateName = (id) => states.value.find((x) => x.estadoEnvioId === id)?.nombre || stateCode(id);
const esEnvioHaciaFilial = computed(() => {
  const direccion = shipment.value?.direccion;
  return (
    direccion === 2 ||
    String(direccion).toLowerCase() === "haciafilial" ||
    String(direccion).toLowerCase().includes("filial")
  );
});
const flowLabel = computed(() =>
  esEnvioHaciaFilial.value ? "Tecnología → Filial" : "Filial → Tecnología",
);
// Editable mientras no haya empezado a moverse. Cada dirección tiene su estado de partida:
// la filial prepara en EN_FILIAL y Tecnología en PREPARACION_TECNOLOGIA.
const esEditable = computed(() =>
  ["EN_FILIAL", "PREPARACION_TECNOLOGIA"].includes(stateCode(shipment.value?.estadoEnvioId)),
);
const ESTADOS_CON_INCIDENCIA = ["RECIBIDO_FILIAL_INCIDENCIA", "RECIBIDO_TECNOLOGIA_INCIDENCIA"];

// El regreso a quien entregó porque la entrega al chofer no se completó. Sin esto se veía igual
// que el "En filial" de cuando se creó el envío.
const destinoDevolucion = {
  EN_FILIAL: "Devuelto a la filial",
  EN_TRANSPORTACION: "Devuelto a Transportación",
  // Cambio de chofer en ruta que el nuevo no aceptó: lo sigue teniendo el chofer anterior.
  INCIDENCIA_TRANSPORTACION: "Vuelve al chofer anterior",
};
const motivoDevolucion = {
  RECHAZO: "Rechazado por el chofer",
  VENCIMIENTO: "QR vencido sin escanear",
};
const etiquetaPaso = (x) =>
  x.devolucion
    ? `${destinoDevolucion[stateCode(x.estadoEnvioId)] || "Devuelto"} · ${motivoDevolucion[x.devolucion] || x.devolucion}`
    : // El nombre que el estado tenía cuando ocurrió el paso: renombrarlo no reescribe el historial.
      x.nombreEstado || stateName(x.estadoEnvioId);
const events = computed(() =>
  history.value.map((x) => ({
    label: etiquetaPaso(x),
    devolucion: Boolean(x.devolucion),
    date: new Date(x.fecha).toLocaleString("es-DO"),
    // Antes se mostraba el id del usuario, que sin sincronización con AuthManager no se
    // resuelve a un nombre. La observación del movimiento sí explica qué pasó.
    nota: x.observaciones || "",
    incidencia: ESTADOS_CON_INCIDENCIA.includes(stateCode(x.estadoEnvioId)),
    current: x.estadoEnvioId === shipment.value?.estadoEnvioId,
  })),
);

// El botón del recorrido abre las incidencias sin sacar al usuario de donde está mirando.
const incidenciasAbiertas = ref(false);
const verSinValidar = computed(() => auth.esGlobal);
const hayTicketsSinValidar = computed(
  () => verSinValidar.value && equipment.value.some((x) => x.ticketSinValidar),
);
// La asociación envío-equipo solo trae el equipoId; la marca, el modelo y el serial salen
// del equipo, que se carga aparte (equipoDetails) para no mostrar "Equipo #12".
const mappedEquipment = computed(() =>
  equipment.value.map((x) => {
    const detalle = equipoDetails.value[x.equipoId];
    return {
      id: x.equipoId,
      equipment: detalle ? `${detalle.marca} ${detalle.modelo}` : `Equipo #${x.equipoId}`,
      serial: detalle?.numeroSerie || "—",
      asset: detalle?.codigoActivo || "—",
      // Entró con la validación de GLPI apagada desde Configuración y aún no se revalidó.
      // Solo lo ve el Global, que es quien revalida; a él además le llega en la campana.
      ticket:
        verSinValidar.value && x.ticketSinValidar
          ? `${x.numeroTicket} · sin validar en GLPI`
          : x.numeroTicket || "—",
      observations: x.observaciones || "—",
    };
  }),
);
const equipoSeleccionado = computed(() =>
  selectedEquipoId.value ? equipoDetails.value[selectedEquipoId.value] || null : null,
);
const tipoDeEquipo = (equipo) =>
  equipoTypes.value.find((x) => x.tipoEquipoId === equipo.tipoEquipoId)?.nombre || "Equipo";
// Si el detalle no quedó cacheado (esa consulta falló al abrir la pestaña), se pide ahora:
// sin esto el ojito no abriría nada y el usuario no sabría por qué.
async function verEquipo(row) {
  if (!equipoDetails.value[row.id]) {
    try {
      const { data } = await equipoService.get(row.id);
      equipoDetails.value = { ...equipoDetails.value, [data.equipoId]: data };
    } catch (error) {
      ui.showToast(
        error.userMessage || "No fue posible cargar la información del equipo.",
        "error",
      );
      return;
    }
  }
  selectedEquipoId.value = row.id;
}
// Cada equipo se pide por separado: no hay endpoint que devuelva el detalle de varios a la
// vez. Un fallo puntual no rompe la pestaña, solo deja esa fila con el identificador.
async function cargarEquipos() {
  selectedEquipoId.value = null;
  const ids = [...new Set(equipment.value.map((x) => x.equipoId))];
  if (!ids.length) {
    equipoDetails.value = {};
    return;
  }
  const [detalles, tipos] = await Promise.all([
    Promise.all(ids.map((id) => equipoService.get(id).catch(() => null))),
    catalogoService.allTypes().catch(() => []),
  ]);
  equipoDetails.value = Object.fromEntries(
    detalles.filter(Boolean).map((respuesta) => [respuesta.data.equipoId, respuesta.data]),
  );
  equipoTypes.value = tipos;
}

async function load() {
  // Solo la primera carga (o al pasar a otro envío) tapa la pantalla. Un refresco la dejaba en
  // blanco y desmontaba el panel del QR a mitad de una consulta.
  loading.value = String(shipment.value?.envioId) !== String(route.params.id);
  try {
    const requests = [
      envioService.get(route.params.id),
      catalogoService.locations({ pageSize: 100 }),
      catalogoService.states({ pageSize: 100 }),
      envioService.equipment(route.params.id, { pageSize: 100 }),
      envioService.history(route.params.id, { pageSize: 100 }),
      transporteService.getByEnvio(route.params.id),
      envioService.reception(route.params.id),
      envioService.incidents(route.params.id, { pageSize: 100 }),
      envioService.receptionIncidents(route.params.id, { pageSize: 100 }),
    ];
    const [
      detail,
      locationResult,
      stateResult,
      equipmentResult,
      historyResult,
      transportResult,
      receptionResult,
      incidentsResult,
      recepcionIncidentsResult,
    ] = await Promise.all(requests.map((request) => request.catch(() => ({ data: null }))));
    shipment.value = detail.data;
    locations.value = filas(locationResult);
    states.value = filas(stateResult);
    equipment.value = filas(equipmentResult);
    await cargarEquipos();
    history.value = filas(historyResult);
    transport.value = transportResult.data;
    reception.value = receptionResult.data;
    incidents.value = filas(incidentsResult);
    incidenciasRecepcion.value = filas(recepcionIncidentsResult);
  } catch (error) {
    ui.showToast(error.userMessage || "No fue posible cargar el envío.", "error");
  } finally {
    loading.value = false;
  }
}
// Envío interno listo para salir: la filial lo entrega en la ida (EN_FILIAL) y Transportación
// en la vuelta (EN_TRANSPORTACION, con el chofer ya asignado).
// La ida que la filial está por entregar (hacia Tecnología, todavía en la filial).
const idaEnFilial = computed(
  () =>
    Boolean(shipment.value) &&
    !esEnvioHaciaFilial.value &&
    stateCode(shipment.value.estadoEnvioId) === "EN_FILIAL",
);
// Se creó sin transporte porque ese día no había chofer para la filial: espera chofer, que se
// elige al entregar entre los de la ruta de hoy.
const esperaChofer = computed(() => idaEnFilial.value && !transport.value);
const puedeEntregarAChofer = computed(() => {
  if (esperaChofer.value) return auth.can("transportes.gestionar");
  if (!shipment.value || !transport.value || !isInternalTransport(transport.value.estrategia))
    return false;
  const codigo = stateCode(shipment.value.estadoEnvioId);
  // En la vuelta el envío está en Transportación: la filial de destino lo ve, pero no lo entrega.
  return (
    auth.can("transportes.gestionar") &&
    ((!esEnvioHaciaFilial.value && codigo === "EN_FILIAL") ||
      (esEnvioHaciaFilial.value && codigo === "EN_TRANSPORTACION" && !auth.esFilial))
  );
});
// El panel del QR se muestra desde que el envío puede entregarse hasta que sale a ruta, para
// que quien entrega vea el ✅ del chofer (o su rechazo) sin cambiar de pantalla.
// En la vuelta, mientras el envío está en Transportación, la filial de destino no ve el QR: no es
// ella quien lo entrega, y verlo solo invitaría a tocar una entrega ajena.
const filialEsperandoVuelta = computed(
  () =>
    esEnvioHaciaFilial.value &&
    auth.esFilial &&
    ["EN_TRANSPORTACION", "ENTREGADO_CHOFER"].includes(stateCode(shipment.value?.estadoEnvioId)),
);
const muestraPanelChofer = computed(
  () =>
    Boolean(transport.value) &&
    isInternalTransport(transport.value.estrategia) &&
    !filialEsperandoVuelta.value &&
    [
      "EN_FILIAL",
      "EN_TRANSPORTACION",
      "ENTREGADO_CHOFER",
      "EN_TRANSITO",
      // El chofer lo dejó en la sede, pero sigue a su cargo hasta que Transportación confirme.
      "PENDIENTE_RECEPCION_TRANSPORTACION",
      "INCIDENCIA_TRANSPORTACION",
    ].includes(stateCode(shipment.value?.estadoEnvioId)),
);
// Algo pasó en el camino (avería, accidente, salud): Transportación le pasa el envío a otro chofer.
// El chofer solo reporta; decide Transportación. La filial no lo ve.
const enCaminoConChofer = computed(
  () =>
    Boolean(transport.value) &&
    isInternalTransport(transport.value.estrategia) &&
    Boolean(shipment.value?.choferACargo) &&
    ["EN_TRANSITO", "INCIDENCIA_TRANSPORTACION"].includes(stateCode(shipment.value?.estadoEnvioId)),
);
const puedeCambiarChoferEnRuta = computed(
  () => enCaminoConChofer.value && auth.can("transportes.gestionar") && !auth.esFilial,
);
const puedeContinuarEnRuta = computed(
  () =>
    puedeCambiarChoferEnRuta.value &&
    stateCode(shipment.value?.estadoEnvioId) === "INCIDENCIA_TRANSPORTACION",
);
// El chofer marcó "Entregué en la filial" por error (o en otra filial) y la filial aún no empezó
// a recibir: Transportación lo deshace y el envío vuelve a estar en camino con él.
const puedeDeshacerEntregaFilial = computed(
  () =>
    stateCode(shipment.value?.estadoEnvioId) === "PENDIENTE_RECEPCION_FILIAL" &&
    auth.can("transportes.gestionar") &&
    !auth.esFilial,
);
async function deshacerEntregaFilial() {
  const { isConfirmed, value } = await Swal.fire({
    title: "Deshacer entrega en la filial",
    html: "<p>El envío vuelve a estar en camino con el mismo chofer. Úsalo si marcó la entrega por error o en otra filial.</p>",
    input: "textarea",
    inputPlaceholder: "¿Qué pasó? Ej.: lo marcó en la filial equivocada",
    inputAttributes: { maxlength: "2000" },
    showCancelButton: true,
    confirmButtonText: "Deshacer entrega",
    cancelButtonText: "Cancelar",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#5f6e78",
    inputValidator: (v) => (v?.trim() ? undefined : "Escribe qué pasó."),
  });
  if (!isConfirmed) return;
  cambiandoChofer.value = true;
  try {
    await custodiaService.deshacerEntregaFilial(route.params.id, value.trim());
    ui.showToast("Entrega deshecha: el envío sigue en camino con el chofer.", "success");
    await load();
  } catch (error) {
    ui.showToast(error.userMessage || "No fue posible deshacer la entrega.", "error");
  } finally {
    cambiandoChofer.value = false;
  }
}
async function cambiarChoferEnRuta() {
  let choferes = [];
  try {
    choferes = await catalogoService.allInternalDrivers({ soloActivos: true });
  } catch (error) {
    return ui.showToast(error.userMessage || "No fue posible cargar los choferes.", "error");
  }
  // Solo los que pueden confirmar: sin usuario vinculado, el chofer nuevo no vería el envío.
  const disponibles = choferes.filter(
    (x) => x.activo && x.usuarioId && x.choferInternoId !== transport.value?.choferInternoId,
  );
  if (!disponibles.length)
    return ui.showToast("No hay otro chofer activo con usuario vinculado.", "warning");
  const opcionesChofer = disponibles
    .map(
      (x) =>
        `<option value="${x.choferInternoId}">${escapeHtml(x.nombreCompleto)} (${escapeHtml(x.numeroEmpleado)})</option>`,
    )
    .join("");
  try {
    await cargarTiposIncidencia();
  } catch (error) {
    return ui.showToast(
      error.userMessage || "No fue posible cargar los tipos de incidencia.",
      "error",
    );
  }
  const opcionesTipo = tiposActivos(AMBITO_TRAMO)
    .map((t) => `<option value="${t.codigo}">${escapeHtml(t.nombre)}</option>`)
    .join("");
  const { isConfirmed, value } = await Swal.fire({
    title: "Cambiar chofer",
    html: `
      <p>El envío lo tiene <strong>${escapeHtml(transport.value?.nombreChofer)}</strong>.
      Lo seguirá teniendo hasta que el chofer nuevo confirme que recibió los equipos.</p>
      <label class="swal-campo">Chofer nuevo
        <select id="cambio-chofer" class="swal2-select"><option value="">Selecciona el chofer</option>${opcionesChofer}</select>
      </label>
      <label class="swal-campo">Qué pasó
        <select id="cambio-tipo" class="swal2-select"><option value="">Selecciona el tipo</option>${opcionesTipo}</select>
      </label>
      <label class="swal-campo">Motivo del cambio
        <textarea id="cambio-motivo" class="swal2-textarea" maxlength="1500" placeholder="Ej.: se dañó el camión en Bonao"></textarea>
      </label>`,
    showCancelButton: true,
    confirmButtonText: "Cambiar chofer",
    cancelButtonText: "Cancelar",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#5f6e78",
    focusConfirm: false,
    preConfirm: () => {
      const choferInternoId = Number(document.getElementById("cambio-chofer").value);
      const tipo = document.getElementById("cambio-tipo").value;
      const motivo = document.getElementById("cambio-motivo").value.trim();
      if (!choferInternoId) return Swal.showValidationMessage("Selecciona el chofer nuevo.");
      if (!tipo) return Swal.showValidationMessage("Selecciona qué pasó.");
      if (!motivo) return Swal.showValidationMessage("Escribe el motivo del cambio.");
      return { choferInternoId, tipo, motivo };
    },
  });
  if (!isConfirmed) return;
  // Con el plan del día obligatorio, un chofer sin plan hoy se avisa pero no se bloquea.
  const nuevo = disponibles.find((x) => x.choferInternoId === value.choferInternoId);
  if (!(await confirmarSinPlan(nuevo))) return;
  cambiandoChofer.value = true;
  try {
    const { data } = await custodiaService.cambiarChoferEnRuta(route.params.id, value);
    ui.showToast(
      `Chofer cambiado. ${data.nombreChofer} debe confirmar en su teléfono que recibió los equipos.`,
      "success",
    );
    await load();
  } catch (error) {
    ui.showToast(error.userMessage || "No fue posible cambiar el chofer.", "error");
  } finally {
    cambiandoChofer.value = false;
  }
}
async function continuarEnRuta() {
  const { isConfirmed, value } = await Swal.fire({
    title: "Sigue el mismo chofer",
    html: `<p>El envío seguirá en tránsito con <strong>${escapeHtml(transport.value?.nombreChofer)}</strong>.</p>`,
    input: "textarea",
    inputPlaceholder: "¿Cómo se resolvió? Ej.: repararon el camión",
    inputAttributes: { maxlength: "2000" },
    showCancelButton: true,
    confirmButtonText: "Continuar en tránsito",
    cancelButtonText: "Cancelar",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#5f6e78",
    inputValidator: (v) => (v?.trim() ? undefined : "Escribe cómo se resolvió."),
  });
  if (!isConfirmed) return;
  cambiandoChofer.value = true;
  try {
    await custodiaService.continuarEnRuta(route.params.id, { motivo: value.trim() });
    ui.showToast("El envío sigue en tránsito con el mismo chofer.", "success");
    await load();
  } catch (error) {
    ui.showToast(error.userMessage || "No fue posible actualizar el envío.", "error");
  } finally {
    cambiandoChofer.value = false;
  }
}
const equiposParaImprimir = computed(() =>
  mappedEquipment.value.map((x) => `${x.equipment} · Activo ${x.asset} · Serie ${x.serial}`),
);
const opcionesDeChofer = (choferes) =>
  choferes
    .map(
      (x) =>
        `<option value="${x.choferInternoId}">${escapeHtml(x.nombreCompleto)} · ${escapeHtml(x.numeroEmpleado)}</option>`,
    )
    .join("");

/** Elegir uno de los choferes de hoy en un select. Devuelve su id, o null si se canceló. */
async function elegirChoferDeHoy(choferes, { title, texto, confirmText }) {
  const { isConfirmed, value } = await Swal.fire({
    title,
    html: `<p>${escapeHtml(texto)}</p>
      <label class="swal-campo">Chofer
        <select id="chofer-de-hoy" class="swal2-select"><option value="">Selecciona el chofer</option>${opcionesDeChofer(choferes)}</select>
      </label>`,
    showCancelButton: true,
    confirmButtonText: confirmText,
    cancelButtonText: "Cancelar",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#5f6e78",
    focusConfirm: false,
    preConfirm: () => {
      const choferInternoId = Number(document.getElementById("chofer-de-hoy").value);
      if (!choferInternoId) return Swal.showValidationMessage("Selecciona el chofer.");
      return choferInternoId;
    },
  });
  return isConfirmed ? value : null;
}

/** Plan requerido y nadie pasa hoy por la filial: se dice y se ofrece el viaje de emergencia. */
async function sinChoferHoy(solicitud, origenId) {
  if (solicitud) {
    await Swal.fire({
      title: "Sin chofer hoy",
      text: `Hoy no hay chofer programado para tu filial. ${textoSolicitudAbierta(solicitud)}.`,
      icon: "info",
      confirmButtonText: "Entendido",
      confirmButtonColor: "#3d5f70",
    });
    return;
  }
  const { isConfirmed } = await Swal.fire({
    title: "Sin chofer hoy",
    text: "Hoy no hay chofer programado para tu filial.",
    icon: "warning",
    showCancelButton: true,
    confirmButtonText: "Solicitar viaje de emergencia",
    cancelButtonText: "Cerrar",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#5f6e78",
  });
  if (isConfirmed) await pedirViajeEmergencia(origenId);
}

/** El envío espera chofer: se elige uno de la ruta de hoy y se entrega con él (crea el transporte). */
async function elegirChoferYEntregar(ruta, origenId) {
  const choferes = ruta?.choferes ?? [];
  if (!choferes.length) {
    if (ruta?.requerido) return sinChoferHoy(ruta.solicitudAbierta, origenId);
    return ui.showToast("No hay choferes activos para entregar el envío.", "warning");
  }
  const choferInternoId = await elegirChoferDeHoy(choferes, {
    title: "Entregar a chofer",
    texto:
      "Elige el chofer que se lleva el envío. Se mostrará un QR para que lo escanee y confirme cada equipo; no entregues los equipos hasta ver su confirmación en pantalla.",
    confirmText: "Mostrar QR",
  });
  if (choferInternoId) await deliverToTransport(choferInternoId);
}

/** El chofer del envío no tiene hoy la filial en su ruta: se avisa y se ofrece cambiarlo. Nunca bloquea. */
async function avisarChoferFueraDeRuta(choferes) {
  const chofer = transport.value?.nombreChofer || "El chofer";
  const filial = locationName(shipment.value.ubicacionOrigenId);
  const hayDeHoy = choferes.length > 0;
  const respuesta = await Swal.fire({
    title: "Chofer fuera de la ruta de hoy",
    html: `<p>${escapeHtml(chofer)} no tiene a ${escapeHtml(filial)} en su ruta de hoy.</p>
      <p>No entregues los equipos hasta ver su confirmación en pantalla.</p>`,
    icon: "warning",
    showConfirmButton: hayDeHoy,
    confirmButtonText: "Cambiar por un chofer de hoy",
    showDenyButton: true,
    denyButtonText: `Entregar a ${escapeHtml(chofer)} igual`,
    showCancelButton: true,
    cancelButtonText: "Cancelar",
    confirmButtonColor: "#3d5f70",
    denyButtonColor: "#4e7186",
    cancelButtonColor: "#5f6e78",
  });
  if (respuesta.isDenied) return deliverToTransport();
  if (respuesta.isConfirmed) return cambiarPorChoferDeHoy(choferes);
}

/** Cambia el chofer del transporte por uno de hoy y entrega con él. */
async function cambiarPorChoferDeHoy(choferes) {
  const choferInternoId = await elegirChoferDeHoy(choferes, {
    title: "Cambiar por un chofer de hoy",
    texto:
      "Elige uno de los choferes que hoy tienen tu filial en su ruta. Luego se mostrará el QR. No entregues los equipos hasta ver su confirmación en pantalla.",
    confirmText: "Cambiar y mostrar QR",
  });
  if (!choferInternoId) return;
  delivering.value = true;
  try {
    await transporteService.update(transport.value.transporteId, {
      transporteId: transport.value.transporteId,
      tipoTransporteId: transport.value.tipoTransporteId,
      choferInternoId,
      nombreResponsable: null,
      parentesco: null,
      tipoDocumento: TIPO_CEDULA,
      documentoResponsable: null,
      placaVehiculo: null,
      observaciones: transport.value.observaciones || null,
    });
  } catch (error) {
    delivering.value = false;
    return ui.showToast(error.userMessage || "No fue posible cambiar el chofer.", "error");
  }
  await deliverToTransport();
}

/**
 * La filial entrega la ida. Los choferes de hoy salen del plan del día: sin transporte se elige
 * uno; con transporte, si el chofer no tiene hoy la filial en su ruta, se avisa (nunca se bloquea).
 */
async function entregarDesdeFilial() {
  const origenId = shipment.value.ubicacionOrigenId;
  let ruta = null;
  try {
    ruta = (await planDiaService.choferesDeRuta(origenId)).data;
  } catch (error) {
    // Sin la ruta no hay a quién elegir; con chofer ya puesto, la ruta solo avisaba: se sigue.
    if (!transport.value)
      return ui.showToast(
        error.userMessage || "No fue posible cargar los choferes de hoy.",
        "error",
      );
  }
  if (!transport.value) return elegirChoferYEntregar(ruta, origenId);
  const choferes = ruta?.choferes ?? [];
  if (
    ruta?.requerido &&
    !choferes.some((x) => x.choferInternoId === transport.value.choferInternoId)
  )
    return avisarChoferFueraDeRuta(choferes);
  return confirmarEntrega();
}

async function requestDelivery() {
  if (!isPrivateTransport(transport.value?.estrategia) && idaEnFilial.value)
    return entregarDesdeFilial();
  return confirmarEntrega();
}

async function confirmarEntrega() {
  const privado = isPrivateTransport(transport.value?.estrategia);
  const accepted = await confirmAction({
    title: privado ? "Entregar a transporte privado" : "Entregar a chofer",
    text: privado
      ? "¿Confirmas la entrega al responsable privado? El envío pasará a En tránsito."
      : `Se mostrará un QR para que ${transport.value?.nombreChofer || "el chofer"} lo escanee y confirme cada equipo. No entregues los equipos hasta ver su confirmación en pantalla.`,
    confirmText: privado ? "Confirmar entrega" : "Mostrar QR",
  });
  if (accepted) await deliverToTransport();
}
// Con `choferInternoId`: el envío esperaba chofer y se entrega con ese (el servidor crea el transporte).
async function deliverToTransport(choferInternoId = null) {
  deliveryOpen.value = false;
  delivering.value = true;
  try {
    const privado = isPrivateTransport(transport.value?.estrategia);
    await (privado
      ? envioService.deliverPrivate(route.params.id)
      : custodiaService.entregarAChofer(
          route.params.id,
          typeof choferInternoId === "number" ? { choferInternoId } : {},
        ));
    ui.showToast(
      privado
        ? "Entrega privada registrada. El envío quedó en tránsito."
        : "QR listo. Espera a que el chofer lo escanee y confirme los equipos.",
      "success",
    );
    await load();
  } catch (error) {
    ui.showToast(error.userMessage || "No fue posible registrar la entrega.", "error");
    // Si antes se cambió el chofer, ese cambio sí quedó: se recarga para no mostrar el anterior.
    await load();
  } finally {
    delivering.value = false;
  }
}
async function deliverTechnologyToTransport() {
  if (
    !(await confirmAction({
      title: "Entregar a transportación",
      text: `¿Confirmas que el envío ${shipment.value.numeroEnvio} fue entregado a Transportación? Quedará esperando que le asignen chofer.`,
      confirmText: "Entregado a transportación",
    }))
  )
    return;
  delivering.value = true;
  try {
    await envioService.dispatchFromTechnology(route.params.id);
    ui.showToast("Entrega registrada. Transportación debe asignarle chofer.", "success");
    await load();
  } catch (error) {
    ui.showToast(error.userMessage || "No fue posible registrar la entrega.", "error");
  } finally {
    delivering.value = false;
  }
}
async function registerTechnologyArrival() {
  const interno = isInternalTransport(transport.value?.estrategia);
  const accepted = await confirmAction({
    title: interno ? "Confirmar llegada a Transportación" : "Confirmar recepción privada",
    text: `¿Deseas confirmar la llegada del envío ${shipment.value.numeroEnvio}?`,
    confirmText: "Confirmar llegada",
  });
  if (!accepted) return;
  registeringArrival.value = true;
  try {
    await (interno
      ? envioService.confirmTransportArrival(route.params.id)
      : envioService.registerTechnologyArrival(route.params.id));
    if (interno) notifyNotificationsChanged();
    ui.showToast(
      interno ? "Llegada confirmada. Tecnología fue notificada." : "Recepción privada registrada.",
      "success",
    );
    await load();
  } catch (error) {
    ui.showToast(error.userMessage || "No fue posible registrar la llegada.", "error");
  } finally {
    registeringArrival.value = false;
  }
}
function printPage() {
  window.print();
}
onMounted(load);
// Desde la campana se puede abrir otro envío estando en uno: la ruta cambia pero la pantalla se
// reutiliza. Sin esto quedaban los datos del anterior y los botones actuaban sobre el nuevo.
watch(
  () => route.params.id,
  (id, anterior) => {
    if (id && id !== anterior) load();
  },
);
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(load);
</script>
<template>
  <div v-if="loading" class="page-loading">Cargando envío…</div>
  <div v-else-if="shipment">
    <PageHeader
      :title="`Envío ${shipment.numeroEnvio}`"
      subtitle="Seguimiento integral y trazabilidad del envío"
      ><button
        v-if="esEditable && auth.can('envios.editar')"
        class="btn btn-primary"
        @click="router.push(`/envios/${shipment.envioId}/editar`)"
      >
        <Pencil :size="16" /> Editar envío</button
      ><button class="btn btn-secondary" @click="printPage"><Printer :size="16" /> Imprimir</button
      ><button
        v-if="puedeContinuarEnRuta"
        class="btn btn-secondary"
        :disabled="cambiandoChofer"
        @click="continuarEnRuta"
      >
        <Route :size="16" /> Sigue el mismo chofer</button
      ><button
        v-if="puedeCambiarChoferEnRuta"
        class="btn btn-accion"
        :disabled="cambiandoChofer"
        @click="cambiarChoferEnRuta"
      >
        <UserRoundCog :size="16" /> Cambiar chofer</button
      ><button
        v-if="puedeDeshacerEntregaFilial"
        class="btn btn-secondary"
        :disabled="cambiandoChofer"
        @click="deshacerEntregaFilial"
      >
        <Undo2 :size="16" /> Deshacer entrega en filial</button
      ><button class="btn btn-ghost" @click="load"><RefreshCw :size="16" /> Actualizar</button>
      <!-- El paso que toca hacer va junto a Actualizar, en verde de acción: antes flotaba suelto
           encima del encabezado. -->
      <button
        v-if="
          shipment &&
          transport &&
          isPrivateTransport(transport.estrategia) &&
          auth.can('envios.despachar') &&
          stateCode(shipment.estadoEnvioId) === 'EN_FILIAL'
        "
        class="btn btn-accion shipment-delivery-action"
        :disabled="delivering"
        type="button"
        @click="requestDelivery"
      >
        <Send :size="16" /> {{ delivering ? "Procesando…" : "Entregado a transporte privado" }}
      </button>
      <button
        v-if="puedeEntregarAChofer"
        class="btn btn-accion shipment-delivery-action"
        :disabled="delivering"
        type="button"
        @click="requestDelivery"
      >
        <Send :size="16" /> {{ delivering ? "Procesando…" : "Entregar a chofer" }}
      </button>
      <button
        v-if="
          shipment &&
          esEnvioHaciaFilial &&
          auth.can('envios.despachar') &&
          stateCode(shipment.estadoEnvioId) === 'PREPARACION_TECNOLOGIA'
        "
        class="btn btn-accion shipment-delivery-action"
        :disabled="delivering"
        type="button"
        @click="deliverTechnologyToTransport"
      >
        <Send :size="16" /> {{ delivering ? "Procesando…" : "Entregado a transportación" }}
      </button>
    </PageHeader>
    <BaseCard class="shipment-hero"
      ><div class="shipment-title">
        <div>
          <span class="eyebrow">Estado actual</span
          ><StatusBadge :status="stateCode(shipment.estadoEnvioId)" />
          <!-- Solo en RECIBIDO_TRAMITE_ARCHIVO y ENTREGADO_TECNOLOGIA: el backend lo deja vacío
               en cualquier otro estado. -->
          <span v-if="shipment.responsableTramite" class="responsable-tramite"
            >Lo tiene: {{ shipment.responsableTramite }} · Trámite y Archivo</span
          >
        </div>
        <span class="shipment-code">{{ shipment.numeroEnvio }}</span>
      </div>
      <div class="shipment-facts">
        <div>
          <MapPin :size="18" /><span
            ><small>Origen</small
            ><strong>{{ locationName(shipment.ubicacionOrigenId) }}</strong></span
          >
        </div>
        <div>
          <MapPin :size="18" /><span
            ><small>Destino</small
            ><strong>{{ locationName(shipment.ubicacionDestinoId) }}</strong></span
          >
        </div>
        <div>
          <span
            ><small>Dirección</small><strong>{{ flowLabel }}</strong></span
          >
        </div>
        <div>
          <Package :size="18" /><span
            ><small>Cantidad equipos</small><strong>{{ equipment.length }}</strong></span
          >
        </div>
      </div></BaseCard
    >
    <!-- La clave lo vuelve a montar al cambiar de estado: tras "Entregar a chofer" consulta la
         entrega nueva y empieza a esperar al chofer. -->
    <PanelEntregaChofer
      v-if="muestraPanelChofer"
      :key="stateCode(shipment.estadoEnvioId)"
      :envio-id="shipment.envioId"
      :equipos="equiposParaImprimir"
      :transporte="transport"
      :hacia-filial="esEnvioHaciaFilial"
      @cambio="load"
    />
    <nav class="detail-tabs">
      <button
        v-for="item in tabs"
        :key="item[0]"
        :class="{ active: tab === item[0] }"
        @click="tab = item[0]"
      >
        {{ item[1] }}
      </button>
    </nav>
    <!-- El Resumen reemplaza al monitor de custodia para la filial: los equipos del envío y,
         al lado, quién lo tuvo y qué pasó. El progreso por estados sigue en Historial. -->
    <div v-if="tab === 'summary'" class="detail-grid">
      <BaseCard title="Equipos del envío" :padded="false"
        ><p v-if="hayTicketsSinValidar" class="aviso-ticket-sin-validar">
          Hay tickets que entraron sin validar en GLPI (la validación estaba apagada). Se revalidan
          desde Configuración.
        </p>
        <BaseTable :columns="equipCols" :rows="mappedEquipment" @view="verEquipo" />
        <p v-if="shipment.observaciones" class="observaciones-envio">
          <strong>Observaciones:</strong> {{ shipment.observaciones }}
        </p></BaseCard
      ><BaseCard title="Custodia"
        ><!-- La clave la recarga cuando el envío cambia (entrega, confirmación del chofer…). -->
        <LineaDeTiempoEnvio
          :key="`${shipment.estadoEnvioId}-${history.length}`"
          :envio-id="shipment.envioId"
          solo-custodia
      /></BaseCard>
    </div>
    <BaseCard v-else-if="tab === 'equipment'" title="Equipos del envío" :padded="false"
      ><p v-if="hayTicketsSinValidar" class="aviso-ticket-sin-validar">
        Hay tickets que entraron sin validar en GLPI (la validación estaba apagada). Se revalidan
        desde Configuración.
      </p>
      <BaseTable :columns="equipCols" :rows="mappedEquipment" @view="verEquipo"
    /></BaseCard>
    <BaseCard v-else-if="tab === 'history'" title="Historial real del envío"
      ><ShipmentTimeline :events="events" @ver-incidencia="incidenciasAbiertas = true"
    /></BaseCard>
    <BaseCard v-else-if="tab === 'linea'" title="Línea de tiempo: estados y custodia"
      ><LineaDeTiempoEnvio :envio-id="route.params.id"
    /></BaseCard>
    <BaseCard v-else-if="tab === 'transport'" title="Transportación"
      ><div v-if="transport">
        <dl class="summary-list">
          <div>
            <dt>Tipo</dt>
            <dd>{{ transport.nombreTipo }}</dd>
          </div>
          <div>
            <dt>
              {{
                isInternalTransport(transport.estrategia) ? "Chofer interno" : "Responsable privado"
              }}
            </dt>
            <dd>
              {{
                transport.nombreChofer
                  ? [transport.nombreChofer, transport.numeroEmpleado].filter(Boolean).join(" · ")
                  : transport.nombreResponsable || "—"
              }}
            </dd>
          </div>
          <div>
            <dt>Placa</dt>
            <dd>{{ transport.placaVehiculo || "—" }}</dd>
          </div>
          <div v-if="isInternalTransport(transport.estrategia)">
            <dt>Código de empleado</dt>
            <dd>{{ transport.numeroEmpleado || "—" }}</dd>
          </div>
          <div v-else>
            <dt>Parentesco</dt>
            <dd>{{ transport.parentesco }}</dd>
          </div>
          <div v-if="isPrivateTransport(transport.estrategia)">
            <dt>{{ etiquetaDocumento(transport.tipoDocumento) }}</dt>
            <dd>{{ transport.documentoResponsable }}</dd>
          </div>
        </dl>
        <!--
          Solo el institucional. El privado se recibe desde Tecnología → Por recibir, que abre la
          pantalla de recepción y deja marcar cada equipo conforme o con incidencia. Aquí había un
          segundo camino que solo registraba la llegada, y desde que el privado se recibe en un
          paso ese camino no llevaba a ninguna parte: dejaba el envío en un estado que ya no
          continúa el flujo.
        -->
        <button
          v-if="
            stateCode(shipment.estadoEnvioId) === 'EN_TRANSITO' &&
            !esEnvioHaciaFilial &&
            isInternalTransport(transport.estrategia) &&
            !shipment.choferACargo &&
            auth.can('transportes.confirmar')
          "
          class="btn btn-accion"
          :disabled="registeringArrival"
          @click="registerTechnologyArrival"
        >
          {{ registeringArrival ? "Registrando…" : "Confirmar llegada a Tecnología" }}
        </button>
      </div>
      <div v-else class="empty-state">No hay registro de transportación.</div></BaseCard
    >
    <BaseCard v-else-if="tab === 'reception'" title="Recepción"
      ><div v-if="reception">
        <dl class="summary-list">
          <div>
            <dt>Estado</dt>
            <dd>{{ reception.estadoRecepcion }}</dd>
          </div>
          <div>
            <dt>Fecha</dt>
            <dd>
              {{
                reception.fechaRecepcion
                  ? new Date(reception.fechaRecepcion).toLocaleString("es-DO")
                  : "Pendiente"
              }}
            </dd>
          </div>
          <div>
            <dt>Observaciones</dt>
            <dd>{{ reception.observaciones || "—" }}</dd>
          </div>
        </dl>
      </div>
      <div v-else class="empty-state">No hay registro de recepción.</div></BaseCard
    >
    <BaseCard v-else title="Incidencias"
      ><div v-if="incidenciasRecepcion.length" class="incidencias-recepcion">
        <h3>Equipos que llegaron con incidencia</h3>
        <article v-for="item in incidenciasRecepcion" :key="item.envioEquipoId">
          <header>
            <strong>{{ item.marca }} {{ item.modelo }}</strong>
            <span class="etiqueta-ticket">Ticket {{ item.numeroTicket }}</span>
          </header>
          <p class="identificacion">
            Serial: {{ item.numeroSerie || "—" }} · Activo: {{ item.codigoActivo || "—" }}
          </p>
          <p class="anotacion">
            {{ item.observaciones || "Se marcó con incidencia sin detallar." }}
          </p>
          <small v-if="item.fechaVerificacion">
            Verificado el {{ new Date(item.fechaVerificacion).toLocaleString("es-DO") }}
          </small>
        </article>
      </div>
      <div v-if="incidents.length" class="incidencias-registradas">
        <h3>Incidencias registradas aparte</h3>
        <ul>
          <li v-for="item in incidents" :key="item.incidenciaId">
            {{ item.descripcion }}
          </li>
        </ul>
      </div>
      <div v-if="!incidents.length && !incidenciasRecepcion.length" class="empty-state">
        No hay incidencias registradas.
      </div></BaseCard
    >
  </div>
  <div v-else class="empty-state">No se encontró el envío.</div>
  <div v-if="deliveryOpen" class="confirm-overlay" role="dialog" aria-modal="true">
    <div class="confirm-dialog">
      <h2>
        {{
          isPrivateTransport(transport?.estrategia)
            ? "Entregar a transporte privado"
            : "Entregar a chofer"
        }}
      </h2>
      <p>
        {{
          isPrivateTransport(transport?.estrategia)
            ? "Confirma la entrega al responsable privado. El envío pasará directamente a tránsito hacia Tecnología."
            : "Se mostrará un QR para que el chofer lo escanee y confirme cada equipo."
        }}
      </p>
      <div class="confirm-actions">
        <button class="btn btn-secondary" type="button" @click="deliveryOpen = false">
          Cancelar</button
        ><button
          class="btn btn-accion"
          type="button"
          :disabled="delivering"
          @click="deliverToTransport()"
        >
          {{ delivering ? "Procesando…" : "Confirmar entrega" }}
        </button>
      </div>
    </div>
  </div>

  <!-- Fuera del overlay de entrega: si queda dentro, solo se renderiza cuando ese
       diálogo está abierto y el ojito no muestra nada. -->
  <ModalCard
    :open="Boolean(equipoSeleccionado)"
    :eyebrow="equipoSeleccionado ? tipoDeEquipo(equipoSeleccionado) : ''"
    :title="equipoSeleccionado ? `${equipoSeleccionado.marca} ${equipoSeleccionado.modelo}` : ''"
    @close="selectedEquipoId = null"
  >
    <EquipoInfoCard
      v-if="equipoSeleccionado"
      :equipo="equipoSeleccionado"
      :types="equipoTypes"
      :locations="locations"
    />
    <template #footer>
      <button
        v-if="equipoSeleccionado"
        class="btn btn-ghost"
        type="button"
        @click="router.push(`/equipos/${equipoSeleccionado.equipoId}`)"
      >
        Abrir ficha completa
      </button>
    </template>
  </ModalCard>

  <ModalCard
    :open="incidenciasAbiertas"
    eyebrow="Recepción con incidencia"
    :title="shipment ? `Envío ${shipment.numeroEnvio}` : ''"
    @close="incidenciasAbiertas = false"
  >
    <div v-if="incidenciasRecepcion.length" class="incidencias-recepcion">
      <article v-for="item in incidenciasRecepcion" :key="item.envioEquipoId">
        <header>
          <strong>{{ item.marca }} {{ item.modelo }}</strong>
          <span class="etiqueta-ticket">Ticket {{ item.numeroTicket }}</span>
        </header>
        <p class="identificacion">
          Serial: {{ item.numeroSerie || "—" }} · Activo: {{ item.codigoActivo || "—" }}
        </p>
        <p class="anotacion">{{ item.observaciones || "Se marcó con incidencia sin detallar." }}</p>
        <small v-if="item.fechaVerificacion">
          Verificado el {{ new Date(item.fechaVerificacion).toLocaleString("es-DO") }}
        </small>
      </article>
    </div>
    <div v-else class="empty-state">
      El envío quedó marcado con incidencia pero no hay equipos anotados.
    </div>
  </ModalCard>
</template>

<style scoped>
.modal-link {
  font-size: 13px;
}
.detail-grid > * {
  min-width: 0;
}
.shipment-title > div {
  flex-wrap: wrap;
}
.responsable-tramite {
  font-size: 12px;
  color: var(--muted);
}
.observaciones-envio {
  margin: 0;
  padding: 12px 16px;
  border-top: 1px solid var(--border);
  font-size: 13px;
  white-space: pre-line;
}
.aviso-ticket-sin-validar {
  margin: 0;
  padding: 10px 14px;
  border-bottom: 1px solid #f3dcb0;
  background: #fff7e6;
  color: #8a5a00;
  font-size: 13px;
}
/* Serial, activo y observaciones pueden venir sin espacios: que corten en vez de desbordar. */
.incidencias-recepcion .identificacion,
.incidencias-recepcion .anotacion,
.observaciones-envio,
.summary-list dd {
  overflow-wrap: anywhere;
}
@media (max-width: 720px) {
  /* main.css deja .detail-grid en dos columnas: aquí son equipos + custodia, que en móvil
     no caben lado a lado. */
  .detail-grid {
    grid-template-columns: minmax(0, 1fr);
  }
  .shipment-title {
    flex-wrap: wrap;
    gap: 8px;
  }
  .incidencias-recepcion header {
    flex-wrap: wrap;
  }
}
</style>
