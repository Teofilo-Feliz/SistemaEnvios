<script setup>
/**
 * "Recepción del chofer": lo entregado a un chofer que todavía no confirmó con el QR, sea la
 * filial en la ida, Transportación en la vuelta o un cambio de chofer.
 *
 * Lo normal es que el chofer confirme desde su teléfono y el envío desaparezca de aquí solo. Si
 * no puede (sin batería, sin datos, sin usuario), Transportación confirma en su nombre con un
 * motivo: queda como confirmación manual en la línea de tiempo.
 *
 * Antes esta pantalla confirmaba el flujo anterior (ENTREGADO_TRANSPORTACION) y tenía una
 * segunda bandeja de llegadas; las dos se retiraron en la Fase 7: ahora el chofer confirma y él
 * da el envío por entregado en la sede.
 */
import { onMounted, ref, watch } from "vue";
import { useRouter } from "vue-router";
import Swal from "sweetalert2";
import { RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import Pagination from "@/components/common/Pagination.vue";
import { transporteService } from "@/services/transporteService";
import { custodiaService } from "@/services/custodiaService";
import { aPagina, filas } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { escapeHtml, notifyNotificationsChanged } from "@/utils/confirm";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";

const router = useRouter();
const ui = useUiStore();
const loading = ref(true);
const rows = ref([]);
const page = ref(1);
const pageSize = 10;
const totalItems = ref(0);

const columns = [
  { key: "number", label: "Envío" },
  { key: "route", label: "Recorrido" },
  { key: "driver", label: "Chofer" },
  { key: "type", label: "Transporte" },
  { key: "since", label: "Entregado" },
];

// Una consulta vieja (el sondeo) que responde tarde no repinta lo que trajo una más nueva.
let consulta = 0;
// El error se avisa una vez, no en cada sondeo mientras dure la caída.
let errorAvisado = false;

async function load() {
  const numero = ++consulta;
  try {
    const pagina = await transporteService.pendingCustody({ page: page.value, pageSize });
    if (numero !== consulta) return;
    errorAvisado = false;
    // Se confirmó el último de una página que no es la primera: volver a la anterior en vez de
    // mostrar "ninguno" con otros esperando.
    if (!filas(pagina).length && page.value > 1) {
      page.value -= 1;
      return;
    }
    totalItems.value = aPagina(pagina).totalItems;
    rows.value = filas(pagina).map((item) => ({
      id: item.envioId,
      envioId: item.envioId,
      number: item.numeroEnvio,
      route: `${item.ubicacionOrigen} → ${item.ubicacionDestino}`,
      driver: `${item.nombreChofer} · ${item.numeroEmpleadoChofer}`,
      type: item.nombreTipoTransporte,
      since: item.fechaEntrega ? new Date(item.fechaEntrega).toLocaleString("es-DO") : "—",
      canConfirm: true,
      confirmTitle: "Confirmar en nombre del chofer",
    }));
  } catch (error) {
    if (numero === consulta && !errorAvisado) {
      errorAvisado = true;
      ui.notify(error.userMessage || "No fue posible cargar la bandeja.", "error");
    }
  } finally {
    loading.value = false;
  }
}

async function confirmar(row) {
  const { isConfirmed, value } = await Swal.fire({
    title: "Confirmar en nombre del chofer",
    html: `<p>${escapeHtml(row.number)} · ${escapeHtml(row.driver)}</p>
      <p>Úsalo solo si el chofer no puede confirmar desde su teléfono. Desde ahora él responde por los equipos.</p>`,
    input: "textarea",
    inputPlaceholder: "¿Por qué no confirmó él? Ej.: se le descargó el teléfono",
    inputAttributes: { maxlength: "2000" },
    showCancelButton: true,
    cancelButtonText: "Cancelar",
    confirmButtonText: "Confirmar recepción",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#6b7c87",
    inputValidator: (v) => (v?.trim() ? undefined : "Escribe el motivo."),
  });
  if (!isConfirmed) return;
  try {
    await custodiaService.confirmarManual(row.envioId, value.trim());
    ui.notify("Recepción confirmada en nombre del chofer. El envío salió a ruta.", "success");
    notifyNotificationsChanged();
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible confirmar la recepción.", "error");
  } finally {
    await load();
  }
}

onMounted(load);
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(load);
// Los choferes confirman desde su teléfono: la lista se vacía sola mientras se mira.
useConsultaPeriodica(load, 30000);
watch(page, () => {
  loading.value = true;
  load();
});
</script>

<template>
  <div>
    <PageHeader
      title="Recepción del chofer"
      subtitle="Envíos entregados a un chofer que todavía no confirma con el QR"
    >
      <button class="btn btn-ghost" :disabled="loading" @click="load">
        <RefreshCw :size="15" /> Actualizar
      </button>
    </PageHeader>
    <BaseCard title="Esperando la confirmación del chofer" :padded="false">
      <div v-if="loading" class="page-loading">Cargando…</div>
      <div v-else-if="!rows.length" class="empty-state">
        Ningún envío espera la confirmación de un chofer.
      </div>
      <BaseTable
        v-else
        :columns="columns"
        :rows="rows"
        @confirm="confirmar"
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
