<script setup>
import { computed, reactive, ref, watch } from "vue";
import { Plus, Search } from "lucide-vue-next";
import ShipmentEquipmentTable from "./ShipmentEquipmentTable.vue";
import { glpiNoResponde, glpiService } from "@/services/glpiService";
import { filtrarCodigoActivo } from "@/utils/documento";

const props = defineProps({
  item: Object,
  equipments: Array,
  types: Array,
  registeredEquipment: Array,
  /**
   * Saliendo de Tecnología el equipo manda sobre el ticket, no al revés: se elige del inventario
   * y, si arrastra un caso abierto, trae su número. Por eso aquí no hay paso previo de búsqueda.
   */
  origenEsTecnologia: Boolean,
  /** Filial destino, para nombrar el grupo de equipos que tienen que volver ahí. */
  nombreFilialDestino: String,
  /**
   * Ya llegó la lista de equipos del origen elegido. Sin esto, mientras carga, la lista vacía
   * diría que la filial no tiene equipos.
   */
  inventarioCargado: Boolean,
});
const emit = defineEmits(["add", "remove", "edit"]);
const errors = reactive({
  existingId: "",
  ticket: "",
});

/**
 * Desde una filial solo se envían equipos que Tecnología le asignó y que están ahí: nadie
 * registra equipos desde el envío. Si no hay ninguno, el formulario no tiene nada que ofrecer.
 */
const avisoSinEquiposFilial = computed(() => {
  if (props.origenEsTecnologia || !props.inventarioCargado) return "";
  if ((props.registeredEquipment || []).length) return "";
  // La lista no trae lo agregado al envío: vacía puede significar que ya está todo aquí.
  return (props.equipments || []).length
    ? "Los equipos disponibles de esta filial ya están en este envío."
    : "Esta filial no tiene equipos disponibles para enviar. Tecnología asigna los equipos.";
});

const avisoInventario = computed(() => {
  if (!props.origenEsTecnologia || (props.registeredEquipment || []).length) return "";
  // La lista ya no trae lo agregado al envío: vacía puede significar que ya está todo aquí.
  if (props.nombreFilialDestino && (props.equipments || []).length)
    return `Los equipos de ${props.nombreFilialDestino} que esperaban ya están en este envío.`;
  return props.nombreFilialDestino
    ? `Tecnología no tiene equipos de ${props.nombreFilialDestino} esperando.`
    : "Elige la filial destino para ver sus equipos.";
});

/**
 * El ticket va en la etiqueta porque es como la filial llama al equipo. Sin él, dos máquinas del
 * mismo modelo solo se distinguen por el serial, que nadie se sabe de memoria.
 */
function describirEquipo(equipo) {
  const identidad = equipo.numeroSerie || equipo.codigoActivo || `Equipo #${equipo.equipoId}`;
  const maquina = [equipo.marca, equipo.modelo].filter(Boolean).join(" ");
  return `${identidad} · ${maquina}${equipo.numeroTicket ? ` · ticket ${equipo.numeroTicket}` : ""}`;
}

const buscando = ref(false);
const avisoTicket = ref("");
// El formulario del equipo no existe hasta que el ticket se busca. Es lo que hace imposible que
// queden datos de un ticket pegados a otro: si el número cambia, esto vuelve a false y no hay
// campos que limpiar.
const camposVisibles = ref(false);
// El ticket que ya se comprobó contra la mesa de ayuda, para no repetir la consulta.
const ticketValidado = ref("");
// La mesa de ayuda dio el serial del equipo del ticket: esa máquina es la que viaja, y elegir
// otra del combo lo contradiría. El padre la busca entre los equipos de la filial.
const equipoLoDecideGlpi = ref(false);

const CAMPOS_DEL_EQUIPO = ["typeId", "brand", "model", "serial", "assetCode"];

const puedeBuscar = computed(
  () => !buscando.value && String(props.item.ticket || "").trim().length >= 3,
);

// El equipo del ticket no está entre los que esta filial puede enviar.
const equipoDelTicketFuera = computed(() => equipoLoDecideGlpi.value && !props.item.existingId);

// Desde Tecnología, un equipo sin caso abierto no trae ticket: hay que escribirlo.
const pideTicket = computed(
  () => props.origenEsTecnologia && Boolean(props.item.existingId) && !props.item.ticketHeredado,
);

// Un ticket heredado ya trae su equipo decidido, y desde Tecnología el formulario empieza
// abierto: en los dos casos no hay nada que buscar en la mesa de ayuda.
watch(
  [() => props.item.ticketHeredado, () => props.origenEsTecnologia],
  ([heredado, desdeTecnologia]) => {
    if (heredado || desdeTecnologia) camposVisibles.value = true;
  },
  { immediate: true },
);

watch(
  () => props.item.ticket,
  () => {
    errors.ticket = "";
    if (props.item.ticketHeredado || props.origenEsTecnologia) return;
    camposVisibles.value = false;
    ticketValidado.value = "";
    avisoTicket.value = "";
    equipoLoDecideGlpi.value = false;
    vaciarEquipo();
  },
);

watch(
  () => props.item.existingId,
  () => (errors.existingId = ""),
);

/**
 * Borra los datos del equipo al cambiar de ticket.
 *
 * Cerrar el formulario no bastaba: los valores seguían en el objeto, escondidos. Si el ticket
 * nuevo no traía equipo —o lo traía con algún campo vacío— reaparecían los del anterior, y nada
 * en pantalla decía que ese serial era de otra máquina.
 */
function vaciarEquipo() {
  for (const campo of CAMPOS_DEL_EQUIPO) props.item[campo] = "";
  props.item.equipoDeGlpi = false;
  // La observación no se toca: es texto de la persona, no dato del ticket, y borrarla porque
  // corrigió un dígito le haría reescribirla.
  props.item.existingId = "";
  Object.keys(errors).forEach((campo) => (errors[campo] = ""));
}

function alEscribirTicket(evento) {
  const limpio = filtrarCodigoActivo(evento.target.value);
  props.item.ticket = limpio;
  evento.target.value = limpio;
}

/**
 * Busca el equipo del ticket y abre el formulario.
 *
 * Los campos se despliegan aunque la mesa de ayuda no devuelva nada: un ticket sin activo asociado
 * es un caso legítimo y la persona escoge el equipo de la filial. Lo que no abre el formulario es
 * un ticket rechazado —inexistente, o con varios equipos— porque entonces no hay envío posible con
 * él y llenar la forma sería trabajo perdido.
 */
async function buscarEquipo() {
  const ticket = String(props.item.ticket || "").trim();
  errors.ticket = "";
  avisoTicket.value = "";

  buscando.value = true;
  try {
    const { data } = await glpiService.equipoDeTicket(ticket);
    ticketValidado.value = ticket;
    const equipo = data?.equipo;

    if (!equipo) {
      avisoTicket.value = "El ticket no tiene equipo en la mesa de ayuda. Escoge el equipo.";
      camposVisibles.value = true;
      return;
    }

    if (equipo.serial) {
      // El padre lo reconoce por el serial entre los equipos de la filial y lo deja elegido.
      props.item.serial = equipo.serial;
      props.item.equipoDeGlpi = true;
      equipoLoDecideGlpi.value = true;
    }

    avisoTicket.value = equipo.yaEstaEnOtroEnvio
      ? `${equipo.nombre || "El equipo"} ya viaja en otro envío activo y no se puede agregar aquí.`
      : `Equipo según la mesa de ayuda${equipo.nombre ? `: ${equipo.nombre}` : ""}.`;
    camposVisibles.value = true;
  } catch (error) {
    // GLPI caído no bloquea: el servidor aplica la misma política al guardar, y frenar aquí
    // dejaría a todas las filiales sin poder crear envíos.
    if (glpiNoResponde(error)) {
      avisoTicket.value =
        "El sistema gestor de tickets no responde. Por favor, comuníquese con Tecnología. " +
        "Mientras tanto, puede escoger el equipo.";
      camposVisibles.value = true;
      // Ya se sabe que GLPI no responde: "Agregar" no vuelve a preguntarle. Antes lo hacía y la
      // persona esperaba el tope de tiempo dos veces por el mismo ticket.
      ticketValidado.value = ticket;
      return;
    }
    errors.ticket = error.userMessage || "No se pudo consultar el ticket en la mesa de ayuda.";
  } finally {
    buscando.value = false;
  }
}

async function validateAndAdd() {
  errors.existingId = props.item.existingId
    ? ""
    : equipoDelTicketFuera.value
      ? "El equipo de este ticket no está entre los equipos disponibles de la filial."
      : "Escoge un equipo de la filial.";
  // Un ticket heredado no se valida ni se comprueba contra los ya usados: repetirlo es
  // exactamente lo que se busca, porque pertenece al caso y no a este viaje.
  errors.ticket = props.item.ticketHeredado
    ? ""
    : !props.item.ticket
      ? "El número de ticket es obligatorio."
      : !/^\d+$/.test(props.item.ticket)
        ? "El número de ticket solo permite caracteres numéricos."
        : props.item.ticket.length < 3
          ? "El número de ticket debe tener al menos 3 dígitos."
          : // "0" o "000" son dígitos y del largo pedido, pero en la mesa de ayuda no existe el
            // caso cero. Se mira dígito a dígito porque el campo admite hasta 50 y ese número
            // desborda cualquier entero. Los ceros a la izquierda sí valen: "007" es el ticket 7.
            !/[1-9]/.test(props.item.ticket)
            ? "El número de ticket debe ser mayor que cero."
            : props.equipments.some(
                  (equipment) =>
                    equipment.ticket === props.item.ticket && equipment.id !== props.item.id,
                )
              ? "Este número de ticket ya fue agregado."
              : "";
  if (Object.values(errors).some(Boolean)) return;

  // El ticket se comprueba una sola vez. Si vino de "Buscar equipo" ya está validado; si no
  // -saliendo de Tecnología no hay ese paso- se comprueba aquí, para no dejar que un ticket
  // inexistente o de varios equipos llegue hasta el guardado del envío completo.
  const ticket = String(props.item.ticket || "").trim();
  if (!props.item.ticketHeredado && ticket !== ticketValidado.value) {
    buscando.value = true;
    try {
      await glpiService.equipoDeTicket(ticket);
      ticketValidado.value = ticket;
    } catch (error) {
      // GLPI caído no bloquea: el servidor aplica la misma política al guardar.
      if (!glpiNoResponde(error)) {
        errors.ticket = error.userMessage || "No se pudo validar el número de ticket.";
        return;
      }
      ticketValidado.value = ticket;
    } finally {
      buscando.value = false;
    }
  }

  emit("add");
}
</script>

<template>
  <div class="equipment-form compact-equipment-form">
    <p v-if="avisoSinEquiposFilial" class="field-hint equipment-sin-inventario">
      {{ avisoSinEquiposFilial }}
    </p>
    <template v-else>
      <label class="equipment-ticket"
        >Ticket *<input
          :value="item.ticket"
          class="form-control"
          :readonly="item.ticketHeredado"
          :class="{ 'input-heredado': item.ticketHeredado }"
          inputmode="numeric"
          pattern="[0-9]*"
          placeholder="Solo números"
          @input="alEscribirTicket"
          @keyup.enter="
            !origenEsTecnologia && !item.ticketHeredado && puedeBuscar && buscarEquipo()
          "
        /><small v-if="item.ticketHeredado" class="field-hint"
          >Heredado del caso abierto{{ item.ticketFilial ? ` de ${item.ticketFilial}` : "" }}. No
          se modifica.</small
        ><small v-else-if="errors.ticket" class="field-error">{{ errors.ticket }}</small
        ><small v-else-if="avisoTicket" class="field-hint">{{ avisoTicket }}</small
        ><small v-else-if="pideTicket" class="field-hint"
          >El equipo no tiene caso abierto: escribe el ticket.</small
        ></label
      >
      <button
        v-if="!item.ticketHeredado && !origenEsTecnologia"
        class="btn btn-secondary equipment-search-button"
        type="button"
        :disabled="!puedeBuscar"
        @click="buscarEquipo"
      >
        <Search :size="15" /> {{ buscando ? "Buscando…" : "Buscar equipo" }}
      </button>

      <template v-if="camposVisibles">
        <label class="equipment-existing"
          >Equipo *<select
            v-model="item.existingId"
            class="form-control"
            :disabled="equipoLoDecideGlpi"
            :class="{ 'input-heredado': equipoLoDecideGlpi }"
          >
            <option value="" disabled>Escoge un equipo de la filial</option>
            <option
              v-for="equipo in registeredEquipment"
              :key="equipo.equipoId"
              :value="equipo.equipoId"
            >
              {{ describirEquipo(equipo) }}
            </option></select
          ><small v-if="errors.existingId" class="field-error">{{ errors.existingId }}</small
          ><small v-else-if="equipoDelTicketFuera" class="field-error"
            >El equipo de este ticket no está entre los equipos disponibles de la filial.</small
          ><small v-else-if="avisoInventario" class="field-hint">{{
            avisoInventario
          }}</small></label
        >
        <!-- Los datos son los del equipo elegido: se muestran, no se escriben. -->
        <label
          >Tipo<select v-model="item.typeId" class="form-control input-heredado" disabled>
            <option value=""></option>
            <option v-for="type in types" :key="type.tipoEquipoId" :value="type.tipoEquipoId">
              {{ type.nombre }}
            </option>
          </select></label
        >
        <label>Marca<input :value="item.brand" class="form-control input-heredado" readonly /></label>
        <label
          >Modelo<input :value="item.model" class="form-control input-heredado" readonly
        /></label>
        <label
          >Serial<input :value="item.serial" class="form-control input-heredado" readonly
        /></label>
        <label
          >Código activo<input :value="item.assetCode" class="form-control input-heredado" readonly
        /></label>
        <label class="equipment-notes"
          >Observación<input
            v-model.trim="item.notes"
            class="form-control"
            placeholder="Observación"
        /></label>
        <button class="btn btn-secondary equipment-add-button" type="button" @click="validateAndAdd">
          <Plus :size="15" /> Agregar
        </button>
      </template>
    </template>
  </div>
  <ShipmentEquipmentTable
    :equipments="equipments"
    @remove="emit('remove', $event)"
    @edit="emit('edit', $event)"
  />
</template>

<style scoped>
/* El ticket abre el formulario, así que va solo en su fila con el botón al lado. */
.equipment-ticket {
  grid-column: span 2;
}
/* En una línea: partido en dos ("Buscar / equipo") quedaba más alto que el campo del ticket. */
.equipment-search-button {
  align-self: end;
  white-space: nowrap;
}
.equipment-sin-inventario {
  grid-column: 1 / -1;
  margin: 0;
}
</style>
