<script setup>
import { onMounted, ref } from "vue";
import FilaTiempo from "./FilaTiempo.vue";
import { parametroService } from "@/services/parametroService";
import { useUiStore } from "@/stores/uiStore";
import { useReglasStore } from "@/stores/reglasStore";

/**
 * Topes y mínimos de la operación. El servidor valida siempre con el valor vigente; las pantallas
 * lo usan para avisar antes de enviar. El rango lo fija la base: aquí solo se elige dentro de él.
 */
const emit = defineEmits(["cambio"]);

// Nombre, explicación y cuándo aplica cada límite, en el orden en que los da el servidor.
const LIMITES = {
  MAX_ENVIOS_POR_SALIDA: {
    titulo: "Envíos por salida del chofer",
    ayuda:
      "Cuántos envíos puede entregar Transportación a un chofer en una misma salida, con un solo QR. Más envíos hacen la lista del chofer más larga en el teléfono.",
    aplica: "Aplica en la próxima salida que se entregue al chofer.",
  },
  MAX_EQUIPOS_POR_ASIGNACION: {
    titulo: "Equipos por asignación a una filial",
    ayuda:
      "Cuántos equipos puede asignar Tecnología a una filial de una sola vez. Una dotación grande puede necesitar más.",
    aplica: "Aplica en la próxima asignación.",
  },
  MIN_CARACTERES_MOTIVO: {
    titulo: "Largo mínimo de motivos y comentarios",
    ayuda:
      "Cuántas letras como mínimo debe tener un motivo o comentario obligatorio (recibir sin código, describir un equipo con problema…) para que explique algo. El máximo, 500, no cambia.",
    aplica:
      "El sistema lo exige desde ya; las pantallas que ya estén abiertas lo muestran al volver a cargarlas.",
  },
  DIAS_HISTORIAL_POR_DEFECTO: {
    titulo: "Días del historial al abrirlo",
    ayuda:
      "Cuántos días hacia atrás muestran el Monitor de custodia y el historial de Trámite y Archivo cuando no se eligen fechas. Se pueden pedir hasta 92 días.",
    aplica: "Aplica la próxima vez que alguien abra un historial sin elegir fechas.",
  },
};

const ui = useUiStore();
const reglas = useReglasStore();
const loading = ref(true);
const parametros = ref([]);

async function load() {
  try {
    parametros.value = (await parametroService.listarLimites()).data;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los límites.", "error");
  } finally {
    loading.value = false;
  }
}

async function alGuardar() {
  emit("cambio");
  // Las pantallas de este mismo navegador usan el valor nuevo sin tener que recargar.
  await Promise.all([load(), reglas.refrescar()]);
}

onMounted(load);
</script>

<template>
  <div class="cfg-block">
    <div v-if="loading" class="cfg-empty">Cargando…</div>
    <div v-else-if="!parametros.length" class="cfg-empty">
      <strong>No hay límites configurados</strong>
      Falta ejecutar el script de más configurables en la base de datos. Mientras tanto, el sistema
      usa los valores de siempre.
    </div>
    <FilaTiempo
      v-for="p in parametros"
      v-else
      :key="p.codigo"
      :parametro="p"
      :titulo="LIMITES[p.codigo]?.titulo || p.codigo"
      :ayuda="LIMITES[p.codigo]?.ayuda"
      :aplica="LIMITES[p.codigo]?.aplica"
      @guardado="alGuardar"
    />
  </div>
</template>
