<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import Swal from "sweetalert2";
import { AlertTriangle, CalendarDays, Copy, RefreshCw } from "lucide-vue-next";
import BaseCard from "@/components/common/BaseCard.vue";
import PageHeader from "@/components/common/PageHeader.vue";
import { planDiaService } from "@/services/planDiaService";
import { vehiculoService } from "@/services/vehiculoService";
import { catalogoService } from "@/services/catalogoService";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { horaRD, partesDelDia } from "@/utils/fechas";
import { tipoVehiculo } from "@/utils/vehiculos";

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

function iconoVehiculo(fila) {
  const id = vehiculoDelBorrador(borradores[fila.choferInternoId] ?? { vehiculoId: "" });
  const v = vehiculos.value.find((x) => x.vehiculoId === id);
  return v ? tipoVehiculo(v.tipo).icono : null;
}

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

function resumenRuta(fila) {
  const n = borradores[fila.choferInternoId]?.ubicacionIds.length ?? 0;
  return n === 1 ? "1 filial" : `${n} filiales`;
}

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

function abrirRuta(evento, fila) {
  if (sinVehiculo(fila)) evento.preventDefault();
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
      <p v-if="plan && !editable" class="aviso">Los días pasados solo se consultan.</p>

      <div v-if="cargando && !plan" class="loading-state">Cargando…</div>
      <div v-else-if="!filas.length" class="empty-state">No hay choferes activos.</div>
      <div v-else class="filas" :aria-busy="cargando">
        <article
          v-for="fila in filas"
          :key="fila.choferInternoId"
          class="fila"
          :class="{ terminada: fila.terminoRuta }"
        >
          <div class="chofer">
            <strong>{{ fila.nombreChofer }}</strong>
            <span class="codigo">{{ fila.numeroEmpleado }}</span>
            <div class="etiquetas">
              <span v-if="conEmergencia(fila)" class="status-badge tone-warning">Emergencia</span>
              <span v-if="!fila.choferActivo" class="status-badge tone-neutral">Inactivo</span>
              <span v-if="fila.terminoRuta" class="status-badge tone-neutral"
                >Terminó su ruta<template v-if="fila.fechaTerminoRuta">
                  · {{ horaRD(fila.fechaTerminoRuta) }}</template
                ></span
              >
            </div>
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
                <option value="">— No sale hoy —</option>
                <option
                  v-for="o in opcionesVehiculo(fila)"
                  :key="o.id"
                  :value="o.id"
                  :disabled="!!o.con"
                >
                  {{ o.texto }}<template v-if="o.con"> · con {{ o.con }}</template>
                </option>
              </select>
            </span>
          </label>

          <div class="campo">
            <span class="rotulo">Ruta de hoy</span>
            <details class="ruta" :class="{ deshabilitada: sinVehiculo(fila) }">
              <summary :aria-disabled="sinVehiculo(fila)" @click="abrirRuta($event, fila)">
                {{ resumenRuta(fila) }}
              </summary>
              <fieldset
                class="filiales"
                :disabled="soloLectura(fila) || sinVehiculo(fila) || ocupada[fila.choferInternoId]"
              >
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

          <div class="acciones">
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
  margin-bottom: 12px;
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
.aviso {
  margin: 0 0 12px;
  padding: 8px 12px;
  border: 1px solid var(--border);
  border-radius: 6px;
  background: #edf0f4;
  color: var(--ink);
  font-size: 13px;
}
.filas {
  display: grid;
  gap: 8px;
}
.fila {
  display: grid;
  grid-template-columns: minmax(170px, 1.1fr) minmax(210px, 1.2fr) minmax(200px, 1.2fr) auto;
  align-items: start;
  gap: 10px 14px;
  padding: 12px;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  background: #fff;
}
.fila.terminada {
  background: #fafbfc;
}
.chofer {
  display: grid;
  gap: 2px;
  min-width: 0;
  overflow-wrap: anywhere;
  color: var(--ink);
}
.codigo {
  color: var(--muted);
  font-size: 12px;
}
.etiquetas {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  margin-top: 4px;
}
.status-badge {
  white-space: normal;
}
.campo {
  display: grid;
  gap: 4px;
  min-width: 0;
}
.rotulo {
  color: var(--muted);
  font-size: 11px;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.035em;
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
}
.icono {
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 30px;
  height: 30px;
  border-radius: 50%;
  background: var(--nav);
  color: #fff;
}
.ruta {
  border: 1px solid #d7dde7;
  border-radius: 6px;
  background: #fff;
}
.ruta summary {
  min-height: 34px;
  display: flex;
  align-items: center;
  padding: 0 10px;
  color: var(--ink);
  font-size: 13px;
  cursor: pointer;
}
.ruta.deshabilitada summary {
  color: var(--muted);
  cursor: not-allowed;
  opacity: 0.7;
}
.ruta summary:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}
.filiales {
  display: grid;
  gap: 2px;
  max-height: 240px;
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
.vacio {
  margin: 0;
  color: var(--muted);
  font-size: 12px;
}
.acciones {
  display: flex;
  flex-wrap: wrap;
  justify-content: flex-end;
  gap: 6px;
  padding-top: 18px;
}
.acciones .btn {
  min-height: 32px;
  padding: 0 11px;
  font-size: 12px;
}
@media (max-width: 1023px) {
  .fila {
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  }
  .chofer {
    grid-column: 1 / -1;
  }
  .acciones {
    grid-column: 1 / -1;
    padding-top: 0;
  }
}
@media (max-width: 599px) {
  .fila {
    grid-template-columns: minmax(0, 1fr);
  }
  .acciones {
    justify-content: stretch;
  }
  .acciones .btn {
    flex: 1;
  }
  .copiar {
    margin-left: 0;
    width: 100%;
  }
}
</style>
