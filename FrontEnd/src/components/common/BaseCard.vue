<script setup>
defineProps({ title: String, padded: { type: Boolean, default: true } });
</script>
<template>
  <section class="base-card" :class="{ 'no-padding': !padded }">
    <header v-if="title || $slots.header" class="card-header">
      <slot name="header"
        ><h2>{{ title }}</h2></slot
      ><slot name="actions" />
    </header>
    <div class="card-content"><slot /></div>
  </section>
</template>

<style scoped>
/* Un título largo (número de envío + filial) se parte en vez de desbordar la tarjeta. */
.card-header :deep(h2) {
  min-width: 0;
  overflow-wrap: anywhere;
}
/* Teléfono: las acciones de la cabecera bajan debajo del título si no caben al lado. */
@media (max-width: 720px) {
  .card-header {
    flex-wrap: wrap;
    column-gap: 12px;
    padding-block: 6px;
  }
}
</style>
