<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import Swal from "sweetalert2";
import { AlertTriangle, CalendarDays, Copy, RefreshCw, Search } from "lucide-vue-next";
import BaseCard from "@/components/common/BaseCard.vue";
import PageHeader from "@/components/common/PageHeader.vue";
import { planDiaService } from "@/services/planDiaService";
import { vehiculoService } from "@/services/vehiculoService";
import { catalogoService } from "@/services/catalogoService";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { horaRD, partesDelDia } from "@/utils/fechas";
import { colorVehiculo, tipoVehiculo } from "@/utils/vehiculos";

// Plan del día: con qué vehículo sale cada chofer y qué filiales visita. Hoy y días futuros se
// editan fila por fila; los pasados solo se consultan. El día inicial lo dice el servidor (RD).
const ui = useUiStore();
const plan = ref(null);
const fecha = ref("");
const vehiculos = ref([]);
const filiales = ref([]);
const borradores = reactive({});
const ocupada = reactive({});
const cargando = ref(true);
const copiando = ref(false);

const editable = computed(() => plan.value?.editable === true);
const esHoy = computed(() => !!plan.value && plan.value.fecha === plan.value.hoy);
const dia = computed(() => (plan.value ? partesDelDia(plan.value.fecha) : null));
const filas = computed(() => plan.value?.filas ?? []);
// Viajes de emergencia que las filiales pidieron hoy y nadie ha atendido. El servidor los manda solo
// para hoy; se cierran solos cuando la filial entra en la ruta de un chofer.
const solicitudes = computed(() => (esHoy.value ? (plan.value?.solicitudesAbiertas ?? []) : []));
const esFilial = (x) => x.tipo === 1 || x.tipo === "Filial";
const busqueda = ref("");
const filtro = ref("todos");

const ordenarIds = (ids) => [...ids].sort((a, b) => a - b);
const vehiculoDelBorrador = (b) => (b.vehiculoId === "" ? null : Number(b.vehiculoId));

function reiniciar(fila) {
  borradores[fila.choferInternoId] = {
    vehiculoId: fila.vehiculoId ?? "",
    ubicacionIds: ordenarIds(fila.ruta.map((r) => r.ubicacionId)),
  };
}

// Solo cuenta la última respuesta: cambiar de día rápido no deja pintado un día viejo.
let consulta = 0;
async function cargarPlan(diaPedido) {
  const actual = ++consulta;
  cargando.value = true;
  try {
    const { data } = await planDiaService.obtener(diaPedido || undefined);
    if (actual !== consulta) return;
    for (const id of Object.keys(borradores)) delete borradores[id];
    data.filas.forEach(reiniciar);
    plan.value = data;
    fecha.value = data.fecha;
  } catch (e) {
    if (actual === consulta)
      ui.notify(e.userMessage || "No fue posible cargar el plan del día.", "error");
  } finally {
    if (actual === consulta) cargando.value = false;
  }
}

async function cargarCatalogos() {
  try {
    const [v, u] = await Promise.all([vehiculoService.activos(), catalogoService.allLocations()]);
    vehiculos.value = [...(v.data ?? [])].sort((a, b) => a.placa.localeCompare(b.placa, "es"));
    filiales.value = u
      .filter((x) => esFilial(x) && x.activo !== false)
      .sort((a, b) => a.nombre.localeCompare(b.nombre, "es"));
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los vehículos y las filiales.", "error");
  }
}

function actualizar() {
  cargarCatalogos();
  cargarPlan(fecha.value);
}
onMounted(() => {
  cargarCatalogos();
  cargarPlan();
});

// Quién tiene cada vehículo ese día (lo guardado, sin contar a los que ya terminaron su ruta).
const ocupantes = computed(() => {
  const mapa = new Map();
  for (const f of filas.value) if (f.vehiculoId && !f.terminoRuta) mapa.set(f.vehiculoId, f);
  return mapa;
});
function ocupadoPor(vehiculoId, fila) {
  const otro = ocupantes.value.get(vehiculoId);
  return otro && otro.choferInternoId !== fila.choferInternoId ? otro.nombreChofer : null;
}

function opcionesVehiculo(fila) {
  const opciones = vehiculos.value.map((v) => ({
    id: v.vehiculoId,
    texto: `${v.placa} · ${v.marca} ${v.modelo}`,
    con: ocupadoPor(v.vehiculoId, fila),
  }));
  // El vehículo guardado puede estar inactivo hoy: se muestra igual para no perderlo de vista.
  if (fila.vehiculoId && !opciones.some((o) => o.id === fila.vehiculoId))
    opciones.unshift({ id: fila.vehiculoId, texto: `${fila.placa} · ${fila.vehiculo}`, con: null });
  return opciones;
}

// El vehículo elegido en el borrador (lo que se ve, aunque no se haya guardado).
function vehiculoElegido(fila) {
  const id = vehiculoDelBorrador(borradores[fila.choferInternoId] ?? { vehiculoId: "" });
  return id == null ? null : (vehiculos.value.find((x) => x.vehiculoId === id) ?? null);
}

function iconoVehiculo(fila) {
  const v = vehiculoElegido(fila);
  return v ? tipoVehiculo(v.tipo).icono : null;
}

/** Iniciales de las dos primeras palabras del nombre. */
function iniciales(nombre) {
  return (nombre ?? "")
    .trim()
    .split(/s+/)
    .slice(0, 2)
    .map((p) => p.charAt(0))
    .join("")
    .toUpperCase();
}

// La tarjeta se pinta con el color del vehículo con que sale, como en Vehículos. Sin color
// reconocido queda el azul institucional (CSS); si no sale, terminó o el chofer está inactivo,
// gris (CSS, por clase).
function estiloFila(fila) {
  if (fila.terminoRuta || !fila.choferActivo || sinVehiculo(fila)) return {};
  const c = colorVehiculo(vehiculoElegido(fila)?.color);
  if (!c) return {};
  return {
    "--tono": c.tono,
    "--tono-suave": `color-mix(in srgb, ${c.tono} 16%, #fff)`,
    "--tinta": c.claro ? "var(--ink)" : "#fff",
  };
}

// Las paradas elegidas en el borrador, en el orden de la lista de filiales, para mostrarlas como
// fichas sin abrir el desplegable.
function paradas(fila) {
  const elegidas = new Set(borradores[fila.choferInternoId]?.ubicacionIds ?? []);
  return opcionesFiliales(fila).filter((o) => elegidas.has(o.id));
}

const CRITERIOS = {
  todos: () => true,
  salen: (f) => !!f.vehiculoId && !f.terminoRuta,
  noSalen: (f) => !f.vehiculoId && !f.terminoRuta,
  terminaron: (f) => f.terminoRuta,
  emergencia: (f) => conEmergencia(f),
};
const filtros = computed(() =>
  [
    { clave: "todos", texto: "Todos" },
    { clave: "salen", texto: "Salen" },
    { clave: "noSalen", texto: "No salen" },
    { clave: "terminaron", texto: "Terminaron su ruta" },
    { clave: "emergencia", texto: "Emergencia", alerta: true },
  ]
    .map((f) => ({ ...f, conteo: filas.value.filter(CRITERIOS[f.clave]).length }))
    // Emergencia y Terminaron solo aparecen si hay alguno (o si es el filtro que se está mirando).
    .filter(
      (f) =>
        !["emergencia", "terminaron"].includes(f.clave) || f.conteo > 0 || filtro.value === f.clave,
    ),
);
const visibles = computed(() => {
  const termino = busqueda.value.trim().toLowerCase();
  return filas.value.filter(CRITERIOS[filtro.value]).filter(
    (f) =>
      !termino ||
      f.nombreChofer.toLowerCase().includes(termino) ||
      String(f.numeroEmpleado ?? "")
        .toLowerCase()
        .includes(termino) ||
      String(f.placa ?? "")
        .toLowerCase()
        .includes(termino),
  );
});
// Un filtro que se queda vacío (p. ej., Emergencia al atender la última) vuelve a Todos.
watch(filtros, (lista) => {
  if (!lista.some((f) => f.clave === filtro.value)) filtro.value = "todos";
});

function opcionesFiliales(fila) {
  const opciones = filiales.value.map((f) => ({ id: f.ubicacionId, nombre: f.nombre }));
  // Una parada guardada cuya filial ya no está activa sigue visible para poder quitarla.
  for (const r of fila.ruta)
    if (!opciones.some((o) => o.id === r.ubicacionId))
      opciones.push({ id: r.ubicacionId, nombre: r.nombre, inactiva: true });
  return opciones.map((o) => ({
    ...o,
    emergencia: fila.ruta.some((r) => r.ubicacionId === o.id && r.esEmergencia),
  }));
}

const conEmergencia = (fila) => fila.esEmergencia || fila.ruta.some((r) => r.esEmergencia);
const soloLectura = (fila) => !editable.value || fila.terminoRuta || !fila.choferActivo;
const sinVehiculo = (fila) => borradores[fila.choferInternoId]?.vehiculoId === "";

function cambio(fila) {
  const b = borradores[fila.choferInternoId];
  if (!b) return false;
  if (vehiculoDelBorrador(b) !== (fila.vehiculoId ?? null)) return true;
  const antes = ordenarIds(fila.ruta.map((r) => r.ubicacionId));
  const ahora = ordenarIds(b.ubicacionIds);
  return antes.length !== ahora.length || antes.some((id, i) => id !== ahora[i]);
}
const hayCambios = computed(() => filas.value.some((f) => !soloLectura(f) && cambio(f)));

// Sin vehículo no hay ruta: el servidor la rechaza, así que se vacía al quitar el vehículo.
function alCambiarVehiculo(fila) {
  const b = borradores[fila.choferInternoId];
  if (b.vehiculoId === "") b.ubicacionIds = [];
}

function reemplazar(nueva) {
  const i = plan.value.filas.findIndex((f) => f.choferInternoId === nueva.choferInternoId);
  if (i >= 0) plan.value.filas.splice(i, 1, nueva);
  reiniciar(nueva);
  // El servidor cierra la solicitud de emergencia de una filial al ponerla en una ruta (parada de
  // emergencia): se quita aquí sin recargar el plan, que borraría lo no guardado de otras filas.
  const atendidas = new Set(nueva.ruta.filter((r) => r.esEmergencia).map((r) => r.ubicacionId));
  if (atendidas.size && plan.value.solicitudesAbiertas)
    plan.value.solicitudesAbiertas = plan.value.solicitudesAbiertas.filter(
      (s) => !atendidas.has(s.ubicacionId),
    );
}

async function guardar(fila) {
  const b = borradores[fila.choferInternoId];
  ocupada[fila.choferInternoId] = true;
  try {
    const { data } = await planDiaService.guardarFila(plan.value.fecha, fila.choferInternoId, {
      vehiculoId: vehiculoDelBorrador(b),
      ubicacionIds: ordenarIds(b.ubicacionIds),
    });
    reemplazar(data);
    ui.notify(`Plan de ${data.nombreChofer} guardado.`);
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible guardar el plan.", "error");
  } finally {
    ocupada[fila.choferInternoId] = false;
  }
}

async function onFecha(evento) {
  const valor = evento.target.value;
  if (!valor || valor === fecha.value) {
    evento.target.value = fecha.value;
    return;
  }
  if (
    hayCambios.value &&
    !(await confirmAction({
      title: "Cambios sin guardar",
      text: "Hay filas con cambios sin guardar. Si cambias de día se perderán.",
      confirmText: "Cambiar de día",
      icon: "warning",
    }))
  ) {
    evento.target.value = fecha.value;
    return;
  }
  cargarPlan(valor);
}

async function copiarAyer() {
  if (
    hayCambios.value &&
    !(await confirmAction({
      title: "Cambios sin guardar",
      text: "Hay filas con cambios sin guardar. Si copias el plan de ayer se perderán.",
      confirmText: "Copiar igual",
      icon: "warning",
    }))
  )
    return;
  copiando.value = true;
  try {
    const { data } = await planDiaService.copiarAyer(plan.value.fecha);
    let texto = `Se copió el plan de ${data.copiados} chofer(es).`;
    if (data.omitidos > 0)
      texto += ` ${data.omitidos} no se copiaron (ya tenían plan, o el vehículo estaba ocupado o inactivo).`;
    ui.notify(texto, data.copiados > 0 ? "success" : "info");
    await cargarPlan(plan.value.fecha);
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible copiar el plan de ayer.", "error");
  } finally {
    copiando.value = false;
  }
}

async function terminar(fila) {
  if (
    !(await confirmAction({
      title: "Terminó su ruta",
      text: `${fila.nombreChofer} dejará de aparecerle a las filiales y su vehículo quedará libre.`,
      confirmText: "Terminó su ruta",
    }))
  )
    return;
  ocupada[fila.choferInternoId] = true;
  try {
    const { data } = await planDiaService.terminar(fila.choferInternoId);
    reemplazar(data);
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible marcar que terminó su ruta.", "error");
  } finally {
    ocupada[fila.choferInternoId] = false;
  }
}

async function reabrir(fila) {
  const libres = vehiculos.value.filter((v) => !ocupadoPor(v.vehiculoId, fila));
  if (!libres.length) return ui.notify("No hay vehículos libres para reabrir su ruta.", "warning");
  // SweetAlert pinta las opciones como HTML: placas y marcas se escapan. Un Map conserva el orden.
  const opciones = new Map(
    libres.map((v) => [
      String(v.vehiculoId),
      `${escapeHtml(v.placa)} · ${escapeHtml(v.marca)} ${escapeHtml(v.modelo)}`,
    ]),
  );
  const actual = libres.some((v) => v.vehiculoId === fila.vehiculoId)
    ? String(fila.vehiculoId)
    : "";
  const { isConfirmed, value } = await Swal.fire({
    title: "Reabrir ruta",
    html: `<p>¿Con qué vehículo vuelve a salir <strong>${escapeHtml(fila.nombreChofer)}</strong>?</p>`,
    input: "select",
    inputOptions: opciones,
    inputValue: actual,
    inputPlaceholder: "Selecciona el vehículo",
    showCancelButton: true,
    confirmButtonText: "Reabrir",
    cancelButtonText: "Cancelar",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#6b7c87",
    inputValidator: (v) => (v ? undefined : "Selecciona un vehículo."),
  });
  if (!isConfirmed) return;
  ocupada[fila.choferInternoId] = true;
  try {
    const { data } = await planDiaService.reabrir(fila.choferInternoId, Number(value));
    reemplazar(data);
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible reabrir su ruta.", "error");
  } finally {
    ocupada[fila.choferInternoId] = false;
  }
}
</script>

<template>
  <div>
    <PageHeader
      title="Plan del día"
      subtitle="Con qué vehículo sale cada chofer y qué filiales visita"
      ><button class="btn btn-secondary" :disabled="cargando" @click="actualizar()">
        <RefreshCw :size="16" /> Actualizar
      </button></PageHeader
    >
    <section v-if="solicitudes.length" class="emergencias" aria-labelledby="titulo-emergencias">
      <h2 id="titulo-emergencias">
        <AlertTriangle :size="18" aria-hidden="true" /> Solicitudes de viaje de emergencia
      </h2>
      <ul>
        <li v-for="s in solicitudes" :key="s.solicitudViajeEmergenciaId">
          <strong>{{ s.filial }}</strong>
          <span class="motivo">{{ s.motivo }}</span>
          <time :datetime="s.fechaSolicitud">{{ horaRD(s.fechaSolicitud) }}</time>
        </li>
      </ul>
      <p>Agrega la filial a la ruta de un chofer: el aviso se cierra solo.</p>
    </section>
    <BaseCard title="Choferes">
      <div class="barra">
        <label class="campo-fecha">
          <CalendarDays :size="16" aria-hidden="true" />
          <span class="sr-only">Día del plan</span>
          <input type="date" class="form-control" :value="fecha" @change="onFecha" />
        </label>
        <div v-if="dia" class="dia">
          <strong>{{ dia.semana }}</strong>
          <span>{{ dia.fecha }}</span>
          <span v-if="esHoy" class="status-badge tone-primary">Hoy</span>
        </div>
        <button
          v-if="editable"
          type="button"
          class="btn btn-secondary copiar"
          :disabled="copiando || cargando"
          @click="copiarAyer"
        >
          <Copy :size="16" /> Copiar el plan de ayer
        </button>
      </div>
      <div class="barra">
        <label class="filter-search buscador">
          <Search :size="16" aria-hidden="true" />
          <span class="sr-only">Buscar chofer</span>
          <input
            v-model="busqueda"
            type="search"
            placeholder="Buscar por chofer, código o placa…"
          />
        </label>
      </div>
      <div class="chips" role="group" aria-label="Filtrar choferes">
        <button
          v-for="f in filtros"
          :key="f.clave"
          type="button"
          class="chip"
          :class="{ activo: filtro === f.clave, alerta: f.alerta }"
          :aria-pressed="filtro === f.clave"
          @click="filtro = f.clave"
        >
          {{ f.texto }} <b>{{ f.conteo }}</b>
        </button>
      </div>
      <p v-if="plan && !editable" class="aviso">Los días pasados solo se consultan.</p>

      <div v-if="cargando && !plan" class="loading-state">Cargando…</div>
      <div v-else-if="!filas.length" class="empty-state">No hay choferes activos.</div>
      <div v-else-if="!visibles.length" class="empty-state">
        No hay choferes que coincidan con la búsqueda.
      </div>
      <div v-else class="tarjetas" :aria-busy="cargando">
        <article
          v-for="fila in visibles"
          :key="fila.choferInternoId"
          class="tarjeta"
          :class="{
            apagada: fila.terminoRuta || !fila.choferActivo || sinVehiculo(fila),
            terminada: fila.terminoRuta,
          }"
          :style="estiloFila(fila)"
        >
          <div class="cabeza">
            <span class="iniciales" aria-hidden="true">{{ iniciales(fila.nombreChofer) }}</span>
            <div>
              <strong>{{ fila.nombreChofer }}</strong>
              <small>Código {{ fila.numeroEmpleado }}</small>
            </div>
          </div>
          <div
            v-if="
              conEmergencia(fila) ||
              !fila.choferActivo ||
              fila.terminoRuta ||
              (!soloLectura(fila) && cambio(fila))
            "
            class="etiquetas"
          >
            <span v-if="conEmergencia(fila)" class="status-badge tone-warning">Emergencia</span>
            <span v-if="!fila.choferActivo" class="status-badge tone-neutral">Inactivo</span>
            <span v-if="fila.terminoRuta" class="status-badge tone-neutral"
              >Terminó su ruta<template v-if="fila.fechaTerminoRuta">
                a las {{ horaRD(fila.fechaTerminoRuta) }}</template
              ></span
            >
            <span v-if="!soloLectura(fila) && cambio(fila)" class="status-badge tone-primary"
              >Sin guardar</span
            >
          </div>

          <label class="campo">
            <span class="rotulo">Vehículo</span>
            <span class="con-icono">
              <span class="icono" aria-hidden="true">
                <component :is="iconoVehiculo(fila)" v-if="iconoVehiculo(fila)" :size="16" />
              </span>
              <select
                v-model="borradores[fila.choferInternoId].vehiculoId"
                class="form-control"
                :disabled="soloLectura(fila) || ocupada[fila.choferInternoId]"
                @change="alCambiarVehiculo(fila)"
              >
                <option value="">No sale hoy</option>
                <option
                  v-for="o in opcionesVehiculo(fila)"
                  :key="o.id"
                  :value="o.id"
                  :disabled="!!o.con"
                >
                  {{ o.texto }}<template v-if="o.con"> (con {{ o.con }})</template>
                </option>
              </select>
            </span>
          </label>

          <div class="campo ruta-campo">
            <span class="rotulo">
              Ruta
              <template v-if="paradas(fila).length">
                ({{ paradas(fila).length }}
                {{ paradas(fila).length === 1 ? "filial" : "filiales" }})</template
              >
            </span>
            <ul v-if="paradas(fila).length" class="paradas">
              <li
                v-for="p in paradas(fila)"
                :key="p.id"
                :class="{ emergencia: p.emergencia, inactiva: p.inactiva }"
              >
                <AlertTriangle v-if="p.emergencia" :size="12" aria-label="Emergencia" />
                {{ p.nombre }}
              </li>
            </ul>
            <p v-else class="vacio">
              {{
                sinVehiculo(fila)
                  ? soloLectura(fila)
                    ? "No salió."
                    : "Elige un vehículo para armar su ruta."
                  : "Sin filiales en la ruta."
              }}
            </p>
            <details v-if="!soloLectura(fila) && !sinVehiculo(fila)" class="ruta">
              <summary>Elegir filiales</summary>
              <fieldset class="filiales" :disabled="ocupada[fila.choferInternoId]">
                <legend class="sr-only">Filiales de la ruta de {{ fila.nombreChofer }}</legend>
                <label v-for="f in opcionesFiliales(fila)" :key="f.id" class="filial">
                  <input
                    v-model="borradores[fila.choferInternoId].ubicacionIds"
                    type="checkbox"
                    :value="f.id"
                  />
                  <span>{{ f.nombre }}</span>
                  <span v-if="f.inactiva" class="status-badge tone-neutral">Inactiva</span>
                  <span v-if="f.emergencia" class="status-badge tone-warning">Emergencia</span>
                </label>
                <p v-if="!opcionesFiliales(fila).length" class="vacio">No hay filiales activas.</p>
              </fieldset>
            </details>
          </div>

          <div
            v-if="!soloLectura(fila) || (esHoy && (fila.vehiculoId || fila.terminoRuta))"
            class="acciones"
          >
            <button
              v-if="!soloLectura(fila)"
              type="button"
              class="btn btn-primary"
              :disabled="!cambio(fila) || ocupada[fila.choferInternoId]"
              @click="guardar(fila)"
            >
              Guardar
            </button>
            <button
              v-if="esHoy && fila.vehiculoId && !fila.terminoRuta"
              type="button"
              class="btn btn-secondary"
              :disabled="ocupada[fila.choferInternoId]"
              @click="terminar(fila)"
            >
              Terminó su ruta
            </button>
            <button
              v-if="esHoy && fila.terminoRuta"
              type="button"
              class="btn btn-secondary"
              :disabled="ocupada[fila.choferInternoId]"
              @click="reabrir(fila)"
            >
              Reabrir
            </button>
          </div>
        </article>
      </div>
    </BaseCard>
  </div>
</template>

<style scoped>
/* Ámbar de los estados (#9a5b00) sobre el fondo de .tone-warning: tonos ya usados en el sistema. */
.emergencias {
  margin-bottom: 14px;
  padding: 12px 14px;
  border: 1px solid var(--border);
  border-left: 4px solid #9a5b00;
  border-radius: var(--radius);
  background: #fff3dc;
  color: #9a5b00;
}
.emergencias h2 {
  display: flex;
  align-items: center;
  gap: 8px;
  margin: 0 0 8px;
  font-size: 14px;
}
.emergencias ul {
  display: grid;
  gap: 4px;
  margin: 0 0 8px;
  padding: 0;
  list-style: none;
}
.emergencias li {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  gap: 4px 10px;
  font-size: 13px;
  overflow-wrap: anywhere;
}
.emergencias .motivo {
  flex: 1;
  min-width: 160px;
  color: var(--ink);
}
.emergencias time {
  font-weight: 600;
  white-space: nowrap;
}
.emergencias p {
  margin: 0;
  font-size: 12px;
}
.barra {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px 14px;
  margin-bottom: 10px;
}
.campo-fecha {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  color: var(--muted);
}
.dia {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 8px;
  color: var(--ink);
  font-size: 13px;
}
.dia span:not(.status-badge) {
  color: var(--muted);
}
.copiar {
  margin-left: auto;
}
.buscador {
  flex: 1;
  min-width: 180px;
  height: 36px;
  background: #fff;
}
.buscador input {
  height: 34px;
  outline: none;
  background: transparent;
  color: var(--ink);
}
.chips {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-bottom: 12px;
}
.chip {
  border: 1px solid var(--border);
  border-radius: 999px;
  padding: 3px 10px;
  background: #fff;
  color: var(--ink);
  font-size: 12px;
}
.chip b {
  font-weight: 700;
}
.chip:hover:not(.activo) {
  background: #eef2f4;
}
.chip.activo {
  background: var(--primary);
  border-color: var(--primary);
  color: #fff;
}
/* Emergencia con el ámbar de los avisos del sistema. */
.chip.alerta:not(.activo) {
  border-color: #9a5b00;
  color: #9a5b00;
}
.chip:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}
.aviso {
  margin: 0 0 12px;
  padding: 8px 12px;
  border: 1px solid var(--border);
  border-radius: 6px;
  background: #edf0f4;
  color: var(--ink);
  font-size: 13px;
}
.tarjetas {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  align-items: start;
  gap: 10px;
}
/* Mismo estilo que Choferes y Vehículos: el color del vehículo con que sale (estiloFila), o el
   azul institucional si su color no se reconoce. Si no sale, terminó o está inactivo, gris. */
.tarjeta {
  --tono: var(--nav);
  --tono-suave: #e6eef2;
  display: grid;
  align-content: start;
  gap: 10px;
  padding: 12px;
  border: 1px solid var(--border);
  border-left: 4px solid var(--tono);
  border-radius: var(--radius);
  background: linear-gradient(135deg, var(--tono-suave) 0, #fff 55%);
  transition: border-color 0.2s;
}
.tarjeta.apagada {
  --tono: #58677d;
  --tono-suave: #edf1f5;
}
.tarjeta.terminada {
  opacity: 0.75;
}
.cabeza {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 0;
}
.cabeza > div {
  display: grid;
  min-width: 0;
  overflow-wrap: anywhere;
  color: var(--ink);
}
.cabeza small {
  color: var(--muted);
  font-size: 12px;
}
.iniciales {
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 38px;
  height: 38px;
  border-radius: 50%;
  background: var(--tono);
  color: var(--tinta, #fff);
  font-weight: 700;
  box-shadow: 0 0 0 4px var(--tono-suave);
  transition: background-color 0.2s;
}
.etiquetas {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  margin-top: -2px;
}
.status-badge {
  white-space: normal;
}
.campo {
  display: grid;
  gap: 5px;
  min-width: 0;
  padding-top: 8px;
  border-top: 1px solid color-mix(in srgb, var(--tono) 18%, #fff);
}
.rotulo {
  color: var(--muted);
  font-size: 12px;
  font-weight: 600;
}
.con-icono {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
}
.con-icono select {
  flex: 1;
  width: 100%;
  min-width: 0;
}
.icono {
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 30px;
  height: 30px;
  border: 1px solid color-mix(in srgb, var(--tono) 35%, #fff);
  border-radius: 50%;
  background: #fff;
  color: var(--ink);
}
.paradas {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  margin: 0;
  padding: 0;
  list-style: none;
}
.paradas li {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 2px 8px;
  border: 1px solid color-mix(in srgb, var(--tono) 30%, #fff);
  border-radius: 999px;
  background: #fff;
  color: var(--ink);
  font-size: 12px;
  overflow-wrap: anywhere;
}
.paradas li.emergencia {
  border-color: #f0d49a;
  background: #fff3dc;
  color: #9a5b00;
  font-weight: 600;
}
.paradas li.inactiva {
  border-style: dashed;
  color: var(--muted);
}
.vacio {
  margin: 0;
  color: var(--muted);
  font-size: 12px;
}
.ruta {
  border: 1px solid #d7dde7;
  border-radius: 6px;
  background: #fff;
}
.ruta summary {
  min-height: 32px;
  display: flex;
  align-items: center;
  padding: 0 10px;
  color: var(--primary);
  font-size: 12px;
  font-weight: 600;
  cursor: pointer;
}
.ruta summary:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}
.filiales {
  display: grid;
  gap: 2px;
  max-height: 220px;
  overflow: auto;
  margin: 0;
  padding: 6px 10px 8px;
  border: 0;
  border-top: 1px solid #eef2f4;
}
.filial {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  padding: 3px 0;
  color: var(--ink);
  font-size: 13px;
  overflow-wrap: anywhere;
}
.filiales:disabled .filial {
  color: var(--muted);
}
.acciones {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}
.acciones .btn {
  min-height: 30px;
  padding: 0 10px;
  font-size: 12px;
}
@media (prefers-reduced-motion: reduce) {
  .tarjeta,
  .iniciales {
    transition: none;
  }
}
@media (max-width: 1279px) {
  .tarjetas {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
@media (max-width: 767px) {
  .tarjetas {
    grid-template-columns: minmax(0, 1fr);
  }
  .copiar {
    margin-left: 0;
    width: 100%;
  }
}
</style>
