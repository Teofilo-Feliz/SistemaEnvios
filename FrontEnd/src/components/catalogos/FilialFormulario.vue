<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { X } from "lucide-vue-next";
import { catalogoService } from "@/services/catalogoService";
import { TIPO_FILIAL, TIPOS_CENTRO, tipoCentro } from "@/utils/centros";

// Crear o editar un centro (filial o Tecnología). En la base la tabla se llama Ubicaciones.
const props = defineProps({
  /** null = crear; si trae un centro de la lista, se edita. */
  centro: { type: Object, default: null },
});
const emit = defineEmits(["guardado", "cerrar"]);

const dialogo = ref(null);
const guardando = ref(false);
const error = ref("");
const form = reactive({
  nombre: props.centro?.nombre ?? "",
  codigoCentro: props.centro?.codigoCentro ?? "",
  tipo: props.centro ? tipoCentro(props.centro.tipo).valor : TIPO_FILIAL,
  filialExternaId:
    props.centro?.filialExternaId != null ? String(props.centro.filialExternaId) : "",
});
const editando = computed(() => !!props.centro);
const esFilial = computed(() => form.tipo === TIPO_FILIAL);

// Solo la filial lleva id de AuthManager; a Tecnología darselo la metería dentro del alcance de
// esa filial. Al cambiar de tipo se limpia para no enviar un valor que el backend rechazaría.
watch(esFilial, (ahora) => {
  if (!ahora) form.filialExternaId = "";
});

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
function alCancelar(evento) {
  evento.preventDefault();
  cerrar();
}

function soloDigitos() {
  form.filialExternaId = form.filialExternaId.replace(/\D/g, "");
}

async function guardar() {
  const nombre = form.nombre.trim();
  const codigo = form.codigoCentro.trim();
  const externa = Number.parseInt(form.filialExternaId, 10);

  if (!nombre || !codigo) {
    error.value = "Completa el nombre y el código de centro.";
    return;
  }
  // El id de AuthManager es lo que ata la filial con sus usuarios: sin él, nadie la alcanza y el
  // error aparece el día que alguien de esa filial intenta entrar. Tecnología no lo lleva.
  if (esFilial.value && (!Number.isInteger(externa) || externa <= 0)) {
    error.value = "El id de AuthManager es obligatorio para una filial y debe ser mayor que cero.";
    return;
  }

  error.value = "";
  guardando.value = true;
  try {
    const datos = {
      nombre,
      codigoCentro: codigo,
      tipo: form.tipo,
      filialExternaId: esFilial.value ? externa : null,
    };
    if (editando.value) {
      const id = props.centro.ubicacionId;
      await catalogoService.updateLocation(id, { ...datos, ubicacionId: id });
    } else {
      await catalogoService.createLocation(datos);
    }
    cierreAvisado = true;
    dialogo.value?.close();
    emit("guardado", editando.value);
  } catch (e) {
    // El error se muestra dentro del formulario: un aviso flotante quedaría detrás del modal.
    error.value = e.userMessage || "No fue posible guardar el centro.";
  } finally {
    guardando.value = false;
  }
}
</script>

<template>
  <dialog
    ref="dialogo"
    class="centro-dialogo"
    aria-labelledby="centro-dialogo-titulo"
    @cancel="alCancelar"
    @close="avisarCierre"
  >
    <form class="centro-form" novalidate @submit.prevent="guardar">
      <header>
        <h2 id="centro-dialogo-titulo">
          {{ editando ? `Editar ${centro.nombre}` : "Agregar centro" }}
        </h2>
        <button type="button" class="cerrar" aria-label="Cerrar" @click="cerrar">
          <X :size="18" />
        </button>
      </header>

      <fieldset class="tipos">
        <legend>Tipo *</legend>
        <label
          v-for="t in TIPOS_CENTRO"
          :key="t.valor"
          class="tipo"
          :class="{ elegido: form.tipo === t.valor }"
        >
          <input v-model="form.tipo" type="radio" name="tipo-centro" :value="t.valor" />
          <component :is="t.icono" :size="18" aria-hidden="true" />
          <span>{{ t.texto }}</span>
        </label>
      </fieldset>

      <label
        >Nombre *<input
          v-model="form.nombre"
          class="form-control"
          maxlength="150"
          placeholder="Ej. Santo Domingo"
          autocomplete="off"
          required
          autofocus
      /></label>
      <div class="pareja">
        <label
          >Código de centro *<input
            v-model="form.codigoCentro"
            class="form-control codigo"
            maxlength="50"
            placeholder="Ej. SDQ"
            autocomplete="off"
            required
        /></label>
        <label v-if="esFilial"
          >Id en AuthManager *<input
            v-model="form.filialExternaId"
            class="form-control"
            :class="{ 'input-heredado': editando }"
            :readonly="editando"
            inputmode="numeric"
            placeholder="Ej. 30"
            autocomplete="off"
            @input="soloDigitos"
        /></label>
      </div>
      <p v-if="esFilial" class="nota">
        <template v-if="editando">
          El id de AuthManager no se cambia desde aquí porque decide qué envíos ve esa filial. Lo
          ajusta Tecnología directamente en la base.
        </template>
        <template v-else>
          Es el número que AuthManager envía en el claim <strong>affiliate</strong>. Con él, los
          usuarios de esa filial ven sus envíos.
        </template>
      </p>

      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="acciones">
        <button type="submit" class="btn btn-primary" :disabled="guardando">
          {{ guardando ? "Guardando…" : editando ? "Guardar cambios" : "Crear centro" }}
        </button>
        <button type="button" class="btn btn-secondary" :disabled="guardando" @click="cerrar">
          Cancelar
        </button>
      </div>
    </form>
  </dialog>
</template>

<style scoped>
.centro-dialogo {
  width: min(480px, calc(100vw - 32px));
  padding: 0;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  color: var(--ink);
  box-shadow: var(--shadow);
}
.centro-dialogo::backdrop {
  background: rgb(45 63 74 / 0.45);
}
.centro-form {
  display: grid;
  gap: 12px;
  padding: 16px;
}
.centro-form header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}
.centro-form h2 {
  margin: 0;
  font-size: 16px;
  overflow-wrap: anywhere;
}
.cerrar {
  flex: none;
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
.centro-form label {
  display: grid;
  gap: 0.35rem;
  min-width: 0;
  color: var(--muted);
  font-size: 13px;
}
.centro-form .form-control {
  color: var(--ink);
}
.codigo {
  letter-spacing: 0.04em;
}
/* Tipo como dos opciones grandes: decide si el centro lleva id de AuthManager. */
.tipos {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 8px;
  margin: 0;
  padding: 0;
  border: 0;
}
.tipos legend {
  margin-bottom: 0.35rem;
  padding: 0;
  color: var(--muted);
  font-size: 13px;
}
.centro-form .tipo {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 9px 12px;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: #fff;
  color: var(--ink);
  cursor: pointer;
}
.tipo input {
  position: absolute;
  opacity: 0;
  pointer-events: none;
}
.tipo:hover:not(.elegido) {
  background: #eef2f4;
}
.tipo.elegido {
  border-color: var(--primary);
  background: var(--primary);
  color: #fff;
}
.tipo:has(input:focus-visible) {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}
.pareja {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px;
}
.nota {
  margin: -4px 0 0;
  color: var(--muted);
  font-size: 12px;
  line-height: 1.45;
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
@media (max-width: 479px) {
  .pareja {
    grid-template-columns: minmax(0, 1fr);
  }
}
</style>
