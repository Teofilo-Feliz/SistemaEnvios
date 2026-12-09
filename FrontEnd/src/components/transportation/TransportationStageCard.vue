<script setup>
defineProps({
  title: String,
  count: { type: Number, default: 0 },
  icon: Object,
  active: Boolean,
  /** Cuántos pasaron el tiempo de Atención / Atrasado de la etapa (Configuración > Tiempos por etapa). */
  atencion: { type: Number, default: 0 },
  atrasados: { type: Number, default: 0 },
});
defineEmits(["view", "ver-atrasados"]);
</script>
<template>
  <!-- Los contadores van fuera del botón de la etapa: un botón no puede llevar otro dentro, y el de
       atrasados abre otra cosa (la lista de Envíos con solo los atrasados de la etapa). -->
  <div class="etapa">
    <button class="transport-stage-card" :class="{ active }" @click="$emit('view')">
      <component :is="icon" :size="25" /><span>{{ title }}</span
      ><strong>{{ count }}</strong
      ><small>Ver envíos</small>
    </button>
    <div v-if="atencion || atrasados" class="semaforo">
      <button
        v-if="atrasados"
        type="button"
        class="status-badge tone-danger contador"
        :title="`Ver los ${atrasados} atrasados de esta etapa`"
        @click="$emit('ver-atrasados')"
      >
        <i />{{ atrasados }} {{ atrasados === 1 ? "atrasado" : "atrasados" }}
      </button>
      <span v-if="atencion" class="status-badge tone-warning">
        <i />{{ atencion }} en atención
      </span>
    </div>
  </div>
</template>

<style scoped>
.etapa {
  position: relative;
  z-index: 1;
  display: grid;
  gap: 6px;
  align-content: start;
}
.semaforo {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  padding-inline: 4px;
}
.contador {
  border: 0;
  cursor: pointer;
}
.contador:hover {
  text-decoration: underline;
}
.contador:focus-visible {
  outline: 3px solid #8fadbb;
  outline-offset: 2px;
}
</style>
