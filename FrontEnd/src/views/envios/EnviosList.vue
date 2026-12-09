<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { Plus, RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import Pagination from "@/components/common/Pagination.vue";
import AdvancedFilter from "@/components/filters/AdvancedFilter.vue";
import { filterFields } from "@/config/filterFields";
import { envioService } from "@/services/envioService";
import { aPagina, filas } from "@/services/paginacion";
import { catalogoService } from "@/services/catalogoService";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { useEstadosStore } from "@/stores/estadosStore";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import {
  estadosParaFiltro,
  ubicacionesParaFiltro,
  useFiltroAvanzado,
  volverAPrimeraPagina,
} from "@/composables/useFiltroAvanzado";

const router = useRouter();
const route = useRoute();
const ui = useUiStore();
const auth = useAuthStore();
const estadosStore = useEstadosStore();
const loading = ref(true);
const error = ref("");
const page = ref(1);
const rows = ref([]);
const totalItems = ref(0);
const locations = ref([]);

// Solo el perfil global elige filial. A los demás el backend ya les acotó la consulta, así que
// mostrarles el selector sugeriría un control que no tienen.
const filialSeleccionada = ref("");
const filiales = computed(() => locations.value.filter((x) => x.tipo === 1 || x.tipo === "Filial"));
const alcanceTexto = computed(() => {
  if (auth.mandaEnTodo) {
    const filial = filiales.value.find(
      (x) => String(x.ubicacionId) === String(filialSeleccionada.value),
    );
    return filial ? `Envíos de ${filial.nombre}` : "Todas las filiales";
  }
  return auth.filialNombre
    ? `Envíos de ${auth.filialNombre}`
    : "Consulta y gestiona el ciclo de vida de los envíos";
});
const states = ref([]);
const transportTypes = ref([]);
// Acceso directo desde los tableros (?estado=RECIBIDO_TRANSPORTACION): abre la lista ya filtrada
// por esa etapa. Varias separadas por coma (?estado=A,B) se unen con "O". ?direccion=1|2 acota
// además el sentido: EN_TRANSITO es una etapa de ida y otra de vuelta en el tablero.
const etapasDelEnlace = String(route.query.estado || "")
  .split(",")
  .map((x) => x.trim())
  .filter(Boolean);
const direccionDelEnlace = ["1", "2"].includes(String(route.query.direccion))
  ? String(route.query.direccion)
  : "";
// "Solo atrasados": los que pasaron el tiempo de Atrasado de su etapa (Configuración > Tiempos por
// etapa). Lo filtra el servidor, así que el total y el paginador cuentan solo esos. El contador de
// atrasados del tablero abre la lista con ?soloAtrasados=1.
const soloAtrasados = ref(["1", "true"].includes(String(route.query.soloAtrasados)));
// Sin ninguna etapa con tiempo de Atrasado, la casilla no filtraría nada: se esconde. Si llega
// marcada por la dirección se muestra igual, para que se pueda desmarcar.
const hayEtapasConAtrasado = computed(() =>
  estadosStore.estados.some((x) => x.horasAtrasado !== null && x.horasAtrasado !== undefined),
);
const reglasDelEnlace = [
  ...(etapasDelEnlace.length
    ? [
        {
          type: "group",
          logic: "OR",
          rules: etapasDelEnlace.map((value) => ({
            type: "rule",
            logic: "OR",
            field: "estadoCodigo",
            operator: "equals",
            value,
          })),
        },
      ]
    : []),
  ...(direccionDelEnlace
    ? [
        {
          type: "rule",
          logic: "AND",
          field: "direccion",
          operator: "equals",
          value: direccionDelEnlace,
        },
      ]
    : []),
];
const { buscar, limpiar, parametroFiltro } = useFiltroAvanzado({
  page,
  cargar: () => load(),
  inicial: reglasDelEnlace.length ? { logic: "AND", rules: reglasDelEnlace } : null,
});
const columns = [
  { key: "number", label: "Número", sortable: true },
  { key: "origin", label: "Origen", sortable: true },
  { key: "destination", label: "Destino", sortable: true },
  { key: "transport", label: "Transporte", sortable: true },
  { key: "equipment", label: "Equipos" },
  { key: "status", label: "Estado", sortable: true },
  { key: "created", label: "Fecha creación", sortable: true },
  { key: "dispatched", label: "Fecha despacho" },
];
const sources = computed(() => ({
  states: estadosParaFiltro(states.value),
  locations: ubicacionesParaFiltro(locations.value, auth, { incluirTecnologia: true }).map((x) => ({
    value: String(x.ubicacionId),
    label: x.nombre,
  })),
  transportTypes: transportTypes.value.map((x) => ({
    value: String(x.tipoTransporteId),
    label: x.nombre,
  })),
  directions: [
    { value: "1", label: "Filial → Tecnología" },
    { value: "2", label: "Tecnología → Filial" },
  ],
}));
function locationName(id) {
  return locations.value.find((item) => item.ubicacionId === id)?.nombre || `Ubicación #${id}`;
}
function stateCode(id) {
  return states.value.find((item) => item.estadoEnvioId === id)?.codigo || "unknown";
}
function puedeEditar(item) {
  const codigo = stateCode(item.estadoEnvioId);
  if (codigo === "PREPARACION_TECNOLOGIA") return auth.mandaEnTodo;
  return codigo === "EN_FILIAL";
}
function mapRow(item) {
  return {
    id: item.envioId,
    number: item.numeroEnvio,
    origin: locationName(item.ubicacionOrigenId),
    destination: locationName(item.ubicacionDestinoId),
    transport: item.nombreTipoTransporte || "Sin transporte",
    equipment: "—",
    status: stateCode(item.estadoEnvioId),
    // El chofer lo rechazó y volvió a la filial: se marca junto al estado para no confundirlo
    // con un envío recién creado.
    devueltoPorChofer: Boolean(item.devueltoPorChofer),
    // Tiempo en la etapa: "Atención · 5 h" / "Atrasado · 2 d" junto al estado (null = a tiempo).
    semaforo: item.semaforo || null,
    horasEnEtapa: item.horasEnEtapa ?? null,
    created: "—",
    dispatched: "—",
    envioId: item.envioId,
    numeroEnvio: item.numeroEnvio,
    estadoEnvioId: item.estadoEnvioId,
    ubicacionOrigenId: item.ubicacionOrigenId,
    ubicacionDestinoId: item.ubicacionDestinoId,
    direccion: String(item.direccion),
    tipoTransporteId: item.tipoTransporteId == null ? "" : String(item.tipoTransporteId),
    observaciones: item.observaciones || "",
    // Editable mientras no se haya movido, en cualquiera de las dos direcciones.
    // Edita quien lo tiene en la mano: la filial lo suyo en EN_FILIAL, y lo que Tecnología
    // prepara es de Tecnología aunque la filial destino lo vea en su listado.
    canEdit: puedeEditar(item),
  };
}
const filtered = computed(() => rows.value);
async function load() {
  loading.value = true;
  error.value = "";
  try {
    const params = { page: page.value, pageSize: 10, ...parametroFiltro() };
    if (auth.puedeFiltrarPorFilial && filialSeleccionada.value)
      params.ubicacionId = filialSeleccionada.value;
    if (soloAtrasados.value) params.soloAtrasados = true;
    // Los catálogos alimentan selectores, así que se recorren completos; los envíos vienen
    // de a página desde el servidor.
    const [shipments, ubicaciones, estados, tiposTransporte] = await Promise.all([
      envioService.paged(params),
      catalogoService.allLocations(),
      catalogoService.allStates(),
      catalogoService.allTransportTypes(),
    ]);
    locations.value = ubicaciones;
    states.value = estados;
    transportTypes.value = tiposTransporte;
    rows.value = filas(shipments).map(mapRow);
    totalItems.value = aPagina(shipments).totalItems;
  } catch (exception) {
    error.value = exception.userMessage || "No fue posible cargar los envíos.";
    ui.notify(error.value, "error");
  } finally {
    loading.value = false;
  }
}
onMounted(load);
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(load);
watch(page, load);
watch(filialSeleccionada, () => volverAPrimeraPagina(page, load));
// La casilla queda en la dirección (?soloAtrasados=1): sobrevive a recargar y a volver de un envío.
watch(soloAtrasados, (activo) => {
  const query = { ...route.query };
  if (activo) query.soloAtrasados = "1";
  else delete query.soloAtrasados;
  router.replace({ query });
  volverAPrimeraPagina(page, load);
});
// Y al revés: si la dirección cambia sin desmontar la pantalla (otro enlace a /envios), la casilla
// la sigue. Si ya coincide, el watch de arriba no salta y no se consulta dos veces.
watch(
  () => route.query.soloAtrasados,
  (valor) => (soloAtrasados.value = ["1", "true"].includes(String(valor))),
);
</script>
<template>
  <div>
    <PageHeader title="Envíos" :subtitle="alcanceTexto"
      ><label v-if="auth.puedeFiltrarPorFilial" class="filial-scope"
        ><span>Filial</span>
        <select v-model="filialSeleccionada" :disabled="loading">
          <option value="">Todas las filiales</option>
          <option
            v-for="filial in filiales"
            :key="filial.ubicacionId"
            :value="String(filial.ubicacionId)"
          >
            {{ filial.nombre }}
          </option>
        </select></label
      ><label v-if="hayEtapasConAtrasado || soloAtrasados" class="solo-atrasados"
        ><input v-model="soloAtrasados" type="checkbox" :disabled="loading" /><span
          >Solo atrasados</span
        ></label
      ><button class="btn btn-secondary" :disabled="loading" @click="load">
        <RefreshCw :size="16" /> Actualizar</button
      ><RouterLink class="btn btn-accion" to="/envios/nuevo"
        ><Plus :size="17" /> Nuevo envío</RouterLink
      ></PageHeader
    ><AdvancedFilter
      :fields="filterFields"
      :sources="sources"
      :loading="loading"
      @search="buscar"
      @clear="limpiar"
    /><BaseCard v-if="error" class="error-banner">{{ error }}</BaseCard
    ><BaseCard :padded="false"
      ><BaseTable
        :columns="columns"
        :rows="filtered"
        :loading="loading"
        editable
        @view="(row) => router.push(`/envios/${row.id}`)"
        @edit="(row) => router.push(`/envios/${row.id}/editar`)" /><Pagination
        v-if="!loading"
        v-model:page="page"
        :total="totalItems"
        :page-size="10"
    /></BaseCard>
  </div>
</template>

<style scoped>
.filial-scope {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  font-size: 0.82rem;
  color: var(--muted);
}
.filial-scope span {
  text-transform: uppercase;
  letter-spacing: 0.06em;
  font-weight: 600;
}
.filial-scope select {
  padding: 7px 10px;
  border: 1px solid var(--border, #d7dee6);
  border-radius: 6px;
  background: var(--surface, #fff);
  color: inherit;
  font: inherit;
  font-size: 0.86rem;
  min-width: 190px;
}
.filial-scope select:disabled {
  opacity: 0.6;
}
.solo-atrasados {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-size: 0.86rem;
  font-weight: 600;
  color: var(--ink);
  cursor: pointer;
  white-space: nowrap;
}
.solo-atrasados input {
  width: 16px;
  height: 16px;
  cursor: pointer;
}
@media (max-width: 720px) {
  /* El select toma el ancho de la filial más larga: en móvil ocupa la fila y se recorta. */
  .filial-scope {
    flex: 1 1 100%;
    min-width: 0;
  }
  .filial-scope select {
    flex: 1 1 auto;
    min-width: 0;
    max-width: 100%;
  }
}
</style>
