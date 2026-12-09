<script setup>
import { computed, onMounted, ref } from "vue";
import {
  ClipboardCheck,
  PackageCheck,
  Send,
  Truck,
  UserRound,
  Warehouse,
  RefreshCw,
} from "lucide-vue-next";
import { useRouter } from "vue-router";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import AlertasCustodia from "@/components/custodia/AlertasCustodia.vue";
import { envioService } from "@/services/envioService";
import { dashboardService } from "@/services/dashboardService";
import { filas } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import "@/assets/styles/transport-dashboard.css";
import TransportationStageCard from "@/components/transportation/TransportationStageCard.vue";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { ESTRATEGIA_PRIVADA } from "@/utils/transport";

const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
const loading = ref(true);
// Los totales los cuenta la base y llegan ya sumados: la pantalla no recibe envíos para
// contarlos por su cuenta, que era lo que obligaba a descargar la tabla completa.
const totales = ref({ porEtapa: [], porTipoTransporte: [], totalEnEtapas: 0 });
const shipments = ref([]);

const HACIA_TECNOLOGIA = 1;
const deLaEtapa = (codigo, direccion) =>
  totales.value.porEtapa.filter(
    (x) => x.codigo === codigo && (direccion === undefined || x.direccion === direccion),
  );
function contar(codigo, direccion, campo = "total") {
  return deLaEtapa(codigo, direccion).reduce((total, x) => total + (x[campo] || 0), 0);
}
// Cada etapa con su total y cuántos pasaron el tiempo de Atención y de Atrasado (Configuración >
// Tiempos por etapa; 0 si la etapa no tiene tiempos). Se cuentan sobre los mismos envíos del total.
function etapa(codigo, direccion, datos) {
  return {
    code: codigo,
    direccion,
    value: contar(codigo, direccion),
    atencion: contar(codigo, direccion, "atencion"),
    atrasados: contar(codigo, direccion, "atrasados"),
    ...datos,
  };
}

// Solo etapas que Transportación custodia. RECIBIDO_FILIAL quedó fuera a propósito: ese
// estado ya no está en su alcance, así que la tarjeta marcaba cero siempre.
const flujoDesdeFilial = computed(() => [
  // Lo que la filial entregó al chofer y él todavía no confirma ("Recepción del chofer").
  etapa("ENTREGADO_CHOFER", HACIA_TECNOLOGIA, {
    title: "Entregados al chofer, sin confirmar",
    icon: PackageCheck,
    to: "/transportacion/recepcion-chofer",
    permiso: "transportes.confirmar",
  }),
  etapa("EN_TRANSITO", HACIA_TECNOLOGIA, {
    title: "En tránsito a Tecnología",
    icon: Truck,
    to: "/transportacion/en-ruta",
    permiso: "transportes.gestionar",
  }),
  // El chofer dice que lo dejó en la sede; sigue a su cargo hasta que Transportación lo
  // confirme. Lleva a la bandeja donde se confirma.
  etapa("PENDIENTE_RECEPCION_TRANSPORTACION", undefined, {
    title: "Entregados por el chofer, por confirmar",
    icon: ClipboardCheck,
    to: "/transportacion/recepcion-chofer",
    permiso: "transportes.confirmar",
  }),
  etapa("RECIBIDO_TRANSPORTACION", undefined, {
    title: "En punto logístico",
    icon: Warehouse,
  }),
]);

const flujoDesdeTecnologia = computed(() => [
  // Es la bandeja de trabajo de Transportación: lo que está parado esperando un chofer.
  etapa("EN_TRANSPORTACION", undefined, {
    title: "Esperan asignación de chofer",
    icon: UserRound,
    to: "/transportacion/nuevo",
    permiso: "transportes.gestionar",
  }),
  etapa("EN_TRANSITO", 2, {
    title: "En tránsito a la filial",
    icon: Send,
    to: "/transportacion/en-ruta",
    permiso: "transportes.gestionar",
  }),
]);

// El listado llega ordenado por fecha de creación descendente: los primeros son los recientes.
const recientes = computed(() =>
  shipments.value.map((x) => ({
    number: x.numeroEnvio,
    status: x.estadoCodigo,
    transport: x.nombreTipoTransporte || "Sin transporte",
  })),
);

// Envíos detenidos esperando una acción de Transportación. Sin fechas en el listado no se
// puede medir demora real, así que se nombra por lo que es: pendientes, no "críticos".
const pendientes = computed(() =>
  ["ENTREGADO_CHOFER", "PENDIENTE_RECEPCION_TRANSPORTACION", "EN_TRANSPORTACION"].reduce(
    (total, codigo) => total + contar(codigo),
    0,
  ),
);

const porTipoTransporte = computed(() =>
  totales.value.porTipoTransporte.map((x) => [x.label, x.total]),
);

const ETAPAS_TRANSPORTACION = [
  "ENTREGADO_CHOFER",
  "EN_TRANSITO",
  // El chofer lo dejó en la sede y falta que Transportación lo confirme.
  "PENDIENTE_RECEPCION_TRANSPORTACION",
  "RECIBIDO_TRANSPORTACION",
  "INCIDENCIA_TRANSPORTACION",
  "DESPACHADO_TECNOLOGIA",
  "EN_TRANSPORTACION",
];
async function load() {
  loading.value = true;
  try {
    // Un agregado para los totales y una página de cinco para la lista de recientes.
    const [resumen, recientesPagina] = await Promise.all([
      dashboardService.transportacion(),
      // El privado no pasa por Transportación: se excluye en el servidor para que los totales y
      // el conteo por etapa sean los suyos de verdad, también para quien no tiene alcance acotado.
      envioService.paged({
        pageSize: 5,
        estadoCodigos: ETAPAS_TRANSPORTACION,
        excluirEstrategiaTransporte: ESTRATEGIA_PRIVADA,
      }),
    ]);
    totales.value = resumen.data || { porEtapa: [], porTipoTransporte: [], totalEnEtapas: 0 };
    shipments.value = filas(recientesPagina);
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible cargar el dashboard.", "error");
  } finally {
    loading.value = false;
  }
}

// El contador de atrasados abre la lista de Envíos con la etapa (y su sentido, si la tarjeta es de
// uno solo) y "Solo atrasados" marcado.
function verAtrasados(stage) {
  const query = { estado: stage.code, soloAtrasados: "1" };
  if (stage.direccion !== undefined) query.direccion = String(stage.direccion);
  router.push({ path: "/envios", query });
}

// Cada etapa abre la pantalla donde se trabaja. Si no hay una (En punto logístico) o el usuario
// no tiene el permiso de esa pantalla, abre la lista de Envíos filtrada por la etapa.
function open(stage) {
  if (stage.to && (!stage.permiso || auth.can(stage.permiso))) return router.push(stage.to);
  router.push({ path: "/envios", query: { estado: stage.code } });
}

onMounted(load);
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(load);
</script>

<template>
  <div class="dashboard-page transport-dashboard">
    <PageHeader title="Dashboard de Transportación" subtitle="Operación organizada por etapas">
      <button class="btn btn-ghost" :disabled="loading" @click="load">
        <RefreshCw :size="15" /> Sincronizar datos
      </button>
    </PageHeader>

    <AlertasCustodia />

    <BaseCard title="Filial → Tecnología" :padded="false">
      <div class="transport-stage-grid">
        <TransportationStageCard
          v-for="stage in flujoDesdeFilial"
          :key="`f-${stage.code}`"
          :title="stage.title"
          :count="stage.value"
          :icon="stage.icon"
          :active="stage.value > 0"
          :atencion="stage.atencion"
          :atrasados="stage.atrasados"
          @view="open(stage)"
          @ver-atrasados="verAtrasados(stage)"
        />
      </div>
    </BaseCard>

    <BaseCard title="Tecnología → Filial" :padded="false">
      <div class="transport-stage-grid">
        <TransportationStageCard
          v-for="stage in flujoDesdeTecnologia"
          :key="`t-${stage.code}`"
          :title="stage.title"
          :count="stage.value"
          :icon="stage.icon"
          :active="stage.value > 0"
          :atencion="stage.atencion"
          :atrasados="stage.atrasados"
          @view="open(stage)"
          @ver-atrasados="verAtrasados(stage)"
        />
      </div>
    </BaseCard>

    <div class="transport-mini-grid">
      <div class="transport-mini-card">
        <h4>Envíos recientes</h4>
        <div v-for="item in recientes" :key="item.number" class="mini-row">
          <span>{{ item.number }}</span
          ><small>{{ item.status }}</small>
        </div>
        <p v-if="!recientes.length">Sin envíos registrados.</p>
      </div>

      <div class="transport-mini-card">
        <h4>Por tipo de transporte</h4>
        <div v-for="[nombre, total] in porTipoTransporte" :key="nombre" class="mini-row">
          <span>{{ nombre }}</span
          ><small>{{ total }}</small>
        </div>
        <p v-if="!porTipoTransporte.length">Sin envíos registrados.</p>
      </div>

      <div class="transport-mini-card">
        <h4>Pendientes de acción</h4>
        <div v-if="pendientes" class="pending-alert">
          {{ pendientes }} envío{{ pendientes === 1 ? "" : "s" }} esperando a Transportación
        </div>
        <p v-else>Nada pendiente por ahora.</p>
        <div class="transport-open-links">
          <RouterLink
            v-if="auth.can('transportes.confirmar')"
            class="transport-open-button"
            to="/transportacion/recepcion-chofer"
          >
            Recepción del chofer
          </RouterLink>
          <RouterLink
            v-if="auth.can('transportes.gestionar')"
            class="transport-open-button"
            to="/transportacion/nuevo"
          >
            Asignar chofer
          </RouterLink>
        </div>
      </div>
    </div>
  </div>
</template>
