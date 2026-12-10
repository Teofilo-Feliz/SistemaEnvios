<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { ArrowLeft, Ban, MapPinned, RefreshCw, Ticket, Undo2 } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import LoadingSpinner from "@/components/common/LoadingSpinner.vue";
import Pagination from "@/components/common/Pagination.vue";
import EquipoInfoCard from "@/components/equipos/EquipoInfoCard.vue";
import AsignarEquiposModal from "@/components/equipos/AsignarEquiposModal.vue";
import RetirarEquipoModal from "@/components/equipos/RetirarEquipoModal.vue";
import { equipoService } from "@/services/equipoService";
import { catalogoService } from "@/services/catalogoService";
import { aPagina, filas } from "@/services/paginacion";
import { useAuthStore } from "@/stores/authStore";
import { useUiStore } from "@/stores/uiStore";
import { dondeEstaEquipo } from "@/utils/dondeEstaEquipo";
import { equipoEnTecnologia } from "@/utils/equipoEnTecnologia";
import { esCargaInicial, etiquetaAccion, tonoAccion } from "@/utils/accionInventario";
import ViajeEquipoModal from "@/components/equipos/ViajeEquipoModal.vue";

const route = useRoute();
const router = useRouter();
const auth = useAuthStore();
const ui = useUiStore();

const loading = ref(true);
const error = ref("");
const equipo = ref(null);
const locations = ref([]);
const types = ref([]);
const equipoId = Number(route.params.id);

// El historial se pagina aparte de la ficha: un equipo con años de vida acumula viajes, y
// cambiar de página no debería recargar los datos del equipo.
const viajes = ref([]);
const viajesPage = ref(1);
const viajesPageSize = 10;
const viajesTotal = ref(0);
const viajesLoading = ref(true);
// El envío del historial cuya ventana está abierta (null = cerrada).
const viajeAbierto = ref(null);

const tipoNombre = computed(
  () =>
    types.value.find((x) => x.tipoEquipoId === equipo.value?.tipoEquipoId)?.nombre ||
    "Detalle del equipo",
);
const titulo = computed(() =>
  equipo.value ? `${equipo.value.marca} ${equipo.value.modelo}` : "Equipo",
);

const fecha = (valor) =>
  valor
    ? new Date(valor).toLocaleDateString("es-DO", {
        day: "2-digit",
        month: "short",
        year: "numeric",
      })
    : "—";

async function load() {
  // Al recargar tras una acción la ficha no se vacía: solo se muestra el spinner la primera vez.
  if (!equipo.value) loading.value = true;
  error.value = "";
  try {
    const [{ data: item }, ubicaciones, tipos] = await Promise.all([
      equipoService.get(equipoId),
      catalogoService.allLocations(),
      catalogoService.allTypes(),
    ]);
    equipo.value = item;
    locations.value = ubicaciones;
    types.value = tipos;
  } catch (exception) {
    error.value = exception.userMessage || "No fue posible cargar el equipo.";
    ui.notify(error.value, "error");
  } finally {
    loading.value = false;
  }
}

async function loadViajes() {
  viajesLoading.value = true;
  try {
    const pagina = await equipoService.history(equipoId, {
      page: viajesPage.value,
      pageSize: viajesPageSize,
    });
    viajes.value = filas(pagina);
    viajesTotal.value = aPagina(pagina).totalItems;
  } catch (exception) {
    // El historial no debe tumbar la ficha: si falla, la información del equipo sigue visible.
    viajes.value = [];
    ui.notify(exception.userMessage || "No fue posible cargar el historial de viajes.", "error");
  } finally {
    viajesLoading.value = false;
  }
}

// ── Inventario: filial asignada, estado y GLPI ──────────────────────────────────────────────
// La API manda los enums como texto (JsonStringEnumConverter); se acepta también el número.
const dadoDeBaja = computed(
  () => equipo.value?.estadoInventario === 2 || equipo.value?.estadoInventario === "DadoDeBaja",
);
const sinValidarGlpi = computed(() => equipo.value?.validadoEnGlpi === false);
const puedeGestionar = computed(() => auth.can("equipos.gestionar"));
// Un equipo descartado ya no se mueve en el inventario: no se ofrecen acciones.
const conAcciones = computed(
  () => puedeGestionar.value && Boolean(equipo.value) && !error.value && !dadoDeBaja.value,
);
// Asignar, quitar de la filial y descartar solo se hacen con el equipo quieto en Tecnología:
// la misma regla que la lista (helper compartido). Fuera de ahí los botones se ven pero quedan
// deshabilitados, y el tooltip dice dónde está el equipo.
const enTecnologia = computed(() => equipoEnTecnologia(equipo.value, locations.value));
const motivoSinAcciones = computed(() => {
  if (enTecnologia.value || !equipo.value) return "";
  const { texto } = dondeEstaEquipo(equipo.value, locations.value);
  return `Solo se puede con el equipo en Tecnología. Dónde está ahora: ${texto}.`;
});
const asignadoAFilial = computed(() => equipo.value?.ubicacionAsignadaId != null);

// ── Historial de asignaciones (paginado aparte, como los viajes) ────────────────────────────
const asignaciones = ref([]);
const asignacionesPage = ref(1);
const asignacionesPageSize = 10;
const asignacionesTotal = ref(0);
const asignacionesLoading = ref(true);

async function loadAsignaciones() {
  asignacionesLoading.value = true;
  try {
    const pagina = await equipoService.asignaciones(equipoId, {
      page: asignacionesPage.value,
      pageSize: asignacionesPageSize,
    });
    asignaciones.value = filas(pagina);
    asignacionesTotal.value = aPagina(pagina).totalItems;
  } catch (exception) {
    asignaciones.value = [];
    ui.notify(
      exception.userMessage || "No fue posible cargar el historial de asignaciones.",
      "error",
    );
  } finally {
    asignacionesLoading.value = false;
  }
}

function recargarTodo() {
  load();
  loadViajes();
  loadAsignaciones();
}

// ── Asignar a filial (mismo modal que la lista, con este equipo) ───────────────────────────
const asignarAbierto = ref(false);
const equiposParaAsignar = computed(() => (equipo.value ? [equipo.value] : []));

function onAsignado() {
  // El modal sigue abierto mostrando el envío creado; la ficha ya se pone al día por detrás.
  recargarTodo();
}

// ── Quitar de la filial / Descartar (diálogo compartido con "Descarte de equipos") ───
const accion = ref(null); // "quitar" | "baja" | null

function abrirAccion(tipo) {
  accion.value = tipo;
}

onMounted(recargarTodo);
watch(viajesPage, loadViajes);
watch(asignacionesPage, loadAsignaciones);
</script>

<template>
  <div>
    <PageHeader :title="titulo" :subtitle="tipoNombre">
      <button class="btn btn-ghost" type="button" @click="router.push('/equipos')">
        <ArrowLeft :size="15" /> Volver a equipos
      </button>
      <button class="btn btn-ghost" type="button" :disabled="loading" @click="recargarTodo">
        <RefreshCw :size="15" /> Actualizar
      </button>
      <template v-if="conAcciones">
        <button
          class="btn btn-secondary"
          type="button"
          :disabled="!enTecnologia"
          :title="motivoSinAcciones || undefined"
          @click="abrirAccion('baja')"
        >
          <Ban :size="15" /> Descartar
        </button>
        <button
          v-if="asignadoAFilial"
          class="btn btn-secondary"
          type="button"
          :disabled="!enTecnologia"
          :title="motivoSinAcciones || undefined"
          @click="abrirAccion('quitar')"
        >
          <Undo2 :size="15" /> Quitar de la filial
        </button>
        <button
          class="btn btn-primary"
          type="button"
          :disabled="!enTecnologia"
          :title="motivoSinAcciones || undefined"
          @click="asignarAbierto = true"
        >
          <MapPinned :size="15" /> Asignar a filial
        </button>
      </template>
    </PageHeader>

    <BaseCard v-if="error" class="error-banner">{{ error }}</BaseCard>
    <LoadingSpinner v-else-if="loading" />

    <template v-else-if="equipo">
      <BaseCard title="Información del equipo">
        <dl class="inventario">
          <div>
            <dt>Filial asignada</dt>
            <dd :class="{ ausente: !equipo.ubicacionAsignadaNombre }">
              {{ equipo.ubicacionAsignadaNombre || "Sin asignar (de Tecnología)" }}
            </dd>
          </div>
          <div>
            <dt>Estado</dt>
            <dd class="inventario-estado">
              <span class="status-badge" :class="dadoDeBaja ? 'tone-neutral' : 'tone-success'">{{
                dadoDeBaja ? "Descartado" : "Activo"
              }}</span>
              <span
                v-if="sinValidarGlpi"
                class="status-badge tone-warning"
                title="El equipo no se ha validado contra el inventario de GLPI"
                >Sin validar en GLPI</span
              >
            </dd>
          </div>
        </dl>
        <EquipoInfoCard :equipo="equipo" :types="types" :locations="locations" />
      </BaseCard>

      <BaseCard title="Historial de asignaciones">
        <LoadingSpinner v-if="asignacionesLoading" />
        <div v-else-if="!asignaciones.length" class="empty-state">
          Este equipo no tiene movimientos de inventario.
        </div>
        <ol v-else class="viajes">
          <li v-for="(a, i) in asignaciones" :key="`${a.fecha}-${i}`">
            <div class="viaje-linea">
              <span class="status-badge" :class="tonoAccion(a.accion)">{{
                etiquetaAccion(a.accion)
              }}</span>
              <span class="viaje-fecha">{{ fecha(a.fecha) }}</span>
            </div>
            <!-- La carga inicial no es un movimiento: dice dónde estaba el equipo al empezar el historial. -->
            <p v-if="esCargaInicial(a.accion)" class="viaje-ruta">
              Asignado a {{ a.nueva || "ninguna filial" }} cuando empezó este historial.
            </p>
            <div v-else-if="a.anterior || a.nueva" class="viaje-ruta">
              {{ a.anterior || "—" }} <span aria-hidden="true">→</span> {{ a.nueva || "—" }}
            </div>
            <div v-if="a.numeroEnvio || a.usuario" class="viaje-pie asignacion-pie">
              <span v-if="a.numeroEnvio">Envío {{ a.numeroEnvio }}</span>
              <span v-if="a.usuario">Por {{ a.usuario }}</span>
            </div>
            <p v-if="a.motivo && !esCargaInicial(a.accion)" class="viaje-nota">{{ a.motivo }}</p>
          </li>
        </ol>
        <Pagination
          v-if="asignacionesTotal > asignacionesPageSize"
          :page="asignacionesPage"
          :total="asignacionesTotal"
          :page-size="asignacionesPageSize"
          @update:page="asignacionesPage = $event"
        />
      </BaseCard>

      <BaseCard title="Historial de viajes">
        <LoadingSpinner v-if="viajesLoading" />
        <div v-else-if="!viajes.length" class="empty-state">Este equipo todavía no ha viajado.</div>
        <ol v-else class="viajes">
          <li v-for="viaje in viajes" :key="viaje.envioId">
            <div class="viaje-linea">
              <button
                type="button"
                class="viaje-envio"
                :aria-label="`Ver cómo viajó el equipo en el envío ${viaje.numeroEnvio}`"
                @click="viajeAbierto = viaje.envioId"
              >
                {{ viaje.numeroEnvio }}
              </button>
              <span class="viaje-fecha">{{ fecha(viaje.fecha) }}</span>
            </div>
            <div class="viaje-ruta">
              {{ viaje.origen }} <span aria-hidden="true">→</span> {{ viaje.destino }}
            </div>
            <div class="viaje-pie">
              <span class="viaje-estado">{{ viaje.estadoNombre }}</span>
              <!-- Los dos viajes de un mismo caso muestran el mismo ticket. Sin decir cuál lo
                   abrió, el número repetido parece un error en vez de una continuación. -->
              <span class="viaje-ticket" :class="{ heredado: !viaje.esAperturaDeCaso }">
                <Ticket :size="12" /> {{ viaje.numeroTicket }}
                <em>{{ viaje.esAperturaDeCaso ? "abre el caso" : "hereda el ticket" }}</em>
              </span>
            </div>
            <p v-if="viaje.observaciones" class="viaje-nota">{{ viaje.observaciones }}</p>
          </li>
        </ol>
        <Pagination
          v-if="viajesTotal > viajesPageSize"
          :page="viajesPage"
          :total="viajesTotal"
          :page-size="viajesPageSize"
          @update:page="viajesPage = $event"
        />
      </BaseCard>
    </template>

    <!-- Fuera del bloque condicional: recargar la ficha no debe desmontar los modales. -->
    <AsignarEquiposModal
      v-if="puedeGestionar"
      :open="asignarAbierto"
      :equipos="equiposParaAsignar"
      @close="asignarAbierto = false"
      @quitar="asignarAbierto = false"
      @asignado="onAsignado"
    />

    <ViajeEquipoModal
      :open="viajeAbierto !== null"
      :equipo-id="equipoId"
      :envio-id="viajeAbierto"
      :donde-esta="equipo ? dondeEstaEquipo(equipo, locations) : null"
      :descartado="dadoDeBaja"
      @close="viajeAbierto = null"
    />

    <RetirarEquipoModal
      v-if="puedeGestionar"
      :open="Boolean(accion)"
      :equipo="equipo"
      :accion="accion"
      @close="accion = null"
      @hecho="recargarTodo"
    />
  </div>
</template>

<style scoped>
.inventario {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(200px, 100%), 1fr));
  gap: 14px 18px;
  margin: 0 0 18px;
}
.inventario dd,
.viaje-ruta,
.viaje-nota {
  overflow-wrap: anywhere;
}
@media (max-width: 480px) {
  .viaje-linea {
    flex-wrap: wrap;
  }
}
.inventario dt {
  font-size: 12px;
  font-weight: 700;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: var(--muted, #5f6e78);
}
.inventario dd {
  margin: 3px 0 0;
  font-size: 14px;
  font-weight: 600;
}
.inventario dd.ausente {
  color: var(--muted, #5f6e78);
  font-weight: 400;
  font-style: italic;
}
.inventario-estado {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}
.asignacion-pie {
  font-size: 12.5px;
  color: var(--muted, #5f6e78);
}
.viajes {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 10px;
}
.viajes li {
  border: 1px solid var(--border, #e1e6ee);
  border-radius: 8px;
  padding: 11px 13px;
}
.viaje-linea {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 10px;
}
.viaje-envio {
  border: 0;
  background: none;
  padding: 0;
  font: inherit;
  font-weight: 700;
  color: inherit;
  cursor: pointer;
}
.viaje-envio:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
  border-radius: 3px;
}
.viaje-envio:hover {
  text-decoration: underline;
}
.viaje-fecha {
  font-size: 13px;
  opacity: 0.7;
  white-space: nowrap;
}
.viaje-ruta {
  margin: 3px 0 0;
  font-size: 14px;
}
.viaje-pie {
  margin-top: 7px;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}
.viaje-estado,
.viaje-ticket {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  border-radius: 999px;
  padding: 2px 9px;
  font-size: 12px;
  font-weight: 600;
}
.viaje-estado {
  background: #eef2f8;
  color: #33415c;
}
/* El que abre el caso se distingue del que lo continúa. */
.viaje-ticket {
  background: #e7f2ea;
  color: #1f6b3f;
}
.viaje-ticket.heredado {
  background: #f2eee7;
  color: #7a5c1e;
}
.viaje-ticket em {
  font-style: normal;
  font-weight: 500;
  opacity: 0.85;
}
.viaje-nota {
  margin: 7px 0 0;
  font-size: 13px;
  opacity: 0.8;
}
</style>
