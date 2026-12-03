<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { X } from "lucide-vue-next";
import { catalogoService } from "@/services/catalogoService";

// Crear o editar un chofer interno. Solo se piden nombre y código: el usuario de LogiTrack se
// vincula solo, por el código de empleado que manda AuthManager. Nadie elige el usuario a mano.
const props = defineProps({
  /** null = crear; si trae un chofer de la lista, se edita. */
  chofer: { type: Object, default: null },
});
const emit = defineEmits(["guardado", "cerrar"]);

const dialogo = ref(null);
const guardando = ref(false);
const error = ref("");
const form = reactive({
  nombreCompleto: props.chofer?.nombreCompleto ?? "",
  numeroEmpleado: props.chofer?.numeroEmpleado ?? "",
});
const editando = computed(() => !!props.chofer);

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

// Chrome puede cerrar el modal con un segundo Esc sin disparar "cancel" (por ejemplo, mientras
// guarda): el evento nativo "close" garantiza que el padre siempre se entere.
function alCerrarse() {
  avisarCierre();
}

async function guardar() {
  const datos = {
    nombreCompleto: form.nombreCompleto.trim(),
    numeroEmpleado: form.numeroEmpleado.trim(),
  };
  if (!datos.nombreCompleto || !datos.numeroEmpleado) {
    error.value = "Completa el nombre y el código de empleado.";
    return;
  }
  error.value = "";
  guardando.value = true;
  try {
    const { data } = editando.value
      ? await catalogoService.updateInternalDriver(props.chofer.choferInternoId, datos)
      : await catalogoService.createInternalDriver(datos);
    // Al guardar, el padre cierra con "guardado": el "close" nativo no debe avisar otra vez.
    cierreAvisado = true;
    dialogo.value?.close();
    emit("guardado", data);
  } catch (e) {
    // El error se muestra dentro del formulario: un aviso flotante quedaría detrás del modal.
    error.value = e.userMessage || "No fue posible guardar el chofer.";
  } finally {
    guardando.value = false;
  }
}
</script>

<template>
  <dialog
    ref="dialogo"
    class="chofer-dialogo"
    aria-labelledby="chofer-dialogo-titulo"
    @cancel="alCancelar"
    @close="alCerrarse"
  >
    <form class="chofer-form" novalidate @submit.prevent="guardar">
      <header>
        <h2 id="chofer-dialogo-titulo">{{ editando ? "Editar chofer" : "Agregar chofer" }}</h2>
        <button type="button" class="cerrar" aria-label="Cerrar" @click="cerrar">
          <X :size="18" />
        </button>
      </header>
      <label
        >Nombre completo *<input
          v-model="form.nombreCompleto"
          class="form-control"
          maxlength="150"
          autocomplete="off"
          required
          autofocus
      /></label>
      <label
        >Código de empleado * (el mismo de AuthManager)<input
          v-model="form.numeroEmpleado"
          class="form-control"
          maxlength="30"
          autocomplete="off"
          required
      /></label>
      <p class="nota">
        Cuando entre a LogiTrack con su usuario y el rol de chofer, quedará vinculado solo. Si ya
        entró antes, se vincula al guardar.
      </p>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="acciones">
        <button type="submit" class="btn btn-primary" :disabled="guardando">
          {{ editando ? "Guardar" : "Crear chofer" }}
        </button>
        <button type="button" class="btn btn-secondary" :disabled="guardando" @click="cerrar">
          Cancelar
        </button>
      </div>
    </form>
  </dialog>
</template>

<style scoped>
.chofer-dialogo {
  width: min(420px, calc(100vw - 32px));
  padding: 0;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  color: var(--ink);
  box-shadow: var(--shadow);
}
.chofer-dialogo::backdrop {
  background: rgb(45 63 74 / 0.45);
}
.chofer-form {
  display: grid;
  gap: 12px;
  padding: 16px;
}
.chofer-form header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}
.chofer-form h2 {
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
.chofer-form label {
  display: grid;
  gap: 0.35rem;
  color: var(--muted);
  font-size: 13px;
}
.chofer-form .form-control {
  color: var(--ink);
}
.nota {
  margin: 0;
  padding: 8px 10px;
  border-radius: var(--radius-sm);
  background: #eef2f4;
  font-size: 12px;
}
.error {
  margin: 0;
  padding: 8px 10px;
  border-radius: var(--radius-sm);
  background: #fdecea;
  color: #cf4c55;
  font-size: 13px;
}
.acciones {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
</style>
