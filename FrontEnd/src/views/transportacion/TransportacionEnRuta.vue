<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { useRouter } from "vue-router";
import Swal from "sweetalert2";
import {
  AlertTriangle,
  ArrowRight,
  ArrowRightLeft,
  Building2,
  Cpu,
  Eye,
  PlayCircle,
  RefreshCw,
  Search,
  Warehouse,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import StatusBadge from "@/components/common/StatusBadge.vue";
import EtiquetaSemaforo from "@/components/common/EtiquetaSemaforo.vue";
import EmptyState from "@/components/common/EmptyState.vue";
import { custodiaService } from "@/services/custodiaService";
import { catalogoService } from "@/services/catalogoService";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { escapeHtml, notifyNotificationsChanged } from "@/utils/confirm";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { useAvisoSinPlan } from "@/composables/useAvisoSinPlan";
import {
  AMBITO_TRAMO,
  cargarTiposIncidencia,
  nombreTipoIncidencia,
  tiposActivos,
} from "@/utils/tiposIncidencia";

// Lo que va en camino con un chofer interno. Aquí Transportación ve llegar los problemas que
// reportan los choferes y decide: sigue el mismo chofer, o se lo pasa a otro (uno o varios
// envíos a la vez). Es también la base del monitor de custodia.
const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
const { confirmarSinPlan } = useAvisoSinPlan();
const cargando = ref(true);
const trabajando = ref(false);
const envios = ref([]);
const elegidos = reactive(new Set());
const busqueda = ref("");
const filtro = ref("todos");

const BOTONES_SWAL = {
  showCancelButton: true,
  cancelButtonText: "Cancelar",
  reverseButtons: true,
  confirmButtonColor: "#3d5f70",
  cancelButtonColor: "#5f6e78",
  focusConfirm: false,
};

// En un cambio en curso el envío ya está en manos de Transportación esperando al chofer nuevo:
// no se vuelve a elegir hasta que confirme o lo rechace.
const elegible = (x) => !x.choferEnEspera;
const seleccion = computed(() => envios.value.filter((x) => elegidos.has(x.envioId)));
const conProblema = (x) => x.estadoCodigo === "INCIDENCIA_TRANSPORTACION";
const conIncidencia = computed(() => envios.value.filter(conProblema).length);

const CRITERIOS = {
  todos: () => true,
  transito: (x) => x.estadoCodigo === "EN_TRANSITO" && !x.choferEnEspera,
  problema: conProblema,
  espera: (x) => !!x.choferEnEspera,
};
const filtros = computed(() =>
  [
    { clave: "todos", texto: "Todos" },
    { clave: "transito", texto: "En tránsito" },
    { clave: "problema", texto: "Con problema", tono: "rojo" },
    { clave: "espera", texto: "Esperando chofer nuevo", tono: "ambar" },
  ]
    .map((f) => ({ ...f, conteo: envios.value.filter(CRITERIOS[f.clave]).length }))
    // Los de aviso solo aparecen si hay alguno (o si es el filtro que se está mirando).
    .filter((f) => !f.tono || f.conteo > 0 || filtro.value === f.clave),
);
// Un filtro que se queda vacío (se resolvió el último problema) vuelve a Todos.
watch(filtros, (lista) => {
  if (!lista.some((f) => f.clave === filtro.value)) filtro.value = "todos";
});
const visibles = computed(() => {
  const termino = busqueda.value.trim().toLowerCase();
  return envios.value.filter(CRITERIOS[filtro.value]).filter(
    (x) =>
      !termino ||
      [x.numeroEnvio, x.choferActual, x.choferEnEspera, x.origen, x.destino].some((v) =>
        String(v ?? "")
          .toLowerCase()
          .includes(termino),
      ),
  );
});
// "Elegir todos" actúa sobre lo que se ve: con un filtro puesto no elige lo que está escondido.
const todosElegidos = computed(
  () =>
    visibles.value.some(elegible) &&
    visibles.value.filter(elegible).every((x) => elegidos.has(x.envioId)),
);

// Color de la tarjeta por estado: rojo si hay un problema, ámbar mientras espera al chofer
// nuevo, azul institucional si va normal.
const tonoTarjeta = (x) => (conProblema(x) ? "problema" : x.choferEnEspera ? "espera" : "normal");
const haciaTecnologia = (x) => direccion(x) === "Hacia Tecnología";

const direccion = (x) =>
  x.direccion === 1 || String(x.direccion).toLowerCase() === "haciatecnologia"
    ? "Hacia Tecnología"
    : "Hacia filial";
const fecha = (valor) =>
  valor
    ? new Date(valor).toLocaleString("es-DO", {
        day: "2-digit",
        month: "short",
        hour: "2-digit",
        minute: "2-digit",
      })
    : "—";

// Cada consulta lleva su número: si una vieja (la del sondeo) responde después de una más nueva
// (la de tras una acción), se descarta en vez de repintar el estado anterior.
let consulta = 0;
// El error se avisa una vez, no en cada consulta mientras dure la caída.
let errorAvisado = false;

async function cargar() {
  const numero = ++consulta;
  try {
    const { data } = await custodiaService.enRuta();
    if (numero !== consulta) return;
    errorAvisado = false;
    envios.value = data;
    // Lo elegido que ya no está (lo resolvió otra persona) deja de estar elegido.
    const visibles = new Set(data.filter(elegible).map((x) => x.envioId));
    for (const id of [...elegidos]) if (!visibles.has(id)) elegidos.delete(id);
  } catch (e) {
    if (numero === consulta && !errorAvisado) {
      errorAvisado = true;
      ui.notify(e.userMessage || "No fue posible cargar los envíos en ruta.", "error");
    }
  } finally {
    cargando.value = false;
  }
}

function alternar(id) {
  if (elegidos.has(id)) elegidos.delete(id);
  else elegidos.add(id);
}
function alternarTodos() {
  const lista = visibles.value.filter(elegible);
  if (todosElegidos.value) lista.forEach((x) => elegidos.delete(x.envioId));
  else lista.forEach((x) => elegidos.add(x.envioId));
}

async function cambiarChofer(filas) {
  let choferes = [];
  try {
    choferes = await catalogoService.allInternalDrivers({ soloActivos: true });
  } catch (e) {
    return ui.notify(e.userMessage || "No fue posible cargar los choferes.", "error");
  }
  // Solo los que pueden confirmar, y ninguno de los que ya llevan estos envíos.
  const actuales = new Set(filas.map((x) => x.choferActualId));
  const disponibles = choferes.filter(
    (x) => x.activo && x.usuarioId && !actuales.has(x.choferInternoId),
  );
  if (!disponibles.length)
    return ui.notify("No hay otro chofer activo con usuario vinculado.", "warning");
  const opcionesChofer = disponibles
    .map(
      (x) =>
        `<option value="${x.choferInternoId}">${escapeHtml(x.nombreCompleto)} (${escapeHtml(x.numeroEmpleado)})</option>`,
    )
    .join("");
  // Si el chofer ya reportó, se propone el tipo que reportó.
  const reportado = filas.length === 1 ? filas[0].tipoUltimaIncidencia : null;
  const opcionesTipo = tiposActivos(AMBITO_TRAMO)
    .map(
      (t) =>
        `<option value="${t.codigo}" ${t.codigo === reportado ? "selected" : ""}>${escapeHtml(t.nombre)}</option>`,
    )
    .join("");
  const lista = filas
    .map((x) => `${escapeHtml(x.numeroEnvio)} (${escapeHtml(x.choferActual)})`)
    .join("<br>");
  const { isConfirmed, value } = await Swal.fire({
    ...BOTONES_SWAL,
    title: filas.length === 1 ? "Cambiar chofer" : `Cambiar chofer de ${filas.length} envíos`,
    html: `
      <p style="text-align:left">${lista}</p>
      <p>Quien los lleva sigue respondiendo hasta que el chofer nuevo confirme que recibió los equipos.</p>
      <label class="swal-campo">Chofer nuevo
        <select id="cambio-chofer" class="swal2-select"><option value="">Selecciona el chofer</option>${opcionesChofer}</select>
      </label>
      <label class="swal-campo">Qué pasó
        <select id="cambio-tipo" class="swal2-select"><option value="">Selecciona el tipo</option>${opcionesTipo}</select>
      </label>
      <label class="swal-campo">Motivo del cambio
        <textarea id="cambio-motivo" class="swal2-textarea" maxlength="1500" placeholder="Ej.: se dañó el camión en Bonao"></textarea>
      </label>`,
    confirmButtonText: "Cambiar chofer",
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
  trabajando.value = true;
  try {
    const { data } = await custodiaService.cambiarChoferEnLote({
      ...value,
      envioIds: filas.map((x) => x.envioId),
    });
    ui.notify(
      `${data.length} envío(s) pasaron a ${data[0]?.nombreChofer}. Debe confirmar en su teléfono que recibió los equipos.`,
      "success",
    );
    elegidos.clear();
    notifyNotificationsChanged();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el chofer.", "error");
  } finally {
    trabajando.value = false;
    await cargar();
  }
}

async function registrarIncidencia(fila) {
  const opcionesTipo = tiposActivos(AMBITO_TRAMO)
    .map((t) => `<option value="${t.codigo}">${escapeHtml(t.nombre)}</option>`)
    .join("");
  const { isConfirmed, value } = await Swal.fire({
    ...BOTONES_SWAL,
    title: `Problema en el camino · ${escapeHtml(fila.numeroEnvio)}`,
    html: `
      <p>Para cuando el chofer <strong>${escapeHtml(fila.choferActual)}</strong> avisó por teléfono. El envío queda con incidencia y con el mismo chofer hasta que decidas.</p>
      <label class="swal-campo">Qué pasó
        <select id="inc-tipo" class="swal2-select"><option value="">Selecciona el tipo</option>${opcionesTipo}</select>
      </label>
      <label class="swal-campo">Descripción
        <textarea id="inc-descripcion" class="swal2-textarea" maxlength="2000"></textarea>
      </label>`,
    confirmButtonText: "Registrar incidencia",
    preConfirm: () => {
      const tipo = document.getElementById("inc-tipo").value;
      const descripcion = document.getElementById("inc-descripcion").value.trim();
      if (!tipo) return Swal.showValidationMessage("Selecciona qué pasó.");
      if (!descripcion) return Swal.showValidationMessage("Describe qué pasó.");
      return { tipo, descripcion };
    },
  });
  if (!isConfirmed) return;
  trabajando.value = true;
  try {
    await custodiaService.incidenciaEnRuta(fila.envioId, value);
    ui.notify(
      "Incidencia registrada. Decide si sigue el mismo chofer o cambias de chofer.",
      "success",
    );
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible registrar la incidencia.", "error");
  } finally {
    trabajando.value = false;
    await cargar();
  }
}

async function siguePorElMismo(fila) {
  const { isConfirmed, value } = await Swal.fire({
    ...BOTONES_SWAL,
    title: "Sigue el mismo chofer",
    html: `<p>${escapeHtml(fila.numeroEnvio)} seguirá en tránsito con <strong>${escapeHtml(fila.choferActual)}</strong>.</p>`,
    input: "textarea",
    inputPlaceholder: "¿Cómo se resolvió? Ej.: cambió la goma y sigue",
    inputAttributes: { maxlength: "2000" },
    confirmButtonText: "Continuar en tránsito",
    inputValidator: (v) => (v?.trim() ? undefined : "Escribe cómo se resolvió."),
  });
  if (!isConfirmed) return;
  trabajando.value = true;
  try {
    await custodiaService.continuarEnRuta(fila.envioId, { motivo: value.trim() });
    ui.notify("El envío sigue en tránsito con el mismo chofer.", "success");
    notifyNotificationsChanged();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible actualizar el envío.", "error");
  } finally {
    trabajando.value = false;
    await cargar();
  }
}

// Lo normal es que el chofer marque "Entregué en la sede" en su teléfono y Transportación lo
// confirme. Esto es para cuando no puede (sin usuario, inactivo, sin batería): se verifica equipo
// por equipo en "Recibir del chofer", en su nombre y con el motivo.
function recibidoEnSede(fila) {
  router.push({
    path: "/transportacion/recibir",
    query: { envios: String(fila.envioId), respaldo: "1" },
  });
}

onMounted(() => {
  cargar();
  cargarTiposIncidencia().catch(() => {});
});
useRefrescoAlVolver(cargar);
// Para ver llegar los reportes de los choferes sin tener que actualizar.
useConsultaPeriodica(cargar);
</script>

<template>
  <div>
    <PageHeader
      title="Envíos en ruta"
      subtitle="Lo que va en camino con un chofer: problemas reportados y cambios de chofer"
    >
      <button class="btn btn-secondary" :disabled="cargando" @click="cargar">
        <RefreshCw :size="16" /> Actualizar
      </button>
    </PageHeader>

    <button v-if="conIncidencia" type="button" class="alerta-ruta" @click="filtro = 'problema'">
      <AlertTriangle :size="16" aria-hidden="true" />
      {{
        conIncidencia === 1
          ? "1 envío con un problema en el camino espera tu decisión."
          : `${conIncidencia} envíos con un problema en el camino esperan tu decisión.`
      }}
      <span class="ver">Ver</span>
    </button>

    <BaseCard title="En camino">
      <div class="barra">
        <label class="filter-search buscador">
          <Search :size="16" aria-hidden="true" />
          <span class="sr-only">Buscar envío</span>
          <input
            v-model="busqueda"
            type="search"
            placeholder="Buscar por envío, chofer, origen o destino…"
          />
        </label>
        <button
          type="button"
          class="btn btn-accion"
          :disabled="trabajando || !seleccion.length"
          @click="cambiarChofer(seleccion)"
        >
          <ArrowRightLeft :size="16" /> Cambiar chofer ({{ seleccion.length }})
        </button>
      </div>
      <div class="barra">
        <div class="chips" role="group" aria-label="Filtrar envíos">
          <button
            v-for="f in filtros"
            :key="f.clave"
            type="button"
            class="chip"
            :class="[{ activo: filtro === f.clave }, f.tono]"
            :aria-pressed="filtro === f.clave"
            @click="filtro = f.clave"
          >
            {{ f.texto }} <b>{{ f.conteo }}</b>
          </button>
        </div>
        <label v-if="visibles.some(elegible)" class="elegir-todos">
          <input type="checkbox" :checked="todosElegidos" @change="alternarTodos" />
          Elegir todos
        </label>
      </div>

      <div v-if="cargando" class="loading-state">Cargando envíos en ruta…</div>
      <EmptyState v-else-if="!envios.length" />
      <div v-else-if="!visibles.length" class="empty-state">
        No hay envíos que coincidan con la búsqueda.
      </div>
      <div v-else class="tarjetas">
        <article
          v-for="x in visibles"
          :key="x.envioId"
          class="tarjeta"
          :class="[`tono-${tonoTarjeta(x)}`, { elegida: elegidos.has(x.envioId) }]"
        >
          <div class="cabeza">
            <span class="icono" aria-hidden="true">
              <component :is="haciaTecnologia(x) ? Cpu : Building2" :size="20" />
            </span>
            <div>
              <strong class="numero">{{ x.numeroEnvio }}</strong>
              <small>{{ direccion(x) }}</small>
            </div>
            <input
              v-if="elegible(x)"
              class="elegir"
              type="checkbox"
              :aria-label="`Elegir ${x.numeroEnvio}`"
              :checked="elegidos.has(x.envioId)"
              @change="alternar(x.envioId)"
            />
          </div>

          <p class="trayecto">
            <span>{{ x.origen }}</span>
            <ArrowRight :size="14" aria-label="hacia" />
            <span>{{ x.destino }}</span>
          </p>

          <div class="dato">
            <span class="chofer">
              <strong>{{ x.choferActual }}</strong>
              <small>Lo lleva desde {{ fecha(x.desde) }}</small>
            </span>
            <span class="estado">
              <StatusBadge :status="x.estadoCodigo" />
              <EtiquetaSemaforo :semaforo="x.semaforo" :horas="x.horasEnEtapa" />
            </span>
          </div>
          <p v-if="x.choferEnEspera" class="espera">
            Esperando a que {{ x.choferEnEspera }} confirme que recibió los equipos.
          </p>

          <div v-if="x.ultimaIncidencia" class="problema">
            <AlertTriangle :size="15" aria-hidden="true" />
            <div>
              <strong>{{ nombreTipoIncidencia(x.tipoUltimaIncidencia) }}</strong>
              <small>{{ fecha(x.fechaUltimaIncidencia) }}</small>
              <p>{{ x.ultimaIncidencia }}</p>
            </div>
          </div>

          <div class="acciones">
            <button
              v-if="conProblema(x)"
              type="button"
              class="btn btn-accion"
              :disabled="trabajando"
              @click="siguePorElMismo(x)"
            >
              <PlayCircle :size="14" /> Sigue el mismo chofer
            </button>
            <button
              v-if="elegible(x)"
              type="button"
              class="btn btn-secondary"
              :disabled="trabajando"
              @click="cambiarChofer([x])"
            >
              <ArrowRightLeft :size="14" /> Cambiar chofer
            </button>
            <button
              v-if="x.estadoCodigo === 'EN_TRANSITO'"
              type="button"
              class="btn btn-secondary"
              title="El chofer avisó por teléfono"
              :disabled="trabajando"
              @click="registrarIncidencia(x)"
            >
              <AlertTriangle :size="14" /> Registrar problema
            </button>
            <button
              v-if="
                x.estadoCodigo === 'EN_TRANSITO' &&
                haciaTecnologia(x) &&
                auth.can('transportes.confirmar')
              "
              type="button"
              class="btn btn-secondary"
              title="El chofer no puede marcar la entrega"
              :disabled="trabajando"
              @click="recibidoEnSede(x)"
            >
              <Warehouse :size="14" /> Recibir en su nombre
            </button>
            <button
              type="button"
              class="btn btn-ghost"
              @click="router.push(`/envios/${x.envioId}`)"
            >
              <Eye :size="14" /> {{ x.choferEnEspera ? "Ver entrega y QR" : "Ver detalle" }}
            </button>
          </div>
        </article>
      </div>
    </BaseCard>
  </div>
</template>

<style scoped>
/* Aviso de problemas: lleva al filtro "Con problema". Rojo de avisos del sistema. */
.alerta-ruta {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  margin: 0 0 12px;
  padding: 10px 14px;
  border: 1px solid #f3c4c7;
  border-left: 4px solid #cf4c55;
  border-radius: var(--radius);
  background: #fdecea;
  color: #8a1c22;
  font-weight: 600;
  text-align: left;
}
.alerta-ruta .ver {
  margin-left: auto;
  text-decoration: underline;
}
.alerta-ruta:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}
.barra {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px 12px;
  margin-bottom: 10px;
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
.chip.rojo:not(.activo) {
  border-color: #cf4c55;
  color: #b8444c;
}
.chip.ambar:not(.activo) {
  border-color: #9a5b00;
  color: #9a5b00;
}
.chip:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}
.elegir-todos {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  margin-left: auto;
  color: var(--ink);
  font-size: 12px;
  cursor: pointer;
}
.tarjetas {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  align-items: start;
  gap: 10px;
}
/* Mismo estilo que Choferes, Vehículos y Plan del día; el color dice cómo va el envío. */
.tarjeta {
  --tono: var(--nav);
  --tono-suave: #e6eef2;
  display: grid;
  align-content: start;
  gap: 9px;
  padding: 12px;
  border: 1px solid var(--border);
  border-left: 4px solid var(--tono);
  border-radius: var(--radius);
  background: linear-gradient(135deg, var(--tono-suave) 0, #fff 55%);
}
.tarjeta.tono-problema {
  --tono: #cf4c55;
  --tono-suave: #fdecea;
}
.tarjeta.tono-espera {
  --tono: #9a5b00;
  --tono-suave: #fff3dc;
}
.tarjeta.elegida {
  box-shadow: 0 0 0 2px var(--primary);
}
.cabeza {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 0;
}
.cabeza > div {
  display: grid;
  flex: 1;
  min-width: 0;
  overflow-wrap: anywhere;
}
.cabeza small,
.chofer small {
  color: var(--muted);
  font-size: 12px;
}
.icono {
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 40px;
  height: 40px;
  border-radius: 50%;
  background: var(--tono);
  color: #fff;
  box-shadow: 0 0 0 4px var(--tono-suave);
}
.numero {
  font-size: 16px;
  color: var(--ink);
}
.elegir {
  flex: none;
  align-self: flex-start;
  width: 18px;
  height: 18px;
  cursor: pointer;
}
.trayecto {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 6px;
  margin: 0;
  color: var(--ink);
  font-size: 13px;
  font-weight: 600;
  overflow-wrap: anywhere;
}
.trayecto svg {
  flex: none;
  color: var(--tono);
}
.dato {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 6px 10px;
  padding-top: 8px;
  border-top: 1px solid color-mix(in srgb, var(--tono) 18%, #fff);
}
/* El estado y, si pasó el tiempo objetivo de la etapa, "Atrasado · 2 d" a su lado. */
.estado {
  display: inline-flex;
  flex-wrap: wrap;
  justify-content: flex-end;
  gap: 4px;
}
.chofer {
  display: grid;
  min-width: 0;
  color: var(--ink);
  font-size: 13px;
  overflow-wrap: anywhere;
}
.espera {
  margin: 0;
  color: #9a5b00;
  font-size: 12px;
  font-weight: 600;
}
.problema {
  display: flex;
  gap: 8px;
  padding: 8px 10px;
  border-radius: var(--radius-sm);
  background: #fff;
  border: 1px solid color-mix(in srgb, var(--tono) 30%, #fff);
  color: var(--ink);
  font-size: 12px;
}
.problema > svg {
  flex: none;
  margin-top: 1px;
  color: #b8444c;
}
.problema > div {
  display: grid;
  gap: 1px;
  min-width: 0;
  overflow-wrap: anywhere;
}
.problema small {
  color: var(--muted);
}
.problema p {
  margin: 2px 0 0;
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
@media (max-width: 1279px) {
  .tarjetas {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
@media (max-width: 767px) {
  .tarjetas {
    grid-template-columns: minmax(0, 1fr);
  }
  .elegir {
    width: 22px;
    height: 22px;
  }
}
</style>
