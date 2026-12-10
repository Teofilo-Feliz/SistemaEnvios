<script setup>
import { ref, watch } from "vue";
import { Ticket } from "lucide-vue-next";
import ModalCard from "@/components/common/ModalCard.vue";
import LoadingSpinner from "@/components/common/LoadingSpinner.vue";
import LineaDeTiempoEnvio from "@/components/custodia/LineaDeTiempoEnvio.vue";
import { equipoService } from "@/services/equipoService";
import { etiquetaAccion, tonoAccion } from "@/utils/accionInventario";

// Cómo viajó UN equipo en un envío: el ticket, la nota con que salió, cómo lo recibieron, sus
// incidencias, qué se hizo con él en el inventario y el recorrido del envío. Es para diagnosticar
// el equipo desde su ficha sin abrir cada pantalla.
const props = defineProps({
  open: { type: Boolean, default: false },
  equipoId: { type: [Number, String], required: true },
  envioId: { type: [Number, String], default: null },
  // Dónde está el equipo hoy (dondeEstaEquipo de la ficha: { texto, detalle }) y si está
  // descartado. Es del equipo, no del viaje: la ficha ya lo tiene y se lo pasa.
  dondeEsta: { type: Object, default: null },
  descartado: { type: Boolean, default: false },
});
const emit = defineEmits(["close"]);

const cargando = ref(false);
const error = ref("");
const viaje = ref(null);

const fecha = (valor) =>
  valor
    ? new Date(valor).toLocaleString("es-DO", {
        day: "2-digit",
        month: "short",
        year: "numeric",
        hour: "2-digit",
        minute: "2-digit",
      })
    : "";

// La API manda el estado como texto; se acepta también el número (1-3).
const RECEPCION = {
  Pendiente: { texto: "Falta verificarlo", tono: "tone-neutral" },
  Verificado: { texto: "Llegó bien", tono: "tone-success" },
  VerificadoConIncidencia: { texto: "Llegó con incidencia", tono: "tone-warning" },
};
const recepcion = (estado) =>
  RECEPCION[typeof estado === "number" ? Object.keys(RECEPCION)[estado - 1] : estado] ?? {
    texto: String(estado ?? ""),
    tono: "tone-neutral",
  };

async function cargar() {
  if (props.envioId === null) return;
  cargando.value = true;
  error.value = "";
  viaje.value = null;
  try {
    const { data } = await equipoService.viaje(props.equipoId, props.envioId);
    viaje.value = data;
  } catch (e) {
    error.value = e.userMessage || "No fue posible cargar el viaje.";
  } finally {
    cargando.value = false;
  }
}

watch(
  () => [props.open, props.envioId],
  ([abierto]) => {
    if (abierto) cargar();
  },
);
</script>

<template>
  <ModalCard
    :open="open"
    :title="viaje ? viaje.numeroEnvio : 'Viaje del equipo'"
    eyebrow="Cómo viajó el equipo"
    width="560px"
    @close="emit('close')"
  >
    <LoadingSpinner v-if="cargando" />
    <p v-else-if="error" class="viaje-error">{{ error }}</p>
    <div v-else-if="viaje" class="viaje-detalle">
      <div class="viaje-cabeza">
        <p class="viaje-ruta">
          {{ viaje.origen }} <span aria-hidden="true">→</span> {{ viaje.destino }}
        </p>
        <span class="status-badge tone-primary">{{ viaje.estadoNombre }}</span>
      </div>
      <p class="viaje-meta">{{ fecha(viaje.fecha) }} · creado por {{ viaje.creadoPor }}</p>

      <dl class="viaje-resumen">
        <template v-if="dondeEsta">
          <dt>Hoy está</dt>
          <dd>
            <strong>{{ dondeEsta.texto }}</strong>
            <span v-if="descartado" class="status-badge tone-neutral">Descartado</span>
            <span v-if="dondeEsta.detalle" class="viaje-nota">{{ dondeEsta.detalle }}</span>
          </dd>
        </template>

        <dt>Ticket</dt>
        <dd>
          <span class="viaje-ticket">
            <Ticket :size="13" aria-hidden="true" /><strong>{{ viaje.ticket.numero }}</strong>
          </span>
          <span class="viaje-suave">{{
            viaje.ticket.esAperturaDeCaso
              ? "abre el caso"
              : `heredado de ${viaje.ticket.abiertoEnEnvio}`
          }}</span>
          <span v-if="!viaje.ticket.validadoEnGlpi" class="status-badge tone-warning"
            >Sin validar en GLPI</span
          >
          <span v-if="viaje.ticket.motivoRechazo" class="viaje-nota"
            >GLPI lo rechazó: {{ viaje.ticket.motivoRechazo }}</span
          >
        </dd>

        <template v-if="viaje.ticket.solicitante">
          <dt>Solicitó</dt>
          <dd>{{ viaje.ticket.solicitante }}</dd>
        </template>

        <dt>Caso</dt>
        <dd v-if="viaje.ticket.fechaCierreCaso">
          Cerrado el {{ fecha(viaje.ticket.fechaCierreCaso) }}
          <span v-if="viaje.ticket.motivoCierreCaso" class="viaje-nota">{{
            viaje.ticket.motivoCierreCaso
          }}</span>
        </dd>
        <dd v-else>Abierto</dd>

        <dt>Salió con</dt>
        <dd>{{ viaje.observaciones || "Sin nota." }}</dd>

        <dt>Llegó</dt>
        <dd v-if="viaje.recepcion">
          <span class="status-badge" :class="recepcion(viaje.recepcion.estado).tono">{{
            recepcion(viaje.recepcion.estado).texto
          }}</span>
          <span
            v-if="viaje.recepcion.verificadoPor || viaje.recepcion.fechaVerificacion"
            class="viaje-suave"
          >
            {{
              [viaje.recepcion.verificadoPor, fecha(viaje.recepcion.fechaVerificacion)]
                .filter(Boolean)
                .join(" · ")
            }}
          </span>
          <span v-if="viaje.recepcion.tecnico" class="viaje-nota"
            >Técnico: {{ viaje.recepcion.tecnico }}</span
          >
          <span v-if="viaje.recepcion.observaciones" class="viaje-nota">{{
            viaje.recepcion.observaciones
          }}</span>
        </dd>
        <dd v-else class="viaje-suave">Todavía no se ha recibido.</dd>
      </dl>

      <section v-if="viaje.incidencias.length" class="viaje-bloque">
        <h3>Incidencias de este equipo</h3>
        <ul class="viaje-lista">
          <li v-for="(x, i) in viaje.incidencias" :key="i">
            <div class="viaje-fila">
              <span v-if="x.tipoNombre || x.tipo" class="status-badge tone-warning">{{
                x.tipoNombre || x.tipo
              }}</span>
              <small class="viaje-suave">{{ x.usuario }} · {{ fecha(x.fecha) }}</small>
            </div>
            <p>{{ x.descripcion }}</p>
          </li>
        </ul>
      </section>

      <section v-if="viaje.movimientos.length" class="viaje-bloque">
        <h3>Después del viaje</h3>
        <ul class="viaje-lista">
          <li v-for="(m, i) in viaje.movimientos" :key="i">
            <div class="viaje-fila">
              <span class="status-badge" :class="tonoAccion(m.accion)">{{
                etiquetaAccion(m.accion)
              }}</span>
              <small class="viaje-suave">{{ m.usuario }} · {{ fecha(m.fecha) }}</small>
            </div>
            <p v-if="m.anterior || m.nueva || m.numeroEnvio">
              <template v-if="m.anterior || m.nueva"
                >{{ m.anterior || "Sin filial" }} <span aria-hidden="true">→</span>
                {{ m.nueva || "Sin filial" }}</template
              >
              <span v-if="m.numeroEnvio" class="viaje-suave"> · envío {{ m.numeroEnvio }}</span>
            </p>
            <p v-if="m.motivo" class="viaje-suave">{{ m.motivo }}</p>
          </li>
        </ul>
      </section>

      <p v-if="!viaje.incidencias.length && !viaje.movimientos.length" class="viaje-sin-novedad">
        Sin incidencias ni cambios de inventario en este viaje.
      </p>

      <details class="viaje-recorrido">
        <summary>
          Recorrido del envío
          <span class="viaje-suave">· {{ viaje.recorrido.length }} pasos</span>
        </summary>
        <LineaDeTiempoEnvio :envio-id="viaje.envioId" :datos="viaje.recorrido" />
      </details>
    </div>

    <template #footer>
      <RouterLink
        v-if="viaje"
        class="btn btn-secondary"
        :to="`/envios/${viaje.envioId}`"
        @click="emit('close')"
        >Abrir el envío</RouterLink
      >
      <button type="button" class="btn btn-primary" @click="emit('close')">Cerrar</button>
    </template>
  </ModalCard>
</template>

<style scoped>
.viaje-cabeza {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px 10px;
}
.viaje-ruta {
  margin: 0;
  font-size: 15px;
  font-weight: 600;
}
.viaje-meta {
  margin: 3px 0 0;
  color: var(--muted);
  font-size: 13px;
}
.viaje-suave {
  color: var(--muted);
}
/* El resumen: etiqueta a la izquierda y dato a la derecha, todo en un solo bloque. */
.viaje-resumen {
  display: grid;
  grid-template-columns: 88px minmax(0, 1fr);
  gap: 9px 14px;
  margin: 14px 0 0;
  padding: 13px 14px;
  border: 1px solid var(--border);
  border-radius: 9px;
  background: #fafbfd;
  font-size: 13.5px;
}
.viaje-resumen dt {
  color: var(--muted);
  font-size: 13px;
}
.viaje-resumen dd {
  margin: 0;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 8px;
  overflow-wrap: anywhere;
}
.viaje-ticket {
  display: inline-flex;
  align-items: center;
  gap: 5px;
}
.viaje-nota {
  flex-basis: 100%;
  color: var(--muted);
  white-space: pre-line;
}
.viaje-bloque {
  margin-top: 14px;
}
.viaje-bloque h3 {
  margin: 0 0 6px;
  font-size: 13.5px;
  font-weight: 700;
}
.viaje-lista {
  list-style: none;
  margin: 0;
  padding: 0;
}
.viaje-lista li {
  padding: 8px 0 8px 12px;
  border-left: 2px solid var(--border);
}
.viaje-lista li + li {
  margin-top: 4px;
}
.viaje-fila {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 8px;
}
.viaje-lista p {
  margin: 4px 0 0;
  font-size: 13.5px;
  overflow-wrap: anywhere;
  white-space: pre-line;
}
.viaje-sin-novedad {
  margin: 12px 0 0;
  color: var(--muted);
  font-size: 13px;
}
.viaje-recorrido {
  margin-top: 14px;
  border-top: 1px solid var(--border);
  padding-top: 10px;
}
.viaje-recorrido summary {
  cursor: pointer;
  font-size: 13.5px;
  font-weight: 700;
  padding: 4px 0;
}
.viaje-recorrido summary:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
  border-radius: 4px;
}
.viaje-recorrido[open] summary {
  margin-bottom: 10px;
}
.viaje-error {
  color: #8a1c22;
}
@media (max-width: 480px) {
  .viaje-resumen {
    grid-template-columns: 1fr;
    gap: 2px;
  }
  .viaje-resumen dd {
    margin-bottom: 8px;
  }
}
</style>
