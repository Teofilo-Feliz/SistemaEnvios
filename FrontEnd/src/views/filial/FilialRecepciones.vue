<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRouter } from "vue-router";
import PageHeader from "@/components/common/PageHeader.vue";
import Pagination from "@/components/common/Pagination.vue";
import { aPagina, filas } from "@/services/paginacion";
import BaseCard from "@/components/common/BaseCard.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import { envioService } from "@/services/envioService";
import { catalogoService } from "@/services/catalogoService";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";

const router = useRouter();
const ui = useUiStore();
const auth = useAuthStore();
const loading = ref(true);
const shipments = ref([]);
const states = ref([]);
const page = ref(1);
const pageSize = 10;
const totalItems = ref(0);

const columns = [
  { key: "numeroEnvio", label: "Envío" },
  { key: "descripcion", label: "Descripción" },
  { key: "estadoEnvioNombre", label: "Estado" },
];

const esHaciaFilial = (x) =>
  x.direccion === 2 || String(x.direccion).toLowerCase() === "haciafilial";

// El único estado que está pendiente de recibir. RECIBIDO_FILIAL sigue apareciendo en la lista
// —a la filial le sirve ver lo que acaba de llegar— pero es un estado FINAL: cierra el flujo y
// el caso del equipo. No admite acción, solo consulta.
// Por recibir: lo que el chofer marcó como entregado aquí y, por si no lo marcó, lo que sigue en
// tránsito hacia esta filial. Tener los equipos delante es lo que cuenta.
const POR_RECIBIR = ["EN_TRANSITO", "PENDIENTE_RECEPCION_FILIAL"];
// Lo que viene hacia la filial pero todavía no se puede recibir: está con un chofer que aún no
// confirma, o hubo una incidencia en el camino (avería, cambio de chofer). Antes desaparecía de
// la lista justo cuando más interesaba saber de él. Solo consulta.
const EN_CAMINO = ["ENTREGADO_CHOFER", "RECIBIDO_CHOFER", "INCIDENCIA_TRANSPORTACION"];
const ETIQUETA_EN_CAMINO = { INCIDENCIA_TRANSPORTACION: "En camino (con incidencia)" };
const VISIBLES = [...EN_CAMINO, ...POR_RECIBIR, "RECIBIDO_FILIAL"];

const pending = computed(() => {
  const porId = Object.fromEntries(states.value.map((x) => [x.estadoEnvioId, x]));
  return shipments.value
    .filter((x) => VISIBLES.includes(porId[x.estadoEnvioId]?.codigo) && esHaciaFilial(x))
    .map((x) => {
      const codigo = porId[x.estadoEnvioId]?.codigo;
      return {
        id: x.envioId,
        envioId: x.envioId,
        numeroEnvio: x.numeroEnvio,
        descripcion: x.observaciones || "Sin descripción",
        estadoEnvioCodigo: codigo,
        estadoEnvioNombre: ETIQUETA_EN_CAMINO[codigo] || porId[x.estadoEnvioId]?.nombre || codigo,
        // El botón depende del estado de ESTA fila. Antes era `true` para todas, así que un envío
        // ya recibido —estado final— seguía ofreciendo "completar la recepción": llevaba a la
        // pantalla de recepción y allí el backend respondía "La recepción ya fue completada".
        // La validación estaba bien; lo que sobraba era el botón.
        canConfirm: POR_RECIBIR.includes(codigo),
        confirmTitle: "Verificar equipos y completar recepción",
      };
    });
});

const subtitulo = computed(() =>
  auth.filialNombre
    ? `Equipos que Tecnología envió a ${auth.filialNombre}`
    : "Confirma los equipos enviados por Tecnología",
);

async function load() {
  loading.value = true;
  try {
    const [enviosPagina, estados] = await Promise.all([
      envioService.paged({
        page: page.value,
        pageSize,
        estadoCodigos: VISIBLES,
        // Filtrado en el servidor: hacerlo después de paginar dejaba páginas cortas y un total
        // que contaba también lo que la filial manda a Tecnología (EN_TRANSITO de ida).
        direccion: 2,
      }),
      catalogoService.allStates(),
    ]);
    shipments.value = filas(enviosPagina);
    totalItems.value = aPagina(enviosPagina).totalItems;
    states.value = estados;
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible cargar recepciones.", "error");
  } finally {
    loading.value = false;
  }
}

// La llegada se registra aquí; la verificación equipo por equipo ocurre en la pantalla de
// recepción, la misma que usa Tecnología. Antes esta vista marcaba todo como conforme, así
// que la filial nunca podía reportar un equipo dañado.
// Se entra directo a la pantalla de recepción: la llegada y la recepción son el mismo acto,
// y es ahí donde se marca cada equipo como conforme o con incidencia.
function recibir(row) {
  router.push(`/filial/recepciones/${row.envioId}`);
}

onMounted(load);
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(load);
watch(page, load);
</script>

<template>
  <div>
    <PageHeader title="Recepciones de filial" :subtitle="subtitulo">
      <button class="btn btn-secondary" :disabled="loading" @click="load">Actualizar</button>
    </PageHeader>
    <BaseCard title="Envíos pendientes de recepción" :padded="false">
      <BaseTable
        :columns="columns"
        :rows="pending"
        :loading="loading"
        @confirm="recibir"
        @view="(row) => router.push(`/envios/${row.envioId}`)"
      />
      <Pagination
        :page="page"
        :total="totalItems"
        :page-size="pageSize"
        @update:page="page = $event"
      />
    </BaseCard>
  </div>
</template>
