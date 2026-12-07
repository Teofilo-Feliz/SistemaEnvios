<script setup>
import { computed, ref, watch } from "vue";
import { PackageCheck } from "lucide-vue-next";
import ModalCard from "@/components/common/ModalCard.vue";

/**
 * "Entregar en nombre de…": un compañero dejó los equipos en Tecnología y no lo marcó. Quien lo
 * hace por él escribe por qué; el motivo queda en el registro del envío. El error del servidor
 * se muestra aquí mismo, tal cual llega, sin cerrar el diálogo. Al confirmar, la pantalla muestra el
 * QR y el código de ese envío: la entrega cuenta cuando soporte técnico los usa.
 */
const props = defineProps({
  /** El envío de "De mis compañeros", o null con el diálogo cerrado. */
  envio: { type: Object, default: null },
  enviando: { type: Boolean, default: false },
  error: { type: String, default: "" },
});
const emit = defineEmits(["cerrar", "confirmar"]);

const motivo = ref("");
const nombre = computed(() => props.envio?.llevaNombre || "un compañero");
const valido = computed(() => motivo.value.trim().length > 0);

// Cada apertura empieza en blanco: el motivo de un envío no es el de otro.
watch(
  () => props.envio?.envioId,
  () => {
    motivo.value = "";
  },
);

function cerrar() {
  if (!props.enviando) emit("cerrar");
}
function confirmar() {
  if (valido.value && !props.enviando) emit("confirmar", motivo.value.trim());
}
</script>

<template>
  <ModalCard
    :open="Boolean(envio)"
    :title="`Entregar en nombre de ${nombre}`"
    eyebrow="Entregar en Tecnología"
    @close="cerrar"
  >
    <template v-if="envio">
      <p class="texto">
        Vas a registrar que <strong>{{ envio.numeroEnvio }}</strong> ({{ envio.filial }}) se entregó
        en Tecnología. Lo recogió <strong>{{ nombre }}</strong
        >.
      </p>
      <p class="texto">
        Después verás un QR y un código para que soporte técnico confirme la entrega; hasta entonces
        respondes por los equipos.
      </p>
      <label for="motivo-en-nombre" class="etiqueta">Motivo (obligatorio)</label>
      <textarea
        id="motivo-en-nombre"
        v-model="motivo"
        rows="3"
        maxlength="500"
        class="motivo"
        placeholder="Ej.: no está hoy y los equipos ya están en Tecnología"
      />
      <p v-if="error" class="chofer-aviso error" role="alert">{{ error }}</p>
    </template>
    <template #footer>
      <div class="acciones">
        <button
          type="button"
          class="chofer-boton accion"
          :disabled="!valido || enviando"
          @click="confirmar"
        >
          <PackageCheck :size="20" /> Sí, se entregó
        </button>
        <button type="button" class="chofer-boton secundario" :disabled="enviando" @click="cerrar">
          Cancelar
        </button>
      </div>
    </template>
  </ModalCard>
</template>

<style scoped>
.texto {
  margin: 0 0 12px;
}
.etiqueta {
  display: block;
  font-weight: 600;
  font-size: 14px;
}
.motivo {
  width: 100%;
  margin-top: 4px;
  padding: 10px;
  border: 1px solid var(--border);
  border-radius: 8px;
  /* 16px: iOS no hace zoom al tocar el campo. */
  font-size: 16px;
  font-family: inherit;
}
.error {
  margin: 10px 0 0;
}
.acciones {
  display: grid;
  gap: 8px;
}
</style>
