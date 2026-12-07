import { computed, ref } from "vue";
import { dashboardService } from "@/services/dashboardService";

export function useDashboard() {
  // Arranca cargando: la vista pide los datos en onMounted, así que entre el primer pintado y
  // esa llamada el widget mostraba el slot con datos vacíos. Los cuatro gráficos se montaban
  // para desmontarse un tick después, y ApexCharts resolvía su render contra un elemento ya
  // sacado del DOM ("Element not found", una rechazada sin capturar por gráfico y por carga).
  const data = ref(null);
  const loading = ref(true);
  const error = ref("");
  const summary = computed(() => data.value?.summary || {});
  // Si se cambia de pestaña o de módulo rápido, solo vale la última respuesta.
  let ultima = 0;
  async function load(params = {}) {
    const esta = ++ultima;
    loading.value = true;
    error.value = "";
    try {
      const respuesta = (await dashboardService.summary(params)).data;
      if (esta !== ultima) return;
      data.value = respuesta;
    } catch (exception) {
      if (esta !== ultima) return;
      error.value = exception.userMessage || "No fue posible cargar el dashboard.";
    } finally {
      if (esta === ultima) loading.value = false;
    }
  }
  return { data, summary, loading, error, load };
}
