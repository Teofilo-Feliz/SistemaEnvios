<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { parentescoService } from "@/services/parentescoService";
import { useUiStore } from "@/stores/uiStore";
import { isInternalTransport } from "@/utils/transport";
import { textoSolicitudAbierta } from "@/utils/viajeEmergencia";
import {
  TIPOS_DOCUMENTO,
  TIPO_CEDULA,
  etiquetaDocumento,
  filtrarDocumento,
  largoMaximo,
  modoEntrada,
} from "@/utils/documento";
const props = defineProps({
  form: Object,
  transportTypes: { type: Array, default: () => [] },
  drivers: { type: Array, default: () => [] },
  errors: { type: Object, default: () => ({}) },
  // Plan diario requerido y la ruta de hoy no trae a ningún chofer para la filial de origen: el
  // chofer pasa a opcional (el envío queda esperando chofer) y se ofrece el viaje de emergencia.
  sinChoferProgramado: { type: Boolean, default: false },
  // El viaje de emergencia de hoy de la filial, si ya lo pidió y sigue sin atender.
  solicitud: { type: Object, default: null },
});
defineEmits(["solicitar-emergencia"]);
const selected = computed(() =>
  props.transportTypes.find((x) => x.tipoTransporteId === Number(props.form.transportTypeId)),
);
const internal = computed(() => isInternalTransport(selected.value?.estrategia));

// Los parentescos salen del catálogo de Configuración: solo los activos, en su orden.
const ui = useUiStore();
const parentescos = ref([]);
// El que trae un envío guardado y ya no está en la lista (lo desactivaron o lo renombraron): se
// ofrece igual para que editar el envío no obligue a cambiarlo. Se recuerda aunque el usuario
// elija otro, para que pueda volver a él; el backend acepta el que el transporte ya tenía.
const guardado = ref("");
watch(
  [() => props.form.relationship, parentescos],
  ([valor]) => {
    if (valor && !parentescos.value.includes(valor)) guardado.value = valor;
  },
  { immediate: true },
);
const opcionesParentesco = computed(() =>
  guardado.value && !parentescos.value.includes(guardado.value)
    ? [...parentescos.value, guardado.value]
    : parentescos.value,
);
onMounted(async () => {
  try {
    parentescos.value = (await parentescoService.activos()).data.map((p) => p.nombre);
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los parentescos.", "error");
  }
});

// El tipo decide qué se puede teclear: la cédula no admite letras, el pasaporte sí.
const tipoDocumento = computed(() => Number(props.form.documentType) || TIPO_CEDULA);
const etiqueta = computed(() => etiquetaDocumento(tipoDocumento.value));

// Se filtra al escribir y no solo al enviar: dejar teclear una letra en la cédula para después
// rechazarla es hacerle perder el tiempo a quien la escribe.
function alEscribirDocumento(evento) {
  const limpio = filtrarDocumento(tipoDocumento.value, evento.target.value);
  props.form.privateId = limpio;
  evento.target.value = limpio;
}

// Cambiar de tipo limpia el campo: un número de cédula no es un pasaporte válido y viceversa,
// así que conservarlo solo produce un error que el usuario no sabe de dónde sale.
watch(tipoDocumento, () => {
  props.form.privateId = "";
});

watch(
  () => props.form.transportTypeId,
  () => {
    if (internal.value)
      Object.assign(props.form, {
        privateName: "",
        relationship: "",
        documentType: TIPO_CEDULA,
        privateId: "",
        vehiclePlate: "",
      });
    else props.form.internalDriverId = "";
  },
);
</script>
<template>
  <div class="form-grid">
    <label
      >Tipo de transporte *<select v-model="form.transportTypeId" class="form-control">
        <option value="">Seleccionar</option>
        <option
          v-for="type in transportTypes"
          :key="type.tipoTransporteId"
          :value="type.tipoTransporteId"
        >
          {{ type.nombre }}
        </option></select
      ><small v-if="errors.transportType" class="field-error">{{
        errors.transportType
      }}</small></label
    >
    <template v-if="selected && internal"
      ><label
        >{{ sinChoferProgramado ? "Chofer interno" : "Chofer interno *"
        }}<select v-model="form.internalDriverId" class="form-control">
          <option value="">Seleccionar chofer</option>
          <option
            v-for="driver in drivers"
            :key="driver.choferInternoId"
            :value="driver.choferInternoId"
          >
            {{ driver.nombreCompleto }} · {{ driver.numeroEmpleado }}
          </option></select
        ><small v-if="errors.internalDriver" class="field-error">{{
          errors.internalDriver
        }}</small></label
      >
      <div v-if="sinChoferProgramado" class="form-hint span-2">
        <p>Hoy no hay chofer programado para tu filial.</p>
        <p v-if="solicitud">{{ textoSolicitudAbierta(solicitud) }}</p>
        <button
          v-else
          class="btn btn-secondary"
          type="button"
          @click="$emit('solicitar-emergencia')"
        >
          Solicitar viaje de emergencia
        </button>
      </div></template
    >
    <template v-else-if="selected"
      ><label
        >Nombre del responsable *<input
          v-model.trim="form.privateName"
          class="form-control"
        /><small v-if="errors.privateName" class="field-error">{{
          errors.privateName
        }}</small></label
      ><label
        >Parentesco *<select v-model="form.relationship" class="form-control">
          <option value="">Seleccionar</option>
          <option v-for="p in opcionesParentesco" :key="p" :value="p">{{ p }}</option></select
        ><small v-if="errors.relationship" class="field-error">{{
          errors.relationship
        }}</small></label
      ><label
        >Tipo de documento *<select v-model="form.documentType" class="form-control">
          <option v-for="tipo in TIPOS_DOCUMENTO" :key="tipo.valor" :value="tipo.valor">
            {{ tipo.etiqueta }}
          </option>
        </select></label
      ><label
        >{{ etiqueta }} *<input
          :value="form.privateId"
          :maxlength="largoMaximo(tipoDocumento)"
          :inputmode="modoEntrada(tipoDocumento)"
          class="form-control"
          @input="alEscribirDocumento"
        /><small v-if="errors.privateId" class="field-error">{{ errors.privateId }}</small></label
      ><label
        >Placa del vehículo *<input v-model.trim="form.vehiclePlate" class="form-control" /><small
          v-if="errors.vehiclePlate"
          class="field-error"
          >{{ errors.vehiclePlate }}</small
        ></label
      ></template
    >
  </div>
</template>
