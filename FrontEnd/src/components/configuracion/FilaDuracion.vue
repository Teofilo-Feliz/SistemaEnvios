<script setup>
import { computed, ref, watch } from "vue";
import { RotateCcw } from "lucide-vue-next";
import { parametroService } from "@/services/parametroService";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { fechaHora } from "@/utils/fechas";
import { UNIDADES_DURACION, enUnidad, textoMinutos } from "@/utils/duracion";

/**
 * Un tiempo guardado en minutos (ParametrosSistema con unidad "minutos") que se elige como una
 * cantidad y su unidad: minutos, horas o días. Es hermana de FilaTiempo: aquel suma de uno en uno
 * en la unidad de la base, y aquí el rango va de 5 minutos a 7 días, que nadie recorre con − / +.
 * Se guarda siempre en minutos; en pantalla se lee "30 min", "2 h", "1 día".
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
const p = computed(() => props.parametro);
const cantidad = ref(0);
const unidad = ref("min");
const guardando = ref(false);

function reiniciar() {
  const inicial = enUnidad(p.value.valor);
  cantidad.value = inicial.cantidad;
  unidad.value = inicial.unidad;
}
watch(() => p.value.valor, reiniciar, { immediate: true });

const factor = (clave) => UNIDADES_DURACION.find((u) => u.clave === clave)?.factor ?? 1;
const minutos = computed(() => Number(cantidad.value) * factor(unidad.value));
const cambiado = computed(() => minutos.value !== p.value.valor);
const fueraDeRango = computed(
  () =>
    !Number.isInteger(Number(cantidad.value)) ||
    Number(cantidad.value) <= 0 ||
    minutos.value < p.value.minimo ||
    minutos.value > p.value.maximo,
);

// Cambiar solo la unidad no cambia el tiempo si se puede expresar exacto (1 día → 24 horas):
// así "Guardar" no aparece por mirar el valor en otra unidad. Si no es exacto (90 min → horas),
// se deja el número para que la persona escriba el nuevo.
function alCambiarUnidad(nueva) {
  const actual = minutos.value;
  if (Number.isInteger(actual) && actual > 0 && actual % factor(nueva) === 0)
    cantidad.value = actual / factor(nueva);
  unidad.value = nueva;
}

async function guardar() {
  if (fueraDeRango.value)
    return ui.notify(
      `Elija un tiempo entre ${textoMinutos(p.value.minimo)} y ${textoMinutos(p.value.maximo)}.`,
      "warning",
    );
  if (!cambiado.value) return;
  if (
    !(await confirmAction({
      title: props.titulo,
      html: `<p>Pasa de <strong>${escapeHtml(textoMinutos(p.value.valor))}</strong> a <strong>${escapeHtml(textoMinutos(minutos.value))}</strong>.</p><p>${escapeHtml(props.aplica)}</p>`,
      confirmText: "Guardar cambio",
    }))
  )
    return;
  guardando.value = true;
  try {
    await parametroService.actualizar(p.value.codigo, minutos.value);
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
        Ahora: <span class="actual">{{ textoMinutos(p.valor) }}</span
        >. Entre {{ textoMinutos(p.minimo) }} y {{ textoMinutos(p.maximo) }}.
        <template v-if="p.fechaModificacion">
          Último cambio el {{ fechaHora(p.fechaModificacion)
          }}<template v-if="p.modificadoPor"> por {{ p.modificadoPor }}</template
          >.
        </template>
      </p>
    </div>
    <div class="cfg-row-control">
      <input
        v-model.number="cantidad"
        class="cantidad"
        :class="{ 'is-invalid': fueraDeRango }"
        type="number"
        inputmode="numeric"
        min="1"
        :aria-label="`${titulo}: cantidad`"
        @keyup.enter="guardar"
      />
      <select
        class="form-control unidad"
        :value="unidad"
        :aria-label="`${titulo}: unidad`"
        @change="alCambiarUnidad($event.target.value)"
      >
        <option v-for="u in UNIDADES_DURACION" :key="u.clave" :value="u.clave">
          {{ u.texto }}
        </option>
      </select>
      <div class="acciones">
        <template v-if="cambiado">
          <button
            type="button"
            class="cfg-icon-btn"
            title="Deshacer"
            aria-label="Deshacer"
            @click="reiniciar"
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
/* Mismos tonos que el contador de FilaTiempo. */
.meta {
  font-size: 13px !important;
}
.actual {
  color: #22323c;
  font-weight: 600;
}
.cantidad {
  width: 72px;
  height: 36px;
  padding: 0 8px;
  border: 1px solid #d7dde7;
  border-radius: 8px;
  background: #fff;
  text-align: center;
  font-size: 15px;
  font-weight: 600;
  color: #22323c;
  outline: none;
  -moz-appearance: textfield;
}
.cantidad::-webkit-inner-spin-button,
.cantidad::-webkit-outer-spin-button {
  -webkit-appearance: none;
  margin: 0;
}
.cantidad:focus {
  border-color: #8fadbb;
  box-shadow: 0 0 0 3px #3d5f7014;
}
.cantidad.is-invalid {
  border-color: #b42318;
}
.unidad {
  width: 112px;
  height: 36px;
}
.acciones {
  display: flex;
  align-items: center;
  gap: 4px;
  min-width: 128px;
  justify-content: flex-end;
}
@media (max-width: 640px) {
  .acciones {
    min-width: 0;
  }
}
</style>
