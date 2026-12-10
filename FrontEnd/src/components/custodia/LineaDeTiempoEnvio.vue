<script setup>
import { computed, onMounted, ref } from "vue";
import { MapPin } from "lucide-vue-next";
import { custodiaService } from "@/services/custodiaService";
import { colorEvento, enlaceMapa } from "@/utils/eventosCustodia";

// Todo lo que pasó con el envío, en orden: los cambios de estado y, entre ellos, los eventos de
// custodia (escaneos, confirmaciones, alertas). A igual hora va primero el estado.
// Con soloCustodia quedan solo los eventos: es lo que el Resumen del envío muestra junto a los
// equipos (los estados ya están en el Historial).
const props = defineProps({
  envioId: { type: [Number, String], required: true },
  soloCustodia: { type: Boolean, default: false },
  // Los pasos ya cargados por quien la usa (la ventana de un viaje en la ficha del equipo los trae
  // con el alcance del equipo). Con ellos no se pide nada al servidor.
  datos: { type: Array, default: null },
});

const cargando = ref(props.datos === null);
const error = ref("");
const cargados = ref([]);
const todos = computed(() => props.datos ?? cargados.value);
const items = computed(() =>
  props.soloCustodia ? todos.value.filter((x) => x.clase !== "ESTADO") : todos.value,
);

const fecha = (valor) =>
  new Date(valor).toLocaleString("es-DO", {
    day: "2-digit",
    month: "short",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });

async function cargar() {
  if (props.datos) return;
  cargando.value = true;
  error.value = "";
  try {
    const { data } = await custodiaService.lineaDeTiempo(props.envioId);
    cargados.value = data;
  } catch (e) {
    error.value = e.userMessage || "No fue posible cargar la línea de tiempo.";
  } finally {
    cargando.value = false;
  }
}

onMounted(cargar);
defineExpose({ cargar });
</script>

<template>
  <div v-if="cargando" class="page-loading">Cargando línea de tiempo…</div>
  <p v-else-if="error" class="linea-error">{{ error }}</p>
  <p v-else-if="!items.length" class="linea-vacia">
    {{
      soloCustodia
        ? "Todavía no hay eventos de custodia: aparecen cuando el envío se entrega a un chofer."
        : "Este envío todavía no tiene movimientos."
    }}
  </p>
  <ol v-else class="linea">
    <li
      v-for="(x, i) in items"
      :key="`${x.clase}-${x.codigo}-${i}`"
      :class="[x.clase === 'ESTADO' ? 'estado' : `evento ${colorEvento(x.codigo)}`]"
    >
      <span class="marca" aria-hidden="true" />
      <div class="contenido">
        <div class="cabecera">
          <strong>{{ x.titulo }}</strong>
          <span v-if="!soloCustodia" class="clase">{{
            x.clase === "ESTADO" ? "Estado" : "Custodia"
          }}</span>
        </div>
        <small class="meta">{{ fecha(x.fecha) }} · {{ x.usuario }}</small>
        <small v-if="x.nombreChofer" class="meta">Chofer: {{ x.nombreChofer }}</small>
        <small v-if="x.placaVehiculo" class="meta"
          >Vehículo: {{ x.placaVehiculo
          }}<template v-if="x.vehiculo"> · {{ x.vehiculo }}</template></small
        >
        <a v-if="enlaceMapa(x)" :href="enlaceMapa(x)" target="_blank" rel="noopener" class="mapa"
          ><MapPin :size="13" /> Ver en mapa</a
        >
        <p v-if="x.observaciones" class="obs">{{ x.observaciones }}</p>
      </div>
    </li>
  </ol>
</template>

<style scoped>
.linea {
  list-style: none;
  margin: 0;
  padding: 0;
}
.linea li {
  position: relative;
  display: flex;
  gap: 12px;
  padding: 0 0 16px 4px;
}
.linea li:not(:last-child)::before {
  content: "";
  position: absolute;
  left: 10px;
  top: 16px;
  bottom: 0;
  width: 2px;
  background: #dfe5ea;
}
.marca {
  flex: none;
  width: 14px;
  height: 14px;
  margin-top: 3px;
  border-radius: 50%;
  background: #3d5f70;
  border: 2px solid #fff;
  box-shadow: 0 0 0 1px #3d5f70;
}
.evento .marca {
  width: 10px;
  height: 10px;
  margin: 5px 2px 0;
  background: #8a99a6;
  box-shadow: none;
}
.evento.rojo .marca {
  background: #b4232a;
}
.evento.ambar .marca {
  background: #c27c0e;
}
.evento.verde .marca {
  background: #2f8a4c;
}
.contenido {
  flex: 1;
  min-width: 0;
}
.cabecera {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0 8px;
}
.contenido {
  overflow-wrap: anywhere;
}
.evento .cabecera strong {
  font-weight: 600;
}
.evento.rojo .cabecera strong {
  color: #8a1c22;
}
.clase {
  font-size: 12px;
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: #5f6e78;
}
.meta {
  color: #5b6779;
}
.meta {
  display: block;
}
.mapa {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  font-size: 13px;
}
.obs {
  margin: 4px 0 0;
  white-space: pre-line;
}
.linea-error {
  color: #8a1c22;
}
.linea-vacia {
  color: #5b6779;
}
</style>
