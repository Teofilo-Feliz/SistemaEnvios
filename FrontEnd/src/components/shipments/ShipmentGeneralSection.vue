<script setup>
defineProps({
  form: Object,
  errors: Object,
  locations: Array,
  destinationLocations: Array,
  flowLabel: String,
  readonlyOrigin: Boolean,
  /** Por qué el origen viene fijado. Vacío cuando el usuario sí puede elegirlo. */
  motivoOrigenFijado: String,
  destinoFijado: String,
  /** La filial siempre envía a Tecnología: el destino viene puesto y no se elige. */
  readonlyDestination: Boolean,
});
</script>
<template>
  <div class="form-grid shipment-form-grid">
    <label
      >Origen *<select
        v-model="form.originId"
        class="form-control"
        :class="{ 'input-heredado': readonlyOrigin }"
        :disabled="readonlyOrigin"
      >
        <option value="">Seleccionar origen</option>
        <option
          v-for="location in locations"
          :key="location.ubicacionId"
          :value="location.ubicacionId"
        >
          {{ location.nombre }}
        </option></select
      ><small v-if="motivoOrigenFijado" class="field-hint">{{ motivoOrigenFijado }}</small
      ><small v-else-if="errors.origin" class="field-error">{{ errors.origin }}</small></label
    >
    <label
      >Destino *<select
        v-model="form.destinationId"
        class="form-control"
        :class="{ 'input-heredado': destinoFijado || readonlyDestination }"
        :disabled="!form.originId || Boolean(destinoFijado) || readonlyDestination"
      >
        <option value="">Seleccionar destino</option>
        <option
          v-for="location in destinationLocations"
          :key="location.ubicacionId"
          :value="location.ubicacionId"
        >
          {{ location.nombre }}
        </option></select
      ><small v-if="destinoFijado" class="field-hint"
        >El equipo tiene un caso abierto con {{ destinoFijado }} y debe volver ahí. Para mandarlo a
        otra filial hay que usar «Asignar a filial» en Equipos.</small
      ><small v-else-if="errors.destination" class="field-error">{{
        errors.destination
      }}</small></label
    >
    <div v-if="form.originId" class="flow-notice span-2">
      <strong>{{ flowLabel }}</strong
      ><span>El flujo y sus estados se determinan automáticamente según origen y destino.</span>
    </div>
    <label class="span-2"
      >Observaciones<textarea v-model="form.notes" class="form-control textarea" rows="2" />
    </label>
  </div>
</template>
