<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { X } from "lucide-vue-next";
import { vehiculoService } from "@/services/vehiculoService";
import { COLORES_VEHICULO, TIPOS_VEHICULO, colorVehiculo } from "@/utils/vehiculos";

// Crear o editar un vehículo. Todo es obligatorio; la placa la normaliza el servidor (sin
// espacios y en mayúsculas) y aquí ya se ve en mayúsculas.
const props = defineProps({
  /** null = crear; si trae un vehículo de la lista, se edita. */
  vehiculo: { type: Object, default: null },
});
const emit = defineEmits(["guardado", "cerrar"]);

const dialogo = ref(null);
const guardando = ref(false);
const error = ref("");
const form = reactive({
  placa: props.vehiculo?.placa ?? "",
  marca: props.vehiculo?.marca ?? "",
  modelo: props.vehiculo?.modelo ?? "",
  color: props.vehiculo?.color ?? "",
  tipo: props.vehiculo?.tipo ?? "",
});
const editando = computed(() => !!props.vehiculo);
// La muestra junto al campo: el color con que se pintará la tarjeta, o vacía si no se reconoce.
const muestra = computed(() => colorVehiculo(form.color)?.tono ?? null);

// El padre lo monta al abrir y lo desmonta al cerrar: se abre como modal en cuanto existe.
onMounted(() => dialogo.value?.showModal());

// El padre se entera del cierre una sola vez, venga de un botón, de Esc o del navegador.
let cierreAvisado = false;
function avisarCierre() {
  if (cierreAvisado) return;
  cierreAvisado = true;
  emit("cerrar");
}

function cerrar() {
  if (guardando.value) return;
  dialogo.value?.close();
  avisarCierre();
}

// Esc dispara "cancel": se cierra por el mismo camino para que el padre se entere.
function alCancelar(evento) {
  evento.preventDefault();
  cerrar();
}

// Chrome puede cerrar el modal con un segundo Esc sin disparar "cancel": el evento nativo
// "close" garantiza que el padre siempre se entere.
function alCerrarse() {
  avisarCierre();
}

async function guardar() {
  const datos = {
    placa: form.placa.trim().toUpperCase(),
    marca: form.marca.trim(),
    modelo: form.modelo.trim(),
    color: form.color.trim(),
    tipo: form.tipo || null,
  };
  if (!datos.placa || !datos.marca || !datos.modelo || !datos.color || !datos.tipo) {
    error.value = "Completa la placa, la marca, el modelo, el color y el tipo de vehículo.";
    return;
  }
  error.value = "";
  guardando.value = true;
  try {
    const { data } = editando.value
      ? await vehiculoService.actualizar(props.vehiculo.vehiculoId, datos)
      : await vehiculoService.crear(datos);
    // Al guardar, el padre cierra con "guardado": el "close" nativo no debe avisar otra vez.
    cierreAvisado = true;
    dialogo.value?.close();
    emit("guardado", data);
  } catch (e) {
    // El error se muestra dentro del formulario: un aviso flotante quedaría detrás del modal.
    error.value = e.userMessage || "No fue posible guardar el vehículo.";
  } finally {
    guardando.value = false;
  }
}
</script>

<template>
  <dialog
    ref="dialogo"
    class="vehiculo-dialogo"
    aria-labelledby="vehiculo-dialogo-titulo"
    @cancel="alCancelar"
    @close="alCerrarse"
  >
    <form class="vehiculo-form" novalidate @submit.prevent="guardar">
      <header>
        <h2 id="vehiculo-dialogo-titulo">
          {{ editando ? "Editar vehículo" : "Agregar vehículo" }}
        </h2>
        <button type="button" class="cerrar" aria-label="Cerrar" @click="cerrar">
          <X :size="18" />
        </button>
      </header>
      <label
        >Placa *<input
          v-model="form.placa"
          class="form-control placa"
          maxlength="15"
          autocomplete="off"
          required
          autofocus
      /></label>
      <div class="pareja">
        <label
          >Marca *<input
            v-model="form.marca"
            class="form-control"
            maxlength="50"
            autocomplete="off"
            required
        /></label>
        <label
          >Modelo *<input
            v-model="form.modelo"
            class="form-control"
            maxlength="50"
            autocomplete="off"
            required
        /></label>
      </div>
      <div class="pareja">
        <label
          >Color *<span class="campo-color"
            ><i
              class="muestra"
              :class="{ vacia: !muestra }"
              :style="muestra ? { background: muestra } : null"
              aria-hidden="true"
            ></i
            ><input
              v-model="form.color"
              class="form-control"
              maxlength="30"
              placeholder="Ej. Blanco"
              list="vehiculo-colores"
              autocomplete="off"
              required /></span
        ></label>
        <datalist id="vehiculo-colores">
          <option v-for="c in COLORES_VEHICULO" :key="c.nombre" :value="c.nombre" />
        </datalist>
        <label
          >Tipo de vehículo *<select v-model="form.tipo" class="form-control" required>
            <option value="" disabled>Selecciona…</option>
            <option v-for="t in TIPOS_VEHICULO" :key="t.valor" :value="t.valor">
              {{ t.texto }}
            </option>
          </select></label
        >
      </div>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="acciones">
        <button type="submit" class="btn btn-primary" :disabled="guardando">
          {{ editando ? "Guardar" : "Crear vehículo" }}
        </button>
        <button type="button" class="btn btn-secondary" :disabled="guardando" @click="cerrar">
          Cancelar
        </button>
      </div>
    </form>
  </dialog>
</template>

<style scoped>
.vehiculo-dialogo {
  width: min(460px, calc(100vw - 32px));
  padding: 0;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  color: var(--ink);
  box-shadow: var(--shadow);
}
.vehiculo-dialogo::backdrop {
  background: rgb(45 63 74 / 0.45);
}
.vehiculo-form {
  display: grid;
  gap: 12px;
  padding: 16px;
}
.vehiculo-form header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}
.vehiculo-form h2 {
  margin: 0;
  font-size: 16px;
}
.cerrar {
  display: grid;
  place-items: center;
  width: 32px;
  height: 32px;
  border: 0;
  border-radius: var(--radius-sm);
  background: transparent;
  color: var(--muted);
}
.cerrar:hover {
  background: #eef2f4;
  color: var(--ink);
}
.vehiculo-form label {
  display: grid;
  gap: 0.35rem;
  min-width: 0;
  color: var(--muted);
  font-size: 13px;
}
.vehiculo-form .form-control {
  color: var(--ink);
}
.placa {
  text-transform: uppercase;
  letter-spacing: 0.04em;
}
/* La muestra va dentro del campo, a la izquierda, y cambia mientras se escribe. */
.campo-color {
  position: relative;
  display: block;
}
.campo-color .form-control {
  width: 100%;
  padding-left: 32px;
}
.muestra {
  position: absolute;
  top: 50%;
  left: 10px;
  width: 14px;
  height: 14px;
  border: 1px solid rgb(0 0 0 / 0.15);
  border-radius: 50%;
  transform: translateY(-50%);
  transition: background-color 0.15s;
}
.muestra.vacia {
  border-style: dashed;
  border-color: var(--border);
  background: #fff;
}
@media (prefers-reduced-motion: reduce) {
  .muestra {
    transition: none;
  }
}
.pareja {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px;
}
.error {
  margin: 0;
  padding: 8px 10px;
  border-radius: var(--radius-sm);
  background: #fdecea;
  color: #b8444c;
  font-size: 13px;
}
.acciones {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
@media (max-width: 479px) {
  .pareja {
    grid-template-columns: minmax(0, 1fr);
  }
}
</style>
