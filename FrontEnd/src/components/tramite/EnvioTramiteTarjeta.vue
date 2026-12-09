<script setup>
import { computed } from "vue";
import EtiquetaSemaforo from "@/components/common/EtiquetaSemaforo.vue";

/**
 * Un envío en la pantalla de Trámite y Archivo. Con `seleccionable` toda la fila es la casilla
 * (blanco táctil grande). Los equipos ya reportados como faltantes no se verifican, pero se dicen:
 * el envío sigue igual con esa incidencia, aunque falten todos.
 */
const props = defineProps({
  envio: { type: Object, required: true },
  seleccionable: { type: Boolean, default: false },
  marcado: { type: Boolean, default: false },
  /** porRecoger | llevoEncima | deCompaneros | porConfirmar: cambia la frase del tiempo. */
  seccion: { type: String, default: "porRecoger" },
});
const emit = defineEmits(["alternar"]);

const total = computed(() => props.envio.equipos?.length ?? 0);
const faltantes = computed(() => props.envio.equiposFaltantes ?? 0);
const conIncidencia = computed(
  () => props.envio.equipos?.filter((x) => x.conIncidencia).length ?? 0,
);

/** "1 h 20 min", como en el diseño: a quien camina le importa cuánto lleva esperando. */
function hace(fecha) {
  const minutos = Math.max(0, Math.floor((Date.now() - new Date(fecha).getTime()) / 60000));
  if (minutos < 1) return "hace un momento";
  if (minutos < 60) return `hace ${minutos} min`;
  const horas = Math.floor(minutos / 60);
  if (horas >= 48) return `hace ${Math.floor(horas / 24)} días`;
  const resto = minutos % 60;
  return resto ? `hace ${horas} h ${resto} min` : `hace ${horas} h`;
}

const tiempo = computed(() => {
  const cuando = hace(props.envio.desde);
  if (props.seccion === "llevoEncima") return `Lo recogiste ${cuando}`;
  // En porConfirmar, desde es cuándo Trámite lo entregó (no cuándo se generó el último código).
  if (props.seccion === "porConfirmar")
    return `Entregado ${cuando}, esperando que Tecnología confirme`;
  if (props.seccion === "deCompaneros")
    return `Lo lleva ${props.envio.llevaNombre || "un compañero"} · recogido ${cuando}`;
  return `Llegó ${cuando}`;
});
</script>

<template>
  <component
    :is="seleccionable ? 'label' : 'div'"
    class="chofer-fila envio-tramite"
    :class="{ seleccionable }"
  >
    <input
      v-if="seleccionable"
      type="checkbox"
      class="marca"
      :checked="marcado"
      @change="emit('alternar', envio.envioId)"
    />
    <div class="detalle">
      <strong>{{ envio.numeroEnvio }}</strong>
      <small>
        {{ envio.filial }} · {{ total }} equipo(s)
        <template v-if="conIncidencia"> · {{ conIncidencia }} con incidencia</template>
      </small>
      <small>{{ tiempo }}</small>
      <!-- El semáforo mide desde la última entrada al estado actual, que puede no ser "desde":
           en lo recogido, "desde" es la recogida y el semáforo mide RECIBIDO_TRAMITE_ARCHIVO. -->
      <EtiquetaSemaforo class="semaforo" :semaforo="envio.semaforo" :horas="envio.horasEnEtapa" />
      <span v-if="faltantes" class="etiqueta">
        {{
          faltantes === 1
            ? "1 equipo reportado como faltante"
            : `${faltantes} equipos reportados como faltantes`
        }}
      </span>
    </div>
    <slot />
  </component>
</template>

<style scoped>
.envio-tramite {
  min-height: 44px;
}
.seleccionable {
  cursor: pointer;
}
.marca {
  width: 24px;
  height: 24px;
  flex: none;
}
.detalle {
  overflow-wrap: anywhere;
}
.semaforo {
  margin: 4px 6px 0 0;
}
.etiqueta {
  display: inline-block;
  margin-top: 6px;
  padding: 2px 8px;
  border: 1px solid var(--border);
  border-radius: 6px;
  background: #f7f9fa;
  color: var(--muted);
  font-size: 13px;
  font-weight: 600;
}
</style>
