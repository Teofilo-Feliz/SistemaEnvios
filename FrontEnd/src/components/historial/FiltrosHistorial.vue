<script setup>
import { computed } from "vue";
import { hoyRD } from "@/utils/fechas";

/**
 * Qué historial mirar: un rango de días (con atajos) y, para el superadministrador, de quién. Lo
 * comparten el historial del chofer y el de Trámite y Archivo.
 */
const props = defineProps({
  titulo: { type: String, required: true },
});
const desde = defineModel("desde", { type: String, required: true });
const hasta = defineModel("hasta", { type: String, required: true });

const hoy = hoyRD();
// Lo que más se consulta. "7 días" cuenta hoy: de hace seis días a hoy.
const ATAJOS = [
  { texto: "Hoy", dias: 1 },
  { texto: "7 días", dias: 7 },
  { texto: "30 días", dias: 30 },
];
const atajoActivo = computed(
  () => ATAJOS.find((a) => hasta.value === hoy && desde.value === hoyRD(a.dias - 1))?.dias ?? null,
);
function elegir(atajo) {
  desde.value = hoyRD(atajo.dias - 1);
  hasta.value = hoy;
}

// Para que lectores de pantalla asocien cada campo con su etiqueta sin depender del anidado.
const id = `filtros-${Math.random().toString(36).slice(2, 8)}`;
</script>

<template>
  <div class="filtros chofer-card">
    <h2>{{ props.titulo }}</h2>

    <div class="cuerpo">
      <div class="atajos" role="group" aria-label="Rango rápido">
        <button
          v-for="a in ATAJOS"
          :key="a.dias"
          type="button"
          :class="{ activo: atajoActivo === a.dias }"
          :aria-pressed="atajoActivo === a.dias"
          @click="elegir(a)"
        >
          {{ a.texto }}
        </button>
      </div>

      <div class="campos">
        <label :for="`${id}-desde`">
          Desde
          <input :id="`${id}-desde`" v-model="desde" type="date" :max="hasta || hoy" />
        </label>
        <label :for="`${id}-hasta`">
          Hasta
          <input :id="`${id}-hasta`" v-model="hasta" type="date" :min="desde" :max="hoy" />
        </label>
      </div>
    </div>
  </div>
</template>

<style scoped>
/* El ancho que manda es el de la tarjeta, no el de la ventana: el chofer usa una columna angosta
   aun en la PC; Trámite, toda la pantalla. */
.filtros {
  container-type: inline-size;
}
.filtros h2 {
  margin-bottom: 12px;
}

/* Atajos: un control segmentado; el activo lleva el color institucional lleno. */
.atajos {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  padding: 3px;
  border-radius: 10px;
  background: #eef2f4;
}
.atajos button {
  min-height: 40px;
  border: 0;
  border-radius: 8px;
  background: transparent;
  color: var(--ink);
  font-size: 14px;
  font-weight: 600;
}
.atajos button:hover:not(.activo) {
  background: rgb(255 255 255 / 0.7);
}
.atajos button.activo {
  background: var(--primary);
  color: #fff;
  box-shadow: var(--shadow);
}
.atajos button:focus-visible,
.campos input:focus-visible,
.campos select:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}

.campos {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 10px;
  margin-top: 12px;
}
.campos label {
  display: grid;
  gap: 5px;
  min-width: 0;
  color: var(--muted);
  font-size: 13px;
  font-weight: 600;
}
.campos input,
.campos select {
  width: 100%;
  min-width: 0;
  min-height: 44px;
  padding: 0 10px;
  border: 1px solid var(--border);
  border-radius: 8px;
  background: #fff;
  color: var(--ink);
  /* 16px: iOS no hace zoom al tocar el campo. */
  font-size: 16px;
  font-weight: 400;
}

/* Tarjeta ancha (Trámite en la PC): atajos y campos en una fila. */
.cuerpo {
  display: grid;
}
@container (min-width: 760px) {
  .cuerpo {
    grid-template-columns: auto 1fr;
    align-items: end;
    column-gap: 24px;
  }
  .atajos {
    min-width: 300px;
  }
  .campos {
    grid-template-columns: repeat(auto-fit, minmax(170px, 1fr));
    margin-top: 0;
  }
}
</style>
