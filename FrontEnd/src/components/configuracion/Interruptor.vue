<script setup>
/**
 * Interruptor de encendido/apagado. Es un botón con role="switch": se maneja con teclado y el
 * lector de pantalla anuncia su estado. No cambia solo: avisa con "alternar" y quien lo usa
 * confirma y guarda.
 */
defineProps({
  activo: Boolean,
  disabled: Boolean,
  etiqueta: { type: String, required: true },
  pequeno: Boolean,
});
defineEmits(["alternar"]);
</script>

<template>
  <button
    type="button"
    role="switch"
    class="cfg-switch"
    :class="{ 'is-on': activo, 'is-small': pequeno }"
    :aria-checked="activo"
    :aria-label="etiqueta"
    :disabled="disabled"
    @click="$emit('alternar')"
  >
    <span class="cfg-switch-knob" />
  </button>
</template>

<style scoped>
.cfg-switch {
  --w: 46px;
  --h: 26px;
  position: relative;
  flex: none;
  width: var(--w);
  height: var(--h);
  padding: 0;
  border: 0;
  border-radius: 999px;
  background: #c9d2d9;
  transition: background-color 0.2s;
}
.cfg-switch.is-small {
  --w: 38px;
  --h: 22px;
}
.cfg-switch.is-on {
  background: #2f7d5b;
}
.cfg-switch-knob {
  position: absolute;
  top: 3px;
  left: 3px;
  width: calc(var(--h) - 6px);
  height: calc(var(--h) - 6px);
  border-radius: 50%;
  background: #fff;
  box-shadow: 0 1px 2px rgb(0 0 0 / 0.2);
  transition: transform 0.2s;
}
.cfg-switch.is-on .cfg-switch-knob {
  transform: translateX(calc(var(--w) - var(--h)));
}
.cfg-switch:focus-visible {
  outline: 3px solid #8fadbb;
  outline-offset: 2px;
}
.cfg-switch:disabled {
  opacity: 0.55;
  cursor: not-allowed;
}
@media (prefers-reduced-motion: reduce) {
  .cfg-switch,
  .cfg-switch-knob {
    transition: none;
  }
}
</style>
