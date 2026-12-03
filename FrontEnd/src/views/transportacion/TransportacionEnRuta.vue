<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { useRouter } from "vue-router";
import Swal from "sweetalert2";
import {
  AlertTriangle,
  ArrowRightLeft,
  Eye,
  PlayCircle,
  RefreshCw,
  Warehouse,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import StatusBadge from "@/components/common/StatusBadge.vue";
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

const BOTONES_SWAL = {
  showCancelButton: true,
  cancelButtonText: "Cancelar",
  reverseButtons: true,
  confirmButtonColor: "#3d5f70",
  cancelButtonColor: "#6b7c87",
  focusConfirm: false,
};

// En un cambio en curso el envío ya está en manos de Transportación esperando al chofer nuevo:
// no se vuelve a elegir hasta que confirme o lo rechace.
const elegible = (x) => !x.choferEnEspera;
const seleccion = computed(() => envios.value.filter((x) => elegidos.has(x.envioId)));
const todosElegidos = computed(
  () =>
    envios.value.some(elegible) &&
    envios.value.filter(elegible).every((x) => elegidos.has(x.envioId)),
);
const conIncidencia = computed(
  () => envios.value.filter((x) => x.estadoCodigo === "INCIDENCIA_TRANSPORTACION").length,
);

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
// El error se avisa una vez, no cada 30 s mientras dure la caída.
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
  if (todosElegidos.value) elegidos.clear();
  else envios.value.filter(elegible).forEach((x) => elegidos.add(x.envioId));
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
useConsultaPeriodica(cargar, 30000);
</script>

<template>
  <div>
    <PageHeader
      title="Envíos en ruta"
      subtitle="Lo que va en camino con un chofer: problemas reportados y cambios de chofer"
    >
      <button
        class="btn btn-primary"
        :disabled="trabajando || !seleccion.length"
        @click="cambiarChofer(seleccion)"
      >
        <ArrowRightLeft :size="15" /> Cambiar chofer ({{ seleccion.length }})
      </button>
      <button class="btn btn-ghost" :disabled="cargando" @click="cargar">
        <RefreshCw :size="15" /> Actualizar
      </button>
    </PageHeader>

    <p v-if="conIncidencia" class="alerta-ruta">
      <AlertTriangle :size="16" /> {{ conIncidencia }} envío(s) con un problema en el camino esperan
      tu decisión.
    </p>

    <BaseCard :padded="false">
      <div v-if="cargando" class="page-loading">Cargando envíos en ruta…</div>
      <EmptyState v-else-if="!envios.length" />
      <div v-else class="table-responsive">
        <table class="data-table">
          <thead>
            <tr>
              <th>
                <input
                  type="checkbox"
                  aria-label="Elegir todos"
                  :checked="todosElegidos"
                  @change="alternarTodos"
                />
              </th>
              <th>Envío</th>
              <th>Ruta</th>
              <th>Chofer</th>
              <th>Estado</th>
              <th>Último problema</th>
              <th class="actions-cell">Acciones</th>
            </tr>
          </thead>
          <tbody>
            <tr
              v-for="x in envios"
              :key="x.envioId"
              :class="{ 'fila-incidencia': x.estadoCodigo === 'INCIDENCIA_TRANSPORTACION' }"
            >
              <td data-label="Elegir">
                <input
                  v-if="elegible(x)"
                  type="checkbox"
                  :aria-label="`Elegir ${x.numeroEnvio}`"
                  :checked="elegidos.has(x.envioId)"
                  @change="alternar(x.envioId)"
                />
              </td>
              <td data-label="Envío">
                <span class="cell-strong">{{ x.numeroEnvio }}</span>
                <small class="sub">{{ direccion(x) }}</small>
              </td>
              <td data-label="Ruta">{{ x.origen }} → {{ x.destino }}</td>
              <td data-label="Chofer">
                {{ x.choferActual }}
                <small class="sub">desde {{ fecha(x.desde) }}</small>
              </td>
              <td data-label="Estado">
                <StatusBadge :status="x.estadoCodigo" />
                <small v-if="x.choferEnEspera" class="sub espera"
                  >Esperando a {{ x.choferEnEspera }}</small
                >
              </td>
              <td data-label="Último problema">
                <template v-if="x.ultimaIncidencia">
                  <strong>{{ nombreTipoIncidencia(x.tipoUltimaIncidencia) }}</strong>
                  <small class="sub">{{ fecha(x.fechaUltimaIncidencia) }}</small>
                  <small class="sub texto">{{ x.ultimaIncidencia }}</small>
                </template>
                <span v-else>—</span>
              </td>
              <td class="actions-cell" data-label="Acciones">
                <button
                  v-if="x.estadoCodigo === 'INCIDENCIA_TRANSPORTACION'"
                  class="table-action table-action-confirm"
                  title="Sigue el mismo chofer"
                  :disabled="trabajando"
                  @click="siguePorElMismo(x)"
                >
                  <PlayCircle :size="16" /></button
                ><button
                  v-if="elegible(x)"
                  class="table-action"
                  title="Cambiar chofer"
                  :disabled="trabajando"
                  @click="cambiarChofer([x])"
                >
                  <ArrowRightLeft :size="16" /></button
                ><button
                  v-if="x.estadoCodigo === 'EN_TRANSITO'"
                  class="table-action"
                  title="Registrar un problema (el chofer avisó por teléfono)"
                  :disabled="trabajando"
                  @click="registrarIncidencia(x)"
                >
                  <AlertTriangle :size="16" /></button
                ><button
                  v-if="
                    x.estadoCodigo === 'EN_TRANSITO' &&
                    direccion(x) === 'Hacia Tecnología' &&
                    auth.can('transportes.confirmar')
                  "
                  class="table-action"
                  title="Recibir en nombre del chofer (no puede marcar la entrega)"
                  :aria-label="`Recibir ${x.numeroEnvio} en nombre del chofer`"
                  :disabled="trabajando"
                  @click="recibidoEnSede(x)"
                >
                  <Warehouse :size="16" /></button
                ><button
                  class="table-action"
                  :title="x.choferEnEspera ? 'Ver la entrega y su QR' : 'Ver detalle'"
                  @click="router.push(`/envios/${x.envioId}`)"
                >
                  <Eye :size="16" />
                </button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </BaseCard>
  </div>
</template>

<style scoped>
.sub {
  display: block;
  color: #5b6779;
}
.sub.texto {
  max-width: 280px;
  white-space: normal;
}
.sub.espera {
  color: #9a5b00;
  font-weight: 600;
}
.fila-incidencia {
  background: #fff6f6;
}
.alerta-ruta {
  display: flex;
  align-items: center;
  gap: 8px;
  margin: 0 0 12px;
  padding: 10px 14px;
  border-radius: 8px;
  background: #fdecec;
  color: #8a1c22;
  font-weight: 600;
}
/* Teléfono (la tabla se vuelve tarjetas en main.css): cada celda pone la etiqueta a la izquierda
   y su contenido a la derecha; los subtítulos van en su propia línea en vez de apretarse al lado
   del valor, y la casilla de elegir es más fácil de tocar. */
@media (max-width: 720px) {
  .data-table td {
    flex-wrap: wrap;
    justify-content: flex-end;
    column-gap: 6px;
    overflow-wrap: anywhere;
  }
  .data-table td::before {
    margin-right: auto;
  }
  .sub {
    flex-basis: 100%;
    text-align: right;
  }
  .sub.texto {
    max-width: none;
  }
  .data-table input[type="checkbox"] {
    width: 22px;
    height: 22px;
  }
}
</style>
