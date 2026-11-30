<script setup>
import { computed } from "vue";

/**
 * Un envío en la pantalla de Trámite y Archivo. Con `seleccionable` toda la fila es la casilla
 * (blanco táctil grande); un envío "Sin equipos para recoger" nunca lo es: se muestra en gris,
 * con su etiqueta, porque ya se intentó recoger y no había nada que llevar.
 */
const props = defineProps({
  envio: { type: Object, required: true },
  seleccionable: { type: Boolean, default: false },
  marcado: { type: Boolean, default: false },
  /** porRecoger | llevoEncima | deCompaneros: cambia la frase del tiempo. */
  seccion: { type: String, default: "porRecoger" },
});
const emit = defineEmits(["alternar"]);

const sinEquipos = computed(() => props.envio.sinEquiposParaRecoger);
const conCasilla = computed(() => props.seleccionable && !sinEquipos.value);
const total = computed(() => props.envio.equipos?.length ?? 0);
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
  if (props.seccion === "deCompaneros")
    return `Lo lleva ${props.envio.llevaNombre || "un compañero"} · recogido ${cuando}`;
  return `Llegó ${cuando}`;
});
</script>

<template>
  <component
    :is="conCasilla ? 'label' : 'div'"
    class="chofer-fila envio-tramite"
    :class="{ seleccionable: conCasilla, apagado: sinEquipos }"
  >
    <input
      v-if="conCasilla"
      type="checkbox"
      class="marca"
      :checked="marcado"
      @change="emit('alternar', envio.envioId)"
    />
    <div class="detalle">
      <strong>{{ envio.numeroEnvio }}</strong>
      <small>
        {{ envio.filial }} · {{ total }} equipo(s)
        <template v-if="conIncidencia && !sinEquipos">
          · {{ conIncidencia }} con incidencia</template
        >
      </small>
      <small>{{ tiempo }}</small>
      <span v-if="sinEquipos" class="etiqueta">Sin equipos para recoger</span>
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
.detalle strong {
  overflow-wrap: anywhere;
}
.apagado {
  color: var(--muted);
}
.apagado strong {
  font-weight: 600;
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
