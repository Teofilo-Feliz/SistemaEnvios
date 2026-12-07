<script setup>
// Diálogo de "Quitar de la filial" / "Descartar": lo usan la ficha del equipo y la pantalla
// "Descarte de equipos". Pide el motivo (cerrado) y el detalle, confirma y llama a la API.
// Emite "hecho" cuando la operación se completó y "close" al cerrarse.
import { computed, ref, watch } from "vue";
import ModalCard from "@/components/common/ModalCard.vue";
import { equipoService } from "@/services/equipoService";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction } from "@/utils/confirm";

const props = defineProps({
  open: Boolean,
  equipo: { type: Object, default: null },
  accion: { type: String, default: null }, // "quitar" | "baja"
});
const emit = defineEmits(["close", "hecho"]);
const ui = useUiStore();

const MOTIVOS = {
  quitar: ["Retenido en Tecnología", "Reemplazado por otro equipo", "Se reasigna a otra filial"],
  baja: ["Dañado sin reparación", "Obsoleto", "Robado o extraviado", "Otro"],
};
const DETALLE_MAX = 250;

const motivo = ref("");
const detalle = ref("");
const intentado = ref(false);
const procesando = ref(false);

const visible = computed(() => props.open && Boolean(props.accion) && Boolean(props.equipo));
const esBaja = computed(() => props.accion === "baja");
const nombre = computed(() =>
  props.equipo ? `${props.equipo.marca} ${props.equipo.modelo}` : "Equipo",
);
const accionTitulo = computed(() => (esBaja.value ? "Descartar el equipo" : "Quitar de la filial"));
const errorMotivo = computed(() => (motivo.value ? "" : "Escoja el motivo."));
const errorDetalle = computed(() => {
  const texto = detalle.value.trim();
  if (motivo.value === "Otro" && !texto) return "Con el motivo «Otro», el detalle es obligatorio.";
  if (texto.length > DETALLE_MAX) return `El detalle admite hasta ${DETALLE_MAX} caracteres.`;
  return "";
});

// Cada apertura empieza limpia.
watch(visible, (abierto) => {
  if (!abierto) return;
  motivo.value = "";
  detalle.value = "";
  intentado.value = false;
});

function cerrar() {
  if (!procesando.value) emit("close");
}

async function confirmar() {
  intentado.value = true;
  if (errorMotivo.value || errorDetalle.value || procesando.value || !props.equipo) return;
  const baja = esBaja.value;
  const aceptado = await confirmAction(
    baja
      ? {
          title: "Descartar",
          text: `${nombre.value} saldrá del inventario y no podrá volver a enviarse. ¿Desea continuar?`,
          confirmText: "Descartar",
          icon: "warning",
        }
      : {
          title: "Quitar de la filial",
          text: `${nombre.value} dejará de pertenecer a ${props.equipo.ubicacionAsignadaNombre || "su filial"} y queda en Tecnología. ¿Desea continuar?`,
          confirmText: "Quitar de la filial",
        },
  );
  if (!aceptado) return;

  procesando.value = true;
  const payload = { motivo: motivo.value, detalle: detalle.value.trim() || null };
  try {
    if (baja) await equipoService.darDeBaja(props.equipo.equipoId, payload);
    else await equipoService.quitarDeFilial(props.equipo.equipoId, payload);
    ui.notify(baja ? "Equipo descartado." : "Equipo quitado de la filial.", "success");
    procesando.value = false;
    emit("hecho", { accion: props.accion, equipoId: props.equipo.equipoId });
    emit("close");
  } catch (exception) {
    // El backend decide si se puede (p. ej. el equipo no está en Tecnología) y dice dónde está.
    ui.notify(exception.userMessage || "No fue posible completar la operación.", "error");
  } finally {
    procesando.value = false;
  }
}
</script>

<template>
  <ModalCard
    :open="visible"
    eyebrow="Inventario"
    :title="accionTitulo"
    width="520px"
    @close="cerrar"
  >
    <form class="accion-form" novalidate @submit.prevent="confirmar">
      <p class="accion-equipo">
        <strong>{{ nombre }}</strong>
        <small v-if="!esBaja && equipo?.ubicacionAsignadaNombre"
          >Asignado a {{ equipo.ubicacionAsignadaNombre }}</small
        >
      </p>
      <label>
        <span>Motivo</span>
        <select v-model="motivo" class="form-control">
          <option value="">Escoja el motivo</option>
          <option v-for="m in MOTIVOS[accion] || []" :key="m" :value="m">{{ m }}</option>
        </select>
        <small v-if="intentado && errorMotivo" class="field-error">{{ errorMotivo }}</small>
      </label>
      <label>
        <span>Detalle {{ motivo === "Otro" ? "" : "(opcional)" }}</span>
        <textarea
          v-model="detalle"
          class="form-control"
          rows="3"
          :maxlength="DETALLE_MAX"
          placeholder="Información adicional"
        ></textarea>
        <small class="accion-contador">{{ detalle.trim().length }}/{{ DETALLE_MAX }}</small>
        <small v-if="intentado && errorDetalle" class="field-error">{{ errorDetalle }}</small>
      </label>
    </form>
    <template #footer>
      <button class="btn btn-ghost" type="button" :disabled="procesando" @click="cerrar">
        Cancelar
      </button>
      <button
        class="btn"
        :class="esBaja ? 'btn-danger' : 'btn-primary'"
        type="button"
        :disabled="procesando"
        @click="confirmar"
      >
        {{ procesando ? "Guardando…" : esBaja ? "Descartar" : "Quitar de la filial" }}
      </button>
    </template>
  </ModalCard>
</template>

<style scoped>
.accion-form {
  display: flex;
  flex-direction: column;
  gap: 14px;
}
.accion-form label {
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.accion-form label > span {
  font-size: 12px;
  font-weight: 700;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: var(--muted, #5f6e78);
}
.accion-form textarea {
  height: auto;
  padding: 8px 10px;
}
.accion-equipo {
  margin: 0;
  display: flex;
  flex-direction: column;
  gap: 2px;
  font-size: 13px;
}
.accion-equipo small,
.accion-contador {
  color: var(--muted, #5f6e78);
  font-size: 12px;
}
.accion-contador {
  align-self: flex-end;
}
</style>
