<script setup>
import { computed } from "vue";
import { RESULTADOS_EQUIPO } from "@/services/tramiteService";
import { MAX_CARACTERES_MOTIVO, useReglasStore } from "@/stores/reglasStore";

/**
 * Un equipo al recoger: Recibido, Incompleto, Dañado o Falta. Nada viene marcado: hay que mirar
 * cada equipo y tocar su resultado. Todo lo que no es Recibido pide escribir qué pasó (el servidor
 * exige del mínimo configurado a 500 caracteres, contados sin los espacios de los extremos).
 * Incompleto es "está, pero le falta algo" (la fuente, el cargador): se lleva igual. Falta es que
 * el equipo no está.
 */
const props = defineProps({
  equipo: { type: Object, required: true },
  resultado: { type: String, default: null },
  comentario: { type: String, default: "" },
});
const emit = defineEmits(["update:resultado", "update:comentario"]);

// La misma regla que usan las pantallas para habilitar "Confirmar": el mínimo lo fija el
// superadministrador (Configuración › Límites de operación).
const reglas = useReglasStore().reglas;
const pideComentario = computed(() => Boolean(props.resultado) && props.resultado !== "Recibido");
const comentarioCorto = computed(
  () => pideComentario.value && (props.comentario ?? "").trim().length < reglas.minCaracteresMotivo,
);
const idComentario = computed(() => `comentario-${props.equipo.envioEquipoId}`);
// Lo que se pregunta depende de lo marcado: a un incompleto se le pregunta qué le falta.
const PREGUNTAS = {
  Incompleto: { etiqueta: "¿Qué le falta?", ejemplo: "Ej.: la fuente, el cargador, el cable" },
  Danado: { etiqueta: "¿Qué daño tiene?", ejemplo: "Ej.: pantalla rota, golpe en la tapa" },
  Falta: { etiqueta: "¿Qué pasó con este equipo?", ejemplo: "Ej.: no estaba en el anaquel" },
};
const pregunta = computed(() => PREGUNTAS[props.resultado] ?? PREGUNTAS.Falta);
</script>

<template>
  <div class="verificacion" :class="{ pendiente: !resultado }">
    <div class="equipo">
      <strong>{{ equipo.tipoEquipo }}</strong>
      <small>Serial {{ equipo.serial || "—" }} · Etiqueta {{ equipo.etiqueta || "—" }}</small>
    </div>
    <div class="opciones" role="group" :aria-label="`Resultado de ${equipo.tipoEquipo}`">
      <button
        v-for="opcion in RESULTADOS_EQUIPO"
        :key="opcion.valor"
        type="button"
        class="opcion"
        :class="{
          elegida: resultado === opcion.valor,
          problema: opcion.valor === 'Falta' || opcion.valor === 'Danado',
          incompleto: opcion.valor === 'Incompleto',
        }"
        :aria-pressed="resultado === opcion.valor"
        @click="emit('update:resultado', opcion.valor)"
      >
        {{ opcion.texto }}
      </button>
    </div>
    <div v-if="pideComentario" class="comentario">
      <label :for="idComentario">{{ pregunta.etiqueta }}</label>
      <textarea
        :id="idComentario"
        :value="comentario"
        rows="2"
        :maxlength="MAX_CARACTERES_MOTIVO"
        :placeholder="pregunta.ejemplo"
        :aria-invalid="comentarioCorto"
        :aria-describedby="`${idComentario}-ayuda`"
        @input="emit('update:comentario', $event.target.value)"
      />
      <small :id="`${idComentario}-ayuda`" :class="{ falta: comentarioCorto }"
        >Escribe qué pasó (mínimo {{ reglas.minCaracteresMotivo }} caracteres)</small
      >
    </div>
  </div>
</template>

<style scoped>
.verificacion {
  padding: 12px 0;
  border-top: 1px solid var(--border);
}
.verificacion:first-of-type {
  border-top: 0;
}
.equipo strong {
  display: block;
  overflow-wrap: anywhere;
}
.equipo small {
  display: block;
  color: var(--muted);
  overflow-wrap: anywhere;
}
/* Cuatro opciones: 2 x 2 en el teléfono (cada una con su blanco táctil), en fila desde 480 px. */
.opciones {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 6px;
  margin-top: 8px;
}
.opcion {
  min-height: 44px;
  padding: 0 6px;
  border: 1px solid var(--primary);
  border-radius: 8px;
  background: #fff;
  color: var(--primary);
  font-size: 15px;
  font-weight: 600;
}
.opcion.problema {
  border-color: #b42318;
  color: #b42318;
}
.opcion.elegida {
  background: var(--primary);
  color: #fff;
}
.opcion.problema.elegida {
  background: #b42318;
  color: #fff;
}
/* Incompleto: el equipo viaja, no es tan grave como Falta o Dañado; usa el ámbar de los avisos. */
.opcion.incompleto {
  border-color: #7a4b00;
  color: #7a4b00;
}
.opcion.incompleto.elegida {
  background: #7a4b00;
  color: #fff;
}
@media (min-width: 560px) {
  .opciones {
    grid-template-columns: repeat(4, minmax(0, 1fr));
  }
}
.comentario {
  margin-top: 8px;
}
.comentario label {
  display: block;
  font-size: 14px;
  font-weight: 600;
}
.comentario textarea {
  width: 100%;
  margin-top: 4px;
  padding: 10px;
  border: 1px solid var(--border);
  border-radius: 8px;
  /* 16px: iOS no hace zoom al tocar el campo. */
  font-size: 16px;
  font-family: inherit;
}
.comentario small {
  display: block;
  margin-top: 2px;
  color: var(--muted);
}
.comentario small.falta {
  color: #b42318;
  font-weight: 600;
}
</style>
