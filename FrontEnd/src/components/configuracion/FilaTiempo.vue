<script setup>
import { computed, ref, watch } from "vue";
import { Minus, Plus, RotateCcw } from "lucide-vue-next";
import { parametroService } from "@/services/parametroService";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { fechaHora } from "@/utils/fechas";

/**
 * Un tiempo configurable (ParametrosSistema) como fila de ajuste: nombre, para qué sirve, el número
 * con − / + y su unidad. "Guardar" y "Deshacer" aparecen solo si cambió. El rango lo fija la base.
 */
const props = defineProps({
  parametro: { type: Object, required: true },
  titulo: { type: String, required: true },
  ayuda: { type: String, default: "" },
  /** Qué pasa después de guardar, para el mensaje de confirmación. */
  aplica: { type: String, default: "Aplica sin reiniciar el sistema." },
});
const emit = defineEmits(["guardado"]);

const ui = useUiStore();
const valor = ref(props.parametro.valor);
const guardando = ref(false);
watch(
  () => props.parametro.valor,
  (v) => (valor.value = v),
);

const p = computed(() => props.parametro);
const numero = computed(() => Number(valor.value));
const cambiado = computed(() => numero.value !== p.value.valor);
const fueraDeRango = computed(
  () =>
    !Number.isInteger(numero.value) ||
    numero.value < p.value.minimo ||
    numero.value > p.value.maximo,
);

function mover(paso) {
  const base = Number.isInteger(numero.value) ? numero.value : p.value.valor;
  valor.value = Math.min(p.value.maximo, Math.max(p.value.minimo, base + paso));
}

async function guardar() {
  if (fueraDeRango.value)
    return ui.notify(
      `Escriba un valor entre ${p.value.minimo} y ${p.value.maximo} ${p.value.unidad}.`,
      "warning",
    );
  if (
    !(await confirmAction({
      title: props.titulo,
      html: `<p>Pasa de <strong>${p.value.valor} ${escapeHtml(p.value.unidad)}</strong> a <strong>${numero.value} ${escapeHtml(p.value.unidad)}</strong>.</p><p>${escapeHtml(props.aplica)}</p>`,
      confirmText: "Guardar cambio",
    }))
  )
    return;
  guardando.value = true;
  try {
    await parametroService.actualizar(p.value.codigo, numero.value);
    ui.notify("Cambio guardado.", "success");
    emit("guardado");
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible guardar el cambio.", "error");
  } finally {
    guardando.value = false;
  }
}
</script>

<template>
  <div class="cfg-row">
    <div class="cfg-row-text">
      <strong>{{ titulo }}</strong>
      <p>{{ ayuda || p.descripcion }}</p>
      <p class="meta">
        Entre {{ p.minimo }} y {{ p.maximo }} {{ p.unidad }}.
        <template v-if="p.fechaModificacion">
          Último cambio el {{ fechaHora(p.fechaModificacion)
          }}<template v-if="p.modificadoPor"> por {{ p.modificadoPor }}</template
          >.
        </template>
      </p>
    </div>
    <div class="cfg-row-control">
      <div class="stepper" :class="{ 'is-invalid': fueraDeRango }">
        <button
          type="button"
          :aria-label="`Restar 1 a ${titulo}`"
          :disabled="numero <= p.minimo"
          @click="mover(-1)"
        >
          <Minus :size="14" />
        </button>
        <input
          v-model.number="valor"
          type="number"
          inputmode="numeric"
          :min="p.minimo"
          :max="p.maximo"
          :aria-label="titulo"
          @keyup.enter="guardar"
        />
        <button
          type="button"
          :aria-label="`Sumar 1 a ${titulo}`"
          :disabled="numero >= p.maximo"
          @click="mover(1)"
        >
          <Plus :size="14" />
        </button>
      </div>
      <span class="unidad">{{ p.unidad }}</span>
      <div class="acciones">
        <template v-if="cambiado">
          <button
            type="button"
            class="cfg-icon-btn"
            title="Deshacer"
            aria-label="Deshacer"
            @click="valor = p.valor"
          >
            <RotateCcw :size="15" />
          </button>
          <button type="button" class="btn btn-primary" :disabled="guardando" @click="guardar">
            {{ guardando ? "Guardando…" : "Guardar" }}
          </button>
        </template>
      </div>
    </div>
  </div>
</template>

<style scoped>
.meta {
  font-size: 13px !important;
}
.stepper {
  display: flex;
  align-items: stretch;
  height: 36px;
  border: 1px solid #d7dde7;
  border-radius: 8px;
  overflow: hidden;
  background: #fff;
}
.stepper.is-invalid {
  border-color: #b42318;
}
.stepper button {
  width: 32px;
  border: 0;
  background: #f3f6f8;
  color: var(--primary);
  display: grid;
  place-items: center;
}
.stepper button:hover:not(:disabled) {
  background: #e3ebf0;
}
.stepper button:disabled {
  color: #b6c0c8;
  cursor: not-allowed;
}
.stepper input {
  width: 56px;
  border: 0;
  text-align: center;
  font-size: 15px;
  font-weight: 600;
  color: #22323c;
  outline: none;
  -moz-appearance: textfield;
}
.stepper input::-webkit-inner-spin-button,
.stepper input::-webkit-outer-spin-button {
  -webkit-appearance: none;
  margin: 0;
}
.stepper:focus-within {
  border-color: #8fadbb;
  box-shadow: 0 0 0 3px #3d5f7014;
}
.unidad {
  /* min-width y no width: "caracteres" o "equipos" (Límites de operación) no caben en 60 px. */
  min-width: 60px;
  color: var(--muted);
  font-size: 13px;
}
.acciones {
  display: flex;
  align-items: center;
  gap: 4px;
  min-width: 128px;
  justify-content: flex-end;
}
/* Teléfono: sin el hueco reservado para "Guardar" el contador y su unidad caben en la fila;
   si aparece el botón y no cabe, baja a la línea siguiente (configuracion.css). */
@media (max-width: 640px) {
  .acciones {
    min-width: 0;
  }
}
</style>
