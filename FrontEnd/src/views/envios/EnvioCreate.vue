<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { ArrowLeft, Save, X } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import ShipmentSection from "@/components/shipments/ShipmentSection.vue";
import ShipmentGeneralSection from "@/components/shipments/ShipmentGeneralSection.vue";
import ShipmentTransportSection from "@/components/shipments/ShipmentTransportSection.vue";
import ShipmentEquipmentSection from "@/components/shipments/ShipmentEquipmentSection.vue";
import ShipmentEquipmentEditModal from "@/components/shipments/ShipmentEquipmentEditModal.vue";
import ShipmentSummary from "@/components/shipments/ShipmentSummary.vue";
import { catalogoService } from "@/services/catalogoService";
import { casoService } from "@/services/casoService";
import { filas, todasLasPaginas } from "@/services/paginacion";
import { equipoService } from "@/services/equipoService";
import { envioService } from "@/services/envioService";
import { transporteService } from "@/services/transporteService";
import { planDiaService } from "@/services/planDiaService";
import { isInternalTransport, isPrivateTransport } from "@/utils/transport";
import { pedirViajeEmergencia } from "@/utils/viajeEmergencia";
import { TIPO_CEDULA, errorDocumento } from "@/utils/documento";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { hayErrores } from "@/utils/validacion";
import "@/assets/styles/shipment-create.css";

const router = useRouter(),
  route = useRoute(),
  ui = useUiStore(),
  auth = useAuthStore(),
  loading = ref(true),
  saving = ref(false),
  // El envío se crea con sus equipos y el transporte va en otra llamada. Si esa segunda falla,
  // el envío ya existe y sus equipos quedaron reservados: reintentar desde cero creaba otro y
  // chocaba con "El equipo ya pertenece a otro envío activo". Aquí se recuerda el creado para
  // que el reintento solo registre el transporte.
  envioCreadoId = ref(null),
  confirmOpen = ref(false),
  locations = ref([]),
  types = ref([]),
  transportTypes = ref([]),
  drivers = ref([]),
  registeredEquipment = ref([]),
  // Ya llegó la lista del origen elegido: hasta entonces vacía no quiere decir "sin equipos".
  inventarioCargado = ref(false),
  errors = reactive({
    origin: "",
    destination: "",
    transportType: "",
    internalDriver: "",
    privateName: "",
    relationship: "",
    privateId: "",
    vehiclePlate: "",
  });
const form = reactive({
  originId: "",
  destinationId: "",
  notes: "",
  transportTypeId: "",
  internalDriverId: "",
  privateName: "",
  relationship: "",
  documentType: TIPO_CEDULA,
  privateId: "",
  vehiclePlate: "",
  equipment: [],
});
// Copia de los equipos tal como estaban al abrir la edición, para calcular la diferencia.
const equiposOriginales = ref([]);
// Transporte ya asignado al envío, si lo hay: define si al guardar se crea o se actualiza.
const transporteExistente = ref(null);
/**
 * El equipo que se está escribiendo para agregar. Solo eso: editar uno ya agregado va por
 * ShipmentEquipmentEditModal y no pasa por aquí, así que escribir un equipo nuevo y corregir otro
 * ya no se pisan.
 */
const item = reactive({
  envioEquipoId: null,
  existingId: "",
  typeId: "",
  brand: "",
  model: "",
  serial: "",
  assetCode: "",
  ticket: "",
  // Cuando el equipo arrastra un caso abierto el ticket viene dado y no se escribe.
  ticketHeredado: false,
  // La puso la búsqueda del ticket: el equipo lo decidió la mesa de ayuda y no se suplanta.
  equipoDeGlpi: false,
  ticketFilial: "",
  casoFilialId: null,
  notes: "",
});

// El equipo siempre sale del combo: nadie registra equipos desde el envío.
watch(
  () => item.existingId,
  (equipoId) => heredarTicket(equipoId ? Number(equipoId) : null),
);
const itemErrors = reactive({
  existingId: "",
  ticket: "",
});
const editing = computed(() => Boolean(route.params.id));
const technologyMode = computed(() => route.name === "technology-shipment-create");
const origin = computed(() => locations.value.find((x) => x.ubicacionId === Number(form.originId)));
const destination = computed(() =>
  locations.value.find((x) => x.ubicacionId === Number(form.destinationId)),
);
const selectedTransportType = computed(() =>
  transportTypes.value.find((x) => x.tipoTransporteId === Number(form.transportTypeId)),
);
/**
 * Los choferes de hoy para el origen (plan del día). Con el plan diario requerido son los que
 * tienen esa filial en su ruta de hoy; si no, todos los activos. `origenId` dice de qué origen es
 * la respuesta, para no mezclarla con la de otro origen elegido mientras llegaba.
 */
const rutaHoy = reactive({
  origenId: null,
  requerido: false,
  choferes: [],
  solicitudAbierta: null,
});
const choferesDeHoyCargados = computed(
  () => rutaHoy.origenId !== null && Number(rutaHoy.origenId) === Number(form.originId),
);
// Plan requerido y nadie pasa hoy por la filial: el envío puede quedar esperando chofer.
const sinChoferProgramado = computed(
  () =>
    !technologyMode.value &&
    choferesDeHoyCargados.value &&
    rutaHoy.requerido &&
    rutaHoy.choferes.length === 0,
);
/**
 * Las opciones del chofer. Al editar, si el chofer que ya tenía el envío no está entre los de hoy,
 * se agrega igual para no borrarlo en silencio; la etiqueta dice que se asignó antes.
 */
const opcionesChofer = computed(() => {
  const anterior = transporteExistente.value;
  if (
    !anterior?.choferInternoId ||
    drivers.value.some((x) => x.choferInternoId === anterior.choferInternoId)
  )
    return drivers.value;
  return [
    ...drivers.value,
    {
      choferInternoId: anterior.choferInternoId,
      nombreCompleto: anterior.nombreChofer || `Chofer #${anterior.choferInternoId}`,
      numeroEmpleado: `${anterior.numeroEmpleado || "—"} (asignado antes)`,
    },
  ];
});
const selectedDriver = computed(() =>
  opcionesChofer.value.find((x) => x.choferInternoId === Number(form.internalDriverId)),
);
// Institucional sin chofer porque hoy no hay ninguno para la filial: se guarda sin transporte.
const esperandoChofer = computed(
  () =>
    sinChoferProgramado.value &&
    isInternalTransport(selectedTransportType.value?.estrategia) &&
    !form.internalDriverId,
);
/** Con un solo chofer de hoy no hay nada que elegir: se pone solo si aún no hay uno elegido. */
function preseleccionarChoferDeHoy() {
  if (
    rutaHoy.requerido &&
    rutaHoy.choferes.length === 1 &&
    !form.internalDriverId &&
    isInternalTransport(selectedTransportType.value?.estrategia)
  )
    form.internalDriverId = rutaHoy.choferes[0].choferInternoId;
}
async function cargarChoferesDeRuta() {
  if (technologyMode.value) return;
  const origenId = form.originId;
  if (!origenId) {
    drivers.value = [];
    return;
  }
  try {
    // Saliendo de Tecnología no hay ruta de filial que mirar: los de siempre.
    if (isTechnology(origin.value)) {
      const lista = await catalogoService.allInternalDrivers();
      if (Number(form.originId) !== Number(origenId)) return;
      Object.assign(rutaHoy, {
        origenId,
        requerido: false,
        choferes: lista,
        solicitudAbierta: null,
      });
    } else {
      const { data } = await planDiaService.choferesDeRuta(Number(origenId));
      if (Number(form.originId) !== Number(origenId)) return;
      Object.assign(rutaHoy, {
        origenId,
        requerido: data?.requerido === true,
        choferes: data?.choferes ?? [],
        solicitudAbierta: data?.solicitudAbierta ?? null,
      });
    }
    drivers.value = rutaHoy.choferes;
    preseleccionarChoferDeHoy();
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible cargar los choferes de hoy.", "error");
  }
}
watch(
  () => form.originId,
  () => cargarChoferesDeRuta(),
);
watch(() => form.transportTypeId, preseleccionarChoferDeHoy);
async function solicitarEmergencia() {
  const solicitud = await pedirViajeEmergencia(form.originId);
  if (solicitud && Number(solicitud.ubicacionId) === Number(form.originId))
    rutaHoy.solicitudAbierta = solicitud;
}
const isTechnology = (location) =>
  location?.tipo === 2 || String(location?.tipo).toLowerCase() === "tecnologia";
const destinationLocations = computed(() =>
  origin.value
    ? isTechnology(origin.value)
      ? locations.value.filter((x) => !isTechnology(x))
      : locations.value.filter(isTechnology)
    : locations.value,
);
// Doble red: el servidor ya devuelve solo los del origen, y esto descarta cualquiera que
// quede en memoria de una selección anterior.
//
// Lo que ya va en este envío tampoco se ofrece: elegirlo otra vez solo llevaba a la alerta de
// duplicado. Al quitarlo del envío vuelve a aparecer, porque sale de form.equipment.
const availableEquipment = computed(() => {
  if (!form.originId) return [];
  const yaEnElEnvio = new Set(form.equipment.map((x) => Number(x.existingId)));
  return registeredEquipment.value.filter(
    (x) =>
      Number(x.ubicacionActualId) === Number(form.originId) && !yaEnElEnvio.has(Number(x.equipoId)),
  );
});

/**
 * El destino lo mueven dos manos y hay que distinguirlas.
 *
 * Cuando lo mueve el sistema —hereda el caso de un equipo, abre un envío para editarlo, lo
 * desfija al quitar el último equipo con caso— el cambio viene DE los equipos y no hay nada que
 * limpiar. Cuando lo mueve la persona en el desplegable va CONTRA ellos: saliendo de Tecnología
 * cada equipo arrastra el caso de su filial, así que un destino nuevo los deja a todos inválidos.
 *
 * Sin este distingo, elegir un equipo vaciaría el envío: heredar su caso cambia el destino, y el
 * cambio de destino borraría el equipo que acaba de elegirse.
 */
const destinoLoPoneElSistema = ref(false);
function fijarDestino(valor) {
  if (Number(form.destinationId || 0) === Number(valor || 0)) return;
  destinoLoPoneElSistema.value = true;
  form.destinationId = valor;
}

/**
 * Recarga el inventario disponible.
 *
 * Saliendo de Tecnología la lista depende también del destino: cada equipo está asignado a una
 * filial y solo puede ir ahí, así que mostrar el inventario entero de la sede dejaba elegir uno
 * que el envío iba a rechazar después. El endpoint devuelve solo los asignados a la filial
 * elegida; los que no tienen caso abierto llegan sin ticket y hay que escribirlo.
 *
 * Se recorren todas las páginas porque esto llena un <select>: con una sola página de cien, el
 * equipo ciento uno no aparecía y nadie se enteraba.
 */
async function cargarEquiposDelOrigen() {
  const ubicacionId = form.originId;
  inventarioCargado.value = false;
  if (!ubicacionId) {
    registeredEquipment.value = [];
    return;
  }
  // Lo que ya va en otro envío activo no se ofrece; al editar, los de este mismo envío sí.
  const exceptoEnvioId = editing.value ? Number(route.params.id) : undefined;
  // Desde una filial solo viajan los equipos que Tecnología le asignó. Al perfil de filial el
  // servidor ya se los limita; a quien arma el envío por ella (Global, Tecnología) hay que pedirle
  // ese mismo filtro, o la lista ofrecería equipos que el guardado va a rechazar.
  const soloAsignadosAlOrigen = auth.esFilial ? {} : { ubicacionAsignadaId: Number(ubicacionId) };
  try {
    registeredEquipment.value = isTechnology(origin.value)
      ? (
          await todasLasPaginas((pagina) =>
            casoService.equiposEnTecnologia({
              ...pagina,
              exceptoEnvioId,
              ...(form.destinationId ? { filialId: Number(form.destinationId) } : {}),
            }),
          )
        ).map((equipo) => ({ ...equipo, ubicacionActualId: Number(ubicacionId) }))
      : await todasLasPaginas((pagina) =>
          equipoService.list({
            ...pagina,
            ubicacionActualId: Number(ubicacionId),
            soloDisponibles: true,
            exceptoEnvioId,
            ...soloAsignadosAlOrigen,
          }),
        );
    inventarioCargado.value = true;
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible cargar los equipos del origen.", "error");
  }
}
watch([() => form.originId, () => form.destinationId], () => cargarEquiposDelOrigen());

/**
 * Cambiar el destino a mano vacía los equipos del envío.
 *
 * Saliendo de Tecnología cada equipo vuelve a la filial de SU caso, así que un envío no puede
 * mezclar filiales. Al mover el destino, lo que estuviera armado ya no puede ir ahí: se vacía en
 * vez de quedarse en la tabla apuntando a una filial que ya no es la del envío.
 */
watch(
  () => form.destinationId,
  () => {
    if (destinoLoPoneElSistema.value) {
      destinoLoPoneElSistema.value = false;
      return;
    }
    if (!isTechnology(origin.value)) return;

    const habiaAlgo = form.equipment.length > 0 || Boolean(item.existingId) || Boolean(item.serial);
    form.equipment = [];
    resetItem();
    Object.keys(itemErrors).forEach((k) => (itemErrors[k] = ""));
    if (habiaAlgo) {
      ui.notify(
        "Cambiaste el destino: se vaciaron los equipos, que eran de otra filial.",
        "warning",
      );
    }
  },
);
const flowLabel = computed(() =>
  !origin.value || !destination.value
    ? ""
    : isTechnology(origin.value)
      ? "Tecnología → Filial"
      : "Filial → Tecnología",
);
function resetItem() {
  Object.keys(item).forEach((k) => (item[k] = ""));
  item.envioEquipoId = null;
  item.ticketHeredado = false;
  item.equipoDeGlpi = false;
  item.ticketFilial = "";
  item.casoFilialId = null;
}

// Filial a la que obliga el caso del primer equipo con caso abierto del envío. Solo aplica
// saliendo de Tecnología: en el otro sentido el destino es Tecnología y no hay nada que elegir.
/**
 * Un perfil de filial no elige el origen: el token ya dice cuál es su filial y no puede originar
 * envíos desde otra. Dejarlo abierto solo permitía equivocarse, porque el backend lo rechaza igual.
 *
 * No se bloquea cuando su filial no está mapeada a ninguna ubicación: ahí no hay origen que poner
 * y quedaría un desplegable vacío e intocable, sin forma de salir.
 */
const origenFijado = computed(
  () => technologyMode.value || (auth.esFilial && Boolean(auth.perfil?.ubicacionId)),
);

const motivoOrigenFijado = computed(() => {
  // A la filial no se le explica: el campo bloqueado ya dice que no se elige.
  return technologyMode.value ? "Los envíos de Tecnología salen siempre de la sede." : "";
});

// La filial solo envía a Tecnología: el destino viene puesto y no se cambia. Se exige que ya
// tenga valor para no dejar un desplegable vacío e intocable si Tecnología no se encontró.
const destinoFijadoFilial = computed(() => auth.esFilial && Boolean(form.destinationId));

const destinoFijado = computed(() => {
  if (!isTechnology(origin.value)) return "";
  const conCaso = form.equipment.find((x) => x.ticketHeredado && x.casoFilialId);
  return conCaso
    ? locations.value.find((x) => x.ubicacionId === conCaso.casoFilialId)?.nombre || ""
    : "";
});

/**
 * El ticket pertenece al caso, no al viaje: si el equipo trae un caso abierto, el número ya
 * está decidido y el usuario no lo escribe. Solo un equipo sin caso estrena ticket.
 */
async function heredarTicket(equipoId) {
  // Desde Tecnología el ticket lo trae el equipo: si el anterior heredaba el suyo, ese número era
  // de su caso y no puede quedarse escrito en uno sin caso. Desde la filial no se toca, porque el
  // ticket lo escribe la persona y cambiarlo reinicia la búsqueda.
  if (item.ticketHeredado && isTechnology(origin.value)) item.ticket = "";
  item.ticketHeredado = false;
  item.ticketFilial = "";
  item.casoFilialId = null;
  if (!equipoId) return;
  try {
    const { data: caso } = await casoService.byEquipment(equipoId);
    if (!caso) return;
    item.ticket = caso.numeroTicket;
    item.ticketHeredado = true;
    item.casoFilialId = caso.filialId;
    item.ticketFilial = locations.value.find((x) => x.ubicacionId === caso.filialId)?.nombre || "";
    // La devolución solo puede ir a la filial del caso: se selecciona sola y queda fijada.
    if (isTechnology(origin.value)) fijarDestino(caso.filialId);
  } catch {
    // Si la consulta falla el campo sigue editable: es preferible a bloquearlo sin dato.
  }
}
function fill(e) {
  item.existingId = e.equipoId;
  heredarTicket(e.equipoId);
  item.typeId = e.tipoEquipoId;
  item.brand = e.marca || "";
  item.model = e.modelo || "";
  item.serial = e.numeroSerie || "";
  item.assetCode = e.codigoActivo || "";
}
/**
 * El ticket buscado en la mesa de ayuda dijo qué máquina es: si está entre los equipos que el
 * origen puede enviar, queda elegida. Se reconoce solo por el serial, que identifica la máquina;
 * el código de activo es una etiqueta y usarlo como identidad permitía cruzar equipos. Si no está,
 * no se elige nada y el formulario lo dice: desde el envío no se registran equipos.
 */
function reconocerEquipoDeGlpi() {
  if (!item.equipoDeGlpi || item.existingId) return;
  const serial = item.serial?.trim().toLowerCase();
  const porSerial = serial
    ? availableEquipment.value.find((e) => e.numeroSerie?.toLowerCase() === serial)
    : null;
  if (porSerial) fill(porSerial);
}
function addEquipment() {
  itemErrors.existingId = item.existingId ? "" : "Equipo";
  itemErrors.ticket = !item.ticket
    ? "Ticket"
    : !/^\d+$/.test(item.ticket)
      ? "El ticket solo puede contener números"
      : "";
  if (!form.originId) {
    ui.notify("Selecciona el origen antes de agregar un equipo.", "warning");
    return;
  }
  // Cada equipo con caso abierto vuelve a SU filial, así que un envío no puede mezclar casos
  // de filiales distintas. Se avisa al agregarlo y no al guardar, cuando ya se perdió el rato.
  const otraFilial = form.equipment.find(
    (x) => x.casoFilialId && item.casoFilialId && x.casoFilialId !== item.casoFilialId,
  );
  if (otraFilial) {
    ui.notify(
      `Este equipo debe volver a ${item.ticketFilial || "su filial"} y el envío ya lleva equipos que van a ${otraFilial.ticketFilial || "otra filial"}. Haz un envío por filial.`,
      "warning",
    );
    return;
  }
  const duplicate =
    (item.existingId &&
      form.equipment.some((e) => Number(e.existingId) === Number(item.existingId))) ||
    (item.serial &&
      form.equipment.some((e) => e.serial?.toLowerCase() === item.serial.toLowerCase())) ||
    form.equipment.some((e) => e.ticket === item.ticket) ||
    (item.assetCode &&
      form.equipment.some((e) => e.assetCode?.toLowerCase() === item.assetCode.toLowerCase()));
  if (duplicate) {
    ui.notify("Este equipo ya fue agregado a este envío.", "warning");
    return;
  }
  if (Object.values(itemErrors).some(Boolean)) return;
  form.equipment.push({
    id: Date.now(),
    envioEquipoId: item.envioEquipoId || null,
    existingId: Number(item.existingId),
    typeId: item.typeId,
    brand: item.brand,
    model: item.model,
    serial: item.serial,
    assetCode: item.assetCode,
    ticket: item.ticket,
    ticketHeredado: item.ticketHeredado,
    ticketFilial: item.ticketFilial,
    casoFilialId: item.casoFilialId,
    notes: item.notes,
    typeName:
      types.value.find((x) => x.tipoEquipoId === Number(item.typeId))?.nombre ||
      `Tipo #${item.typeId}`,
  });
  // El destino lo decide el equipo, venga por donde venga: agregarlo por primera vez o volver a
  // agregarlo tras editarlo. Con caso abierto manda la filial del caso; sin caso (el camino
  // normal), la filial a la que Tecnología lo asignó. Fijado el destino, la lista se recarga
  // solo con los equipos de esa filial y ya no se pueden mezclar filiales en el envío.
  if (isTechnology(origin.value)) {
    const filial = item.casoFilialId ?? filialAsignadaDe(item.existingId);
    if (filial) fijarDestino(filial);
  }
  ui.notify("Equipo listo para asociar al envío.", "success");
  resetItem();
  Object.keys(itemErrors).forEach((k) => (itemErrors[k] = ""));
}
/** Filial a la que Tecnología asignó el equipo (FilialId de equiposEnTecnologia). */
function filialAsignadaDe(equipoId) {
  return registeredEquipment.value.find((x) => x.equipoId === Number(equipoId))?.filialId ?? null;
}
/** Filial que fija el destino un equipo del envío: la de su caso abierto o, si no, la asignada. */
function filialQueFija(equipo) {
  if (!equipo) return null;
  return equipo.casoFilialId ?? filialAsignadaDe(equipo.existingId);
}
function removeEquipment(id) {
  // Si el equipo que sale es el que fijaba el destino, el destino deja de estar decidido y hay
  // que limpiarlo. Sin esto el campo se desbloquea conservando la filial del equipo anterior:
  // parece editable, viene relleno con un valor plausible, y el envío se va a otra filial.
  const fijadoAntes = isTechnology(origin.value)
    ? filialQueFija(form.equipment.find((x) => x.id === id))
    : null;
  form.equipment = form.equipment.filter((x) => x.id !== id);
  const sigueFijado = form.equipment.some(
    (x) => Number(filialQueFija(x) || 0) === Number(fijadoAntes || 0),
  );
  if (fijadoAntes && !sigueFijado && Number(form.destinationId) === Number(fijadoAntes)) {
    fijarDestino("");
  }
}

// Al editar, el envío puede no tener transporte todavía (se crea) o tenerlo (se actualiza).
async function guardarTransporte() {
  if (technologyMode.value || !form.transportTypeId) return;
  // Institucional sin chofer de hoy: el envío queda sin transporte, esperando chofer. Se registra
  // en la entrega, cuando Transportación programe uno.
  if (esperandoChofer.value) return;
  const datos = {
    tipoTransporteId: Number(form.transportTypeId),
    choferInternoId: form.internalDriverId ? Number(form.internalDriverId) : null,
    nombreResponsable: form.privateName || null,
    parentesco: form.relationship || null,
    tipoDocumento: Number(form.documentType) || TIPO_CEDULA,
    documentoResponsable: form.privateId || null,
    placaVehiculo: form.vehiclePlate || null,
  };
  if (transporteExistente.value) {
    await transporteService.update(transporteExistente.value.transporteId, datos);
  } else {
    await transporteService.create({ envioId: Number(route.params.id), ...datos });
  }
}

// Manda solo la diferencia contra lo que había —qué se quita, qué se agrega y qué se corrige— en
// UNA petición. Antes era una por equipo, en fila: con varios equipos tardaba la suma de todas, cada
// equipo agregado consultaba GLPI por separado y un fallo a la mitad dejaba el envío guardado a
// medias. El servidor lo guarda todo o nada y consulta GLPI a la vez para todos los tickets.
async function guardarEquipos() {
  const actuales = form.equipment;
  const previos = equiposOriginales.value;
  const observaciones = (equipo) => equipo.notes || "Equipo asociado al envío.";

  const quitar = previos
    .filter((anterior) => !actuales.some((x) => x.envioEquipoId === anterior.envioEquipoId))
    .map((equipo) => equipo.envioEquipoId);
  const agregar = actuales
    .filter((equipo) => !equipo.envioEquipoId)
    .map((equipo) => ({
      equipoId: Number(equipo.existingId),
      numeroTicket: equipo.ticket,
      observaciones: observaciones(equipo),
    }));
  const actualizar = actuales
    .filter((equipo) => {
      const anterior =
        equipo.envioEquipoId && previos.find((x) => x.envioEquipoId === equipo.envioEquipoId);
      return anterior && (anterior.ticket !== equipo.ticket || anterior.notes !== equipo.notes);
    })
    .map((equipo) => ({
      envioEquipoId: equipo.envioEquipoId,
      numeroTicket: equipo.ticket,
      observaciones: observaciones(equipo),
    }));

  if (!quitar.length && !agregar.length && !actualizar.length) return;
  await envioService.saveEquipment(Number(route.params.id), { quitar, agregar, actualizar });
}
/** La fila que el lápiz abrió. El popup edita una copia, así que cancelar no la toca. */
const equipoEnEdicion = ref(null);

function editEquipment(equipo) {
  equipoEnEdicion.value = equipo;
}

/**
 * Guarda la edición de una fila ya agregada.
 *
 * Hay dos casos y distinguirlos importa. Si el serial no cambió, es la misma máquina con algún
 * dato corregido y se actualiza su ficha del inventario. Si el serial cambió, la fila pasa a ser
 * de OTRA máquina —el usuario cambió el ticket y trajo el equipo del ticket nuevo—, y entonces no
 * se puede tocar la ficha de la anterior: se reescribiría un equipo con los datos de otro.
 *
 * En ese segundo caso la fila se reapunta al equipo nuevo y se le quita el envioEquipoId, con lo
 * que guardarEquipos() quita la asociación vieja y crea la nueva. Es la única forma de cambiar de
 * equipo, porque el endpoint de actualizar solo acepta ticket y observaciones.
 */
async function guardarEdicionEquipo(actualizado) {
  const anterior = form.equipment.find((fila) => fila.id === actualizado.id);
  if (!anterior) return;

  const mismoSerial =
    String(anterior.serial ?? "").toLowerCase() === String(actualizado.serial ?? "").toLowerCase();

  try {
    const fila = mismoSerial
      ? await actualizarEquipoEnSitio(anterior, actualizado)
      : await reapuntarAOtroEquipo(actualizado);

    form.equipment = form.equipment.map((x) => (x.id === fila.id ? fila : x));
    equipoEnEdicion.value = null;
    ui.notify("Equipo actualizado.", "success");
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible actualizar el equipo.", "error");
  }
}

/** Misma máquina: marca, modelo o tipo corregidos. Se persiste en su ficha. */
async function actualizarEquipoEnSitio(anterior, actualizado) {
  const campos = ["typeId", "brand", "model", "serial", "assetCode"];
  const cambio = campos.some((c) => String(anterior[c] ?? "") !== String(actualizado[c] ?? ""));
  if (!cambio || !actualizado.existingId) return actualizado;

  const enInventario = registeredEquipment.value.find(
    (x) => Number(x.equipoId) === Number(actualizado.existingId),
  );

  // La ubicación cambia solo con un envío: el backend rechaza cualquier valor distinto del que
  // tiene guardado. Si el equipo no está en el inventario en memoria se pide su ficha, en vez de
  // suponer que está en el origen del formulario.
  const ubicacionActualId =
    enInventario?.ubicacionActualId ??
    (await equipoService.get(Number(actualizado.existingId))).data?.ubicacionActualId;

  await equipoService.update(Number(actualizado.existingId), {
    equipoId: Number(actualizado.existingId),
    tipoEquipoId: Number(actualizado.typeId),
    ubicacionActualId: Number(ubicacionActualId),
    codigoActivo: actualizado.assetCode || null,
    numeroSerie: actualizado.serial,
    marca: actualizado.brand,
    modelo: actualizado.model,
    observaciones: actualizado.notes || null,
  });

  // El inventario en memoria alimenta el combo: si no se refresca, el equipo se seguiría
  // ofreciendo con los datos viejos.
  if (enInventario) {
    Object.assign(enInventario, {
      tipoEquipoId: Number(actualizado.typeId),
      codigoActivo: actualizado.assetCode,
      numeroSerie: actualizado.serial,
      marca: actualizado.brand,
      modelo: actualizado.model,
    });
  }

  return actualizado;
}

/**
 * Otra máquina: tiene que estar entre los equipos que el origen puede enviar. Desde el envío no
 * se registran equipos, así que si no está la edición se rechaza y la fila queda como estaba.
 */
function reapuntarAOtroEquipo(actualizado) {
  const existente = registeredEquipment.value.find(
    (x) =>
      (actualizado.serial && x.numeroSerie?.toLowerCase() === actualizado.serial.toLowerCase()) ||
      (actualizado.assetCode &&
        x.codigoActivo?.toLowerCase() === actualizado.assetCode.toLowerCase()),
  );
  if (!existente) {
    const mensaje =
      "Ese equipo no está entre los equipos disponibles del origen. Tecnología asigna los equipos.";
    throw Object.assign(new Error(mensaje), { userMessage: mensaje });
  }

  // Sin envioEquipoId, guardarEquipos() ve la asociación vieja como quitada y esta como nueva.
  return { ...actualizado, existingId: existente.equipoId, envioEquipoId: null };
}

async function load() {
  try {
    // El inventario no se descarga al abrir: se pide el del origen cuando ya se conoce. Los
    // choferes también: son los de la ruta de hoy del origen (cargarChoferesDeRuta).
    const [l, t, tt] = await Promise.all([
      catalogoService.allLocations(),
      catalogoService.allTypes(),
      catalogoService.allTransportTypes(),
    ]);
    locations.value = l;
    types.value = t;
    transportTypes.value = tt;
    if (editing.value) {
      const [r, asociaciones, estados] = await Promise.all([
        envioService.get(route.params.id),
        envioService.equipment(route.params.id, { pageSize: 100 }),
        catalogoService.allStates(),
      ]);

      // Una vez entregado a Transportación el envío ya no se toca. Sin esta comprobación se
      // podía volver al formulario por URL o con el botón atrás del navegador, editarlo y
      // recién enterarse del rechazo al guardar.
      const codigo = estados.find((x) => x.estadoEnvioId === r.data.estadoEnvioId)?.codigo;
      if (!["EN_FILIAL", "PREPARACION_TECNOLOGIA"].includes(codigo)) {
        ui.notify("El envío ya salió y no admite cambios.", "warning");
        router.replace(`/envios/${route.params.id}`);
        return;
      }

      form.originId = r.data.ubicacionOrigenId;
      fijarDestino(r.data.ubicacionDestinoId);
      form.notes = r.data.observaciones || "";
      await cargarEquiposDelOrigen();

      // Los equipos ya asociados se cargan al formulario. Se guarda envioEquipoId para poder
      // distinguir después qué se agregó, qué cambió y qué se quitó.
      form.equipment = filas(asociaciones).map((asociacion) => {
        const equipo =
          registeredEquipment.value.find((x) => x.equipoId === asociacion.equipoId) || {};
        return {
          id: `existente-${asociacion.envioEquipoId}`,
          envioEquipoId: asociacion.envioEquipoId,
          existingId: asociacion.equipoId,
          typeId: equipo.tipoEquipoId ?? "",
          brand: equipo.marca || "",
          model: equipo.modelo || "",
          serial: equipo.numeroSerie || "",
          assetCode: equipo.codigoActivo || "",
          ticket: asociacion.numeroTicket || "",
          // Si el movimiento cuelga de una apertura, su ticket viene del caso: ni se valida
          // ni se edita, igual que al crearlo.
          ticketHeredado: Boolean(asociacion.envioEquipoOrigenId),
          ticketFilial: "",
          notes: asociacion.observaciones || "",
          typeName:
            types.value.find((x) => x.tipoEquipoId === equipo.tipoEquipoId)?.nombre ||
            `Tipo #${equipo.tipoEquipoId}`,
        };
      });
      equiposOriginales.value = form.equipment.map((x) => ({ ...x }));

      // El transporte también se puede corregir mientras el envío no salga: un chofer mal
      // elegido al crear es justo lo que hay que poder arreglar.
      try {
        const { data: transporte } = await transporteService.getByEnvio(route.params.id);
        if (transporte) {
          transporteExistente.value = transporte;
          form.transportTypeId = transporte.tipoTransporteId ?? "";
          form.internalDriverId = transporte.choferInternoId ?? "";
          form.privateName = transporte.nombreResponsable || "";
          form.relationship = transporte.parentesco || "";
          form.documentType = Number(transporte.tipoDocumento) || TIPO_CEDULA;
          form.privateId = transporte.documentoResponsable || "";
          form.vehiclePlate = transporte.placaVehiculo || "";
        }
      } catch {
        // Todavía sin transporte asignado: se registra al guardar.
        transporteExistente.value = null;
      }
    } else if (technologyMode.value) {
      const headquarters =
        locations.value.find(
          (x) =>
            isTechnology(x) &&
            (/centro\s*sede/i.test(x.nombre || "") || /tecnolog/i.test(x.nombre || "")),
        ) || locations.value.find(isTechnology);
      if (headquarters) form.originId = headquarters.ubicacionId;
    } else {
      // El token trae la filial del usuario, así que el envío nace con su filial como origen
      // y Tecnología como destino. Solo el perfil global elige, porque no está atado a una.
      const tecnologia = locations.value.find(isTechnology);
      const propia = auth.perfil?.ubicacionId
        ? locations.value.find((x) => x.ubicacionId === auth.perfil.ubicacionId)
        : null;
      if (propia) form.originId = propia.ubicacionId;
      if (tecnologia) fijarDestino(tecnologia.ubicacionId);
    }
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los catálogos.", "error");
  } finally {
    loading.value = false;
  }
}
function validate() {
  errors.origin = !form.originId ? "Selecciona el origen." : "";
  errors.destination = !form.destinationId
    ? "Selecciona el destino."
    : form.originId === form.destinationId
      ? "El destino debe ser diferente al origen."
      : "";
  const selected = transportTypes.value.find(
    (x) => x.tipoTransporteId === Number(form.transportTypeId),
  );
  if (!editing.value && !technologyMode.value) {
    errors.transportType = !selected
      ? "Selecciona el tipo de transporte."
      : isPrivateTransport(selected.estrategia) && isTechnology(origin.value)
        ? "El transporte privado directo solo aplica a envíos hacia Tecnología."
        : "";
    // Sin chofer programado hoy para la filial el chofer es opcional: el envío queda esperando uno.
    errors.internalDriver =
      isInternalTransport(selected?.estrategia) &&
      !form.internalDriverId &&
      !sinChoferProgramado.value
        ? "Selecciona el chofer."
        : "";
    errors.privateName =
      isPrivateTransport(selected?.estrategia) && !form.privateName ? "Indica el nombre." : "";
    errors.relationship =
      isPrivateTransport(selected?.estrategia) && !form.relationship ? "Indica el parentesco." : "";
    // El formato y el mensaje dependen del tipo de documento: la cédula no admite letras y son
    // once dígitos exactos; el pasaporte sí las admite. La regla vive en utils/documento.js, que
    // espeja FormatosDocumento.cs del backend.
    errors.privateId = isPrivateTransport(selected?.estrategia)
      ? errorDocumento(form.documentType, form.privateId)
      : "";
    errors.vehiclePlate =
      isPrivateTransport(selected?.estrategia) && !form.vehiclePlate ? "Indica la placa." : "";
  }
  // También al editar: un envío sin equipos no se puede despachar, así que guardarlo así
  // lo dejaría en un callejón sin salida.
  if (!form.equipment.length) ui.notify("Agrega al menos un equipo antes de guardar.", "warning");
  return !hayErrores(errors) && Boolean(form.equipment.length);
}
/**
 * Comprueba los tickets contra la base antes de pedir la confirmación.
 *
 * Va aparte y con su try porque antes no lo tenía: si la consulta fallaba —un 400 por formato, un
 * 403, un 404 porque el ticket llegó vacío a la ruta— la promesa quedaba sin manejar y al pulsar
 * "Guardar envío" no pasaba absolutamente nada. Sin mensaje, sin diálogo y sin petición: parecía
 * que el botón estuviera muerto.
 */
async function ticketsLibres() {
  // Solo los que se estrenan. Un ticket heredado ya está usado por la apertura de su caso a
  // propósito, así que preguntar si está libre siempre diría que no. Al editar hay que excluir la
  // propia asociación: si no, el ticket que el equipo ya tiene en este mismo envío se reportaría
  // como ocupado y no se podría guardar nada.
  const porVerificar = form.equipment.filter((equipment) => !equipment.ticketHeredado);

  let respuestas;
  try {
    respuestas = await Promise.all(
      porVerificar.map((equipment) =>
        envioService.ticketAvailable(
          equipment.ticket,
          equipment.envioEquipoId ? { excluirEnvioEquipoId: equipment.envioEquipoId } : {},
        ),
      ),
    );
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible comprobar los tickets del envío.", "error");
    return false;
  }

  const ocupado = respuestas.findIndex((respuesta) => respuesta.data !== true);
  if (ocupado >= 0) {
    ui.notify(
      `El ticket ${porVerificar[ocupado].ticket} ya está asociado a otro equipo o envío.`,
      "error",
    );
    return false;
  }

  return true;
}

async function submit() {
  try {
    if (!validate()) return;
    if (!(await ticketsLibres())) return;

    const transportLabel = selectedTransportType.value?.nombre || "Sin indicar";
    // El código va pegado al nombre: hay choferes que se llaman igual y el nombre solo no
    // distingue a cuál se le está asignando el viaje.
    const driverLabel = esperandoChofer.value
      ? "Esperando chofer"
      : isInternalTransport(selectedTransportType.value?.estrategia)
        ? [selectedDriver.value?.nombreCompleto, selectedDriver.value?.numeroEmpleado]
            .filter(Boolean)
            .join(" · ") || "Sin indicar"
        : `${form.privateName || "Sin indicar"} · ${form.vehiclePlate || "Sin placa"}`;
    const equipmentHtml = form.equipment.length
      ? form.equipment
          .map(
            (equipment, index) =>
              `<div style="border:1px solid #e1e6ee;border-radius:6px;padding:9px;margin:7px 0;overflow-wrap:anywhere"><strong>${index + 1}. ${escapeHtml(equipment.typeName)}</strong><br><small>${escapeHtml(equipment.brand)} ${escapeHtml(equipment.model)} · Serial: ${escapeHtml(equipment.serial)} · Activo: ${escapeHtml(equipment.assetCode)} · Ticket: ${escapeHtml(equipment.ticket)}</small></div>`,
          )
          .join("")
      : "<p>Los equipos asociados se conservarán sin cambios.</p>";
    const accepted = await confirmAction({
      title: editing.value ? "Confirmar actualización" : "Confirmar nuevo envío",
      html: `<div style="text-align:left;overflow-wrap:anywhere"><p><strong>Origen:</strong> ${escapeHtml(origin.value?.nombre)}</p><p><strong>Destino:</strong> ${escapeHtml(destination.value?.nombre)}</p><p><strong>Transporte:</strong> ${escapeHtml(transportLabel)}</p>${editing.value ? "" : `<p><strong>Responsable/chofer:</strong> ${escapeHtml(driverLabel)}</p>`}<p><strong>Observaciones:</strong> ${escapeHtml(form.notes || "Sin observaciones")}</p><hr><strong>Equipos (${form.equipment.length})</strong><div style="max-height:280px;overflow:auto">${equipmentHtml}</div></div>`,
      confirmText: editing.value ? "Guardar cambios" : "Crear envío",
    });
    if (accepted) await save();
  } catch (error) {
    // Nada de lo de arriba debería reventar, pero si lo hace el usuario tiene que enterarse. Un
    // botón que no responde y no dice nada es el peor fallo posible: no hay por dónde empezar.
    ui.notify(error.userMessage || "No fue posible preparar el guardado del envío.", "error");
  }
}
async function save() {
  confirmOpen.value = false;
  saving.value = true;
  try {
    const r = editing.value
      ? await (async () => {
          const respuesta = await envioService.update(route.params.id, {
            ubicacionOrigenId: Number(form.originId),
            ubicacionDestinoId: Number(form.destinationId),
            observaciones: form.notes || null,
          });
          await guardarEquipos();
          await guardarTransporte();
          return respuesta;
        })()
      : envioCreadoId.value
        ? null
        : await envioService.createWithEquipment({
            ubicacionOrigenId: Number(form.originId),
            ubicacionDestinoId: Number(form.destinationId),
            observaciones: form.notes || null,
            equipos: form.equipment.map((e) => ({
              equipoId: Number(e.existingId),
              numeroTicket: e.ticket,
              observaciones: e.notes || "Equipo asociado al envío.",
            })),
          });
    if (!editing.value && !envioCreadoId.value) envioCreadoId.value = r.data.envioId;
    const id = editing.value ? route.params.id : envioCreadoId.value;
    const quedaEsperandoChofer = esperandoChofer.value;
    if (!editing.value && !technologyMode.value && !quedaEsperandoChofer) {
      try {
        await transporteService.create({
          envioId: Number(id),
          tipoTransporteId: Number(form.transportTypeId),
          choferInternoId: form.internalDriverId ? Number(form.internalDriverId) : null,
          nombreResponsable: form.privateName || null,
          parentesco: form.relationship || null,
          tipoDocumento: Number(form.documentType) || TIPO_CEDULA,
          documentoResponsable: form.privateId || null,
          placaVehiculo: form.vehiclePlate || null,
        });
      } catch (e) {
        // Se dice que el envío sí quedó creado: sin esto la persona creía que no se guardó nada.
        ui.notify(
          `El envío se creó, pero no se pudo registrar el transporte: ${e.userMessage || "error inesperado"}. Corrige el transporte y vuelve a guardar.`,
          "error",
        );
        return;
      }
    }
    envioCreadoId.value = null;
    ui.notify(
      editing.value
        ? "Envío actualizado correctamente."
        : quedaEsperandoChofer
          ? "Envío creado. Queda esperando chofer: entrégalo cuando Transportación programe uno."
          : "Envío creado correctamente.",
    );
    router.push(`/envios/${id}`);
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible guardar el envío.", "error");
  } finally {
    saving.value = false;
  }
}
watch(
  () => form.originId,
  () => {
    if (
      form.destinationId &&
      !destinationLocations.value.some((x) => x.ubicacionId === Number(form.destinationId))
    )
      fijarDestino("");
    if (!editing.value && origin.value && !isTechnology(origin.value)) {
      const technologyHeadquarters = locations.value.find(
        (location) =>
          isTechnology(location) &&
          (/centro\s*sede/i.test(location.nombre || "") || /tecnolog/i.test(location.nombre || "")),
      );
      if (technologyHeadquarters) fijarDestino(technologyHeadquarters.ubicacionId);
    }
  },
);
// También depende del inventario: si el serial de GLPI llega antes que la lista del origen, se
// reintenta cuando esta llega.
watch(() => [item.serial, item.equipoDeGlpi, availableEquipment.value], reconocerEquipoDeGlpi);
watch(
  () => item.existingId,
  (id) => {
    const e = registeredEquipment.value.find((x) => x.equipoId === Number(id));
    if (e) fill(e);
  },
);
onMounted(load);
</script>
<template>
  <div class="shipment-create-page">
    <PageHeader
      :title="editing ? 'Editar envío' : 'Crear envío'"
      subtitle="Registra la información logística y los equipos asociados"
      ><button class="btn btn-secondary" type="button" @click="router.push('/envios')">
        <ArrowLeft :size="16" /> Cancelar</button
      ><button class="btn btn-primary" type="button" :disabled="saving || loading" @click="submit">
        <Save :size="16" /> {{ saving ? "Guardando…" : "Guardar envío" }}
      </button></PageHeader
    >
    <div v-if="loading" class="loading-state">Cargando catálogos…</div>
    <form v-else class="shipment-create-layout" @submit.prevent="submit">
      <main class="shipment-create-main">
        <ShipmentSection title="Información general"
          ><ShipmentGeneralSection
            :form="form"
            :errors="errors"
            :locations="locations"
            :destination-locations="destinationLocations"
            :flow-label="flowLabel"
            :destino-fijado="destinoFijado"
            :readonly-destination="destinoFijadoFilial"
            :readonly-origin="origenFijado"
            :motivo-origen-fijado="motivoOrigenFijado" /></ShipmentSection
        ><ShipmentSection v-if="!technologyMode" title="Transportación"
          ><ShipmentTransportSection
            :form="form"
            :transport-types="transportTypes"
            :drivers="opcionesChofer"
            :errors="errors"
            :sin-chofer-programado="sinChoferProgramado"
            :solicitud="rutaHoy.solicitudAbierta"
            @solicitar-emergencia="solicitarEmergencia" /></ShipmentSection
        ><ShipmentSection title="Equipos"
          ><ShipmentEquipmentSection
            :item="item"
            :equipments="form.equipment"
            :types="types"
            :registered-equipment="availableEquipment"
            :origen-es-tecnologia="isTechnology(origin)"
            :nombre-filial-destino="destination?.nombre || ''"
            :inventario-cargado="inventarioCargado"
            @add="addEquipment"
            @remove="removeEquipment"
            @edit="editEquipment"
        /></ShipmentSection>
      </main>
      <ShipmentSummary
        :form="form"
        :origin-name="origin?.nombre"
        :destination-name="destination?.nombre"
        :flow-label="flowLabel"
      />
    </form>
    <ShipmentEquipmentEditModal
      :open="Boolean(equipoEnEdicion)"
      :equipment="equipoEnEdicion"
      :equipments="form.equipment"
      :types="types"
      :puede-editar-equipo="auth.can('equipos.gestionar')"
      @close="equipoEnEdicion = null"
      @save="guardarEdicionEquipo"
    />
    <div v-if="confirmOpen" class="confirm-overlay" role="dialog" aria-modal="true">
      <div class="confirm-dialog">
        <button
          class="confirm-close"
          type="button"
          aria-label="Cerrar"
          @click="confirmOpen = false"
        >
          <X :size="17" />
        </button>
        <h2>Confirmar guardado</h2>
        <p>¿Deseas guardar este envío con la información indicada?</p>
        <dl class="confirm-summary">
          <div>
            <dt>Origen</dt>
            <dd>{{ origin?.nombre || "Sin seleccionar" }}</dd>
          </div>
          <div>
            <dt>Destino</dt>
            <dd>{{ destination?.nombre || "Sin seleccionar" }}</dd>
          </div>
          <div>
            <dt>Flujo operativo</dt>
            <dd>{{ flowLabel || "Por definir" }}</dd>
          </div>
          <div>
            <dt>Tipo de transporte</dt>
            <dd>{{ selectedTransportType?.nombre || "No indicado" }}</dd>
          </div>
          <div>
            <dt>Chofer / responsable</dt>
            <dd>
              {{
                esperandoChofer
                  ? "Esperando chofer"
                  : selectedDriver
                    ? [selectedDriver.nombreCompleto, selectedDriver.numeroEmpleado]
                        .filter(Boolean)
                        .join(" · ")
                    : form.privateName || "No indicado"
              }}
            </dd>
          </div>
          <div>
            <dt>Equipos</dt>
            <dd>{{ form.equipment.length }}</dd>
          </div>
          <div class="confirm-observations">
            <dt>Observaciones</dt>
            <dd>{{ form.notes || "Sin observaciones" }}</dd>
          </div>
        </dl>
        <div v-if="form.equipment.length" class="confirm-equipment-list">
          <h3>Equipos a asociar</h3>
          <article v-for="(equipment, index) in form.equipment" :key="equipment.id">
            <strong>{{ index + 1 }}. {{ equipment.typeName }}</strong
            ><span>Marca / modelo: {{ equipment.brand }} {{ equipment.model }}</span
            ><span
              >Serial: {{ equipment.serial || "No indicado" }} · Código:
              {{ equipment.assetCode || "No indicado" }}</span
            ><span>Ticket: {{ equipment.ticket }}</span
            ><span v-if="equipment.notes">Observación: {{ equipment.notes }}</span>
          </article>
        </div>
        <div class="confirm-actions">
          <button class="btn btn-secondary" type="button" @click="confirmOpen = false">
            Cancelar</button
          ><button class="btn btn-primary" type="button" :disabled="saving" @click="save">
            <Save :size="15" /> Confirmar y guardar
          </button>
        </div>
      </div>
    </div>
  </div>
</template>
