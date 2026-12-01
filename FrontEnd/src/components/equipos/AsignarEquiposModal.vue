<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { RouterLink } from "vue-router";
import { X } from "lucide-vue-next";
import ModalCard from "@/components/common/ModalCard.vue";
import { equipoService } from "@/services/equipoService";
import { catalogoService } from "@/services/catalogoService";
import { useUiStore } from "@/stores/uiStore";
import { useReglasStore } from "@/stores/reglasStore";

/**
 * Asignar uno o varios equipos (que están en Tecnología) a una filial. El backend crea el envío
 * Tecnología → filial y lo devuelve. Lo usan la lista de equipos (varios) y la ficha (uno).
 *
 * `equipos`: [{ equipoId, numeroSerie, codigoActivo, marca, modelo, ubicacionAsignadaId,
 * ubicacionAsignadaNombre }]. Emite `asignado` con la respuesta del backend y `close`.
 */
const props = defineProps({
  open: { type: Boolean, default: false },
  equipos: { type: Array, default: () => [] },
});
const emit = defineEmits(["close", "asignado", "quitar"]);

const ui = useUiStore();
// Cuántos equipos admite una asignación: lo fija el superadministrador (Configuración › Límites de
// operación) y el servidor lo valida igual. Se avisa aquí para no llenar tickets en vano.
const reglas = useReglasStore().reglas;

// Igual que el backend: el ticket de GLPI es numérico, de 3 a 50 dígitos, y no puede ser todo
// ceros ("000" no es un ticket).
const TICKET = /^\d{3,50}$/;
const ticketValido = (valor) => TICKET.test(valor) && /[1-9]/.test(valor);
// El backend admite hasta 250 caracteres en el motivo.
const MOTIVO_MAX = 250;
const esFilial = (x) => x.tipo === 1 || x.tipo === "Filial";

const filiales = ref([]);
const cargandoFiliales = ref(false);
const filialId = ref("");
const motivo = ref("");
const tickets = ref({});
const intentado = ref(false);
const guardando = ref(false);
const resultado = ref(null);

async function cargarFiliales() {
  if (filiales.value.length || cargandoFiliales.value) return;
  cargandoFiliales.value = true;
  try {
    const ubicaciones = await catalogoService.allLocations();
    filiales.value = ubicaciones
      .filter((x) => esFilial(x) && x.activo !== false)
      .sort((a, b) => a.nombre.localeCompare(b.nombre, "es"));
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible cargar las filiales.", "error");
  } finally {
    cargandoFiliales.value = false;
  }
}

function reiniciar() {
  filialId.value = "";
  motivo.value = "";
  tickets.value = Object.fromEntries(props.equipos.map((x) => [x.equipoId, ""]));
  intentado.value = false;
  resultado.value = null;
}

watch(
  () => props.open,
  (abierto) => {
    if (abierto) {
      reiniciar();
      cargarFiliales();
    }
  },
);
onMounted(() => {
  if (props.open) {
    reiniciar();
    cargarFiliales();
  }
});

const filialElegida = computed(
  () => filiales.value.find((x) => x.ubicacionId === Number(filialId.value)) || null,
);

const identificacion = (x) =>
  [x.numeroSerie && `S/N ${x.numeroSerie}`, x.codigoActivo && `Activo ${x.codigoActivo}`]
    .filter(Boolean)
    .join(" · ") || `Equipo #${x.equipoId}`;

// Ya pertenece a otra filial distinta de la elegida: eso es una reasignación y pide motivo.
const reasignados = computed(() =>
  props.equipos.filter(
    (x) => x.ubicacionAsignadaId != null && x.ubicacionAsignadaId !== Number(filialId.value),
  ),
);
const pideMotivo = computed(() => Boolean(filialId.value) && reasignados.value.length > 0);

function errorTicket(equipoId) {
  const valor = (tickets.value[equipoId] || "").trim();
  if (!valor) return "El ticket es obligatorio.";
  if (!ticketValido(valor))
    return "El ticket debe ser numérico, de 3 a 50 dígitos, y no puede ser todo ceros.";
  const repetido = props.equipos.some(
    (x) => x.equipoId !== equipoId && (tickets.value[x.equipoId] || "").trim() === valor,
  );
  if (repetido) return "Cada equipo lleva su propio ticket; este está repetido.";
  return "";
}

const errores = computed(() => ({
  cantidad:
    props.equipos.length > reglas.maxEquiposPorAsignacion
      ? `Una asignación admite hasta ${reglas.maxEquiposPorAsignacion} equipos; quite ${props.equipos.length - reglas.maxEquiposPorAsignacion} de la lista.`
      : "",
  filial: filialId.value ? "" : "Escoja la filial.",
  motivo: pideMotivo.value && !motivo.value.trim() ? "Indique el motivo de la reasignación." : "",
  tickets: Object.fromEntries(props.equipos.map((x) => [x.equipoId, errorTicket(x.equipoId)])),
}));
const valido = computed(
  () =>
    !errores.value.cantidad &&
    !errores.value.filial &&
    !errores.value.motivo &&
    Object.values(errores.value.tickets).every((x) => !x),
);

async function guardar() {
  intentado.value = true;
  if (!valido.value || guardando.value) return;
  guardando.value = true;
  try {
    const respuesta = await equipoService.asignar({
      filialId: Number(filialId.value),
      motivo: pideMotivo.value ? motivo.value.trim() : null,
      equipos: props.equipos.map((x) => ({
        equipoId: x.equipoId,
        numeroTicket: tickets.value[x.equipoId].trim(),
      })),
    });
    const nombre = filialElegida.value?.nombre || "la filial";
    resultado.value = { ...respuesta, filialNombre: nombre, cantidad: props.equipos.length };
    ui.notify(`Asignados a ${nombre}. Envío ${respuesta?.numeroEnvio ?? ""} creado.`);
    emit("asignado", respuesta);
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible asignar los equipos.", "error");
  } finally {
    guardando.value = false;
  }
}

// Quitar un equipo de esta asignación: quien abrió el modal lo saca de su selección. Si era el
// último, no queda nada que asignar y el modal se cierra.
function quitar(equipoId) {
  const eraElUltimo = props.equipos.length <= 1;
  delete tickets.value[equipoId];
  emit("quitar", equipoId);
  if (eraElUltimo) emit("close");
}

// Tras asignar, quien abrió el modal vacía su selección con el modal aún abierto: el título usa
// el número guardado en el resultado.
const titulo = computed(() => {
  const n = resultado.value?.cantidad ?? props.equipos.length;
  return n === 1 ? "Asignar equipo a filial" : `Asignar ${n} equipos a filial`;
});
</script>

<template>
  <ModalCard :open="open" eyebrow="Inventario" :title="titulo" width="640px" @close="emit('close')">
    <div v-if="resultado" class="asignar-listo">
      <div class="flow-notice reverse">
        <strong
          >Asignados a {{ resultado.filialNombre }}. Envío
          {{ resultado.numeroEnvio }} creado.</strong
        >
        <span>Los equipos salen de Tecnología en ese envío hacia la filial.</span>
      </div>
      <RouterLink
        v-if="resultado.envioId"
        class="text-link"
        :to="`/envios/${resultado.envioId}`"
        @click="emit('close')"
        >Ver el envío {{ resultado.numeroEnvio }}</RouterLink
      >
    </div>

    <form v-else class="asignar-form" novalidate @submit.prevent="guardar">
      <div class="form-grid asignar-grid">
        <label class="span-2">
          <span>Filial</span>
          <select v-model="filialId" class="form-control" :disabled="cargandoFiliales">
            <option value="">
              {{ cargandoFiliales ? "Cargando filiales…" : "Escoja la filial" }}
            </option>
            <option v-for="f in filiales" :key="f.ubicacionId" :value="String(f.ubicacionId)">
              {{ f.nombre }}
            </option>
          </select>
          <small v-if="intentado && errores.filial" class="field-error">{{ errores.filial }}</small>
        </label>
      </div>

      <small v-if="errores.cantidad" class="field-error" role="alert">{{ errores.cantidad }}</small>
      <div class="asignar-equipos">
        <div v-for="x in equipos" :key="x.equipoId" class="asignar-fila">
          <div class="asignar-equipo">
            <strong>{{ x.marca }} {{ x.modelo }}</strong>
            <small>{{ identificacion(x) }}</small>
            <small v-if="x.ubicacionAsignadaNombre" class="asignar-actual"
              >Asignado a {{ x.ubicacionAsignadaNombre }}</small
            >
          </div>
          <label class="asignar-ticket">
            <span>Ticket</span>
            <input
              v-model="tickets[x.equipoId]"
              class="form-control"
              inputmode="numeric"
              maxlength="50"
              placeholder="Número de ticket"
            />
            <small v-if="intentado && errores.tickets[x.equipoId]" class="field-error">{{
              errores.tickets[x.equipoId]
            }}</small>
          </label>
          <!-- Con un solo equipo (la ficha) quitarlo equivale a cerrar: sobra la X. -->
          <button
            v-if="equipos.length > 1"
            class="table-action asignar-quitar"
            type="button"
            :title="`Quitar ${x.marca} ${x.modelo} de esta asignación`"
            :aria-label="`Quitar ${x.marca} ${x.modelo} de esta asignación`"
            :disabled="guardando"
            @click="quitar(x.equipoId)"
          >
            <X :size="16" />
          </button>
        </div>
      </div>

      <label v-if="pideMotivo" class="asignar-motivo">
        <span>Motivo de la reasignación</span>
        <textarea
          v-model="motivo"
          class="form-control"
          rows="3"
          :maxlength="MOTIVO_MAX"
          placeholder="Por qué pasa a otra filial"
        ></textarea>
        <small class="asignar-contador">{{ motivo.trim().length }}/{{ MOTIVO_MAX }}</small>
        <small class="form-hint"
          >{{
            reasignados.length === 1
              ? "Un equipo ya está"
              : `${reasignados.length} equipos ya están`
          }}
          asignado(s) a otra filial.</small
        >
        <small v-if="intentado && errores.motivo" class="field-error">{{ errores.motivo }}</small>
      </label>
    </form>

    <template #footer>
      <template v-if="resultado">
        <button class="btn btn-primary" type="button" @click="emit('close')">Cerrar</button>
      </template>
      <template v-else>
        <button class="btn btn-ghost" type="button" :disabled="guardando" @click="emit('close')">
          Cancelar
        </button>
        <button class="btn btn-primary" type="button" :disabled="guardando" @click="guardar">
          {{ guardando ? "Asignando…" : "Asignar" }}
        </button>
      </template>
    </template>
  </ModalCard>
</template>

<style scoped>
.asignar-form {
  display: flex;
  flex-direction: column;
  gap: 16px;
}
.asignar-grid {
  grid-template-columns: 1fr;
}
.asignar-equipos {
  display: flex;
  flex-direction: column;
  border: 1px solid var(--border);
  border-radius: 8px;
}
.asignar-fila {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
  padding: 10px 12px;
  border-bottom: 1px solid var(--border);
}
.asignar-fila:last-child {
  border-bottom: 0;
}
.asignar-quitar {
  flex: none;
  align-self: center;
}
.asignar-equipo {
  flex: 1;
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
  font-size: 13px;
  overflow-wrap: anywhere;
}
.asignar-equipo small,
.asignar-contador {
  color: var(--muted);
  font-size: 12px;
}
.asignar-contador {
  align-self: flex-end;
  font-weight: 400;
}
.asignar-ticket,
.asignar-motivo {
  display: flex;
  flex-direction: column;
  gap: 6px;
  font-size: 12px;
  font-weight: 600;
}
.asignar-ticket {
  flex: 0 0 210px;
}
.asignar-listo {
  display: flex;
  flex-direction: column;
  gap: 12px;
}
@media (max-width: 560px) {
  .asignar-fila {
    flex-direction: column;
  }
  .asignar-ticket {
    flex-basis: auto;
    width: 100%;
  }
}
</style>
