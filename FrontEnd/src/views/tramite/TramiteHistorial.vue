<script setup>
import { onMounted, ref, watch } from "vue";
import { ArrowLeft } from "lucide-vue-next";
import { tramiteService } from "@/services/tramiteService";
import { useReglasStore } from "@/stores/reglasStore";

// Lo que el usuario recogió y entregó, por día en hora de República Dominicana. El servidor
// agrupa los días; aquí solo se elige el rango (por defecto, los últimos días que fija el
// superadministrador en Configuración › Límites de operación, contando hoy).
const ZONA_RD = "America/Santo_Domingo";

/** aaaa-mm-dd de hoy (o de hace `dias` días) en hora RD, para los <input type="date">. */
const diaRd = (dias = 0) => {
  const d = new Date(Date.now() - dias * 86_400_000);
  // en-CA formatea como aaaa-mm-dd.
  return d.toLocaleDateString("en-CA", { timeZone: ZONA_RD });
};

const hoy = diaRd();
const desde = ref(diaRd(useReglasStore().reglas.diasHistorialPorDefecto - 1));
const hasta = ref(hoy);
const cargando = ref(true);
const error = ref("");
const dias = ref([]);

const acciones = {
  RECOGIDO: { texto: "Recogido", tono: "neutro" },
  ENTREGADO: { texto: "Entregado", tono: "ok" },
  ENTREGADO_EN_NOMBRE: { texto: "Entregado en nombre de…", tono: "ok" },
};

let consulta = 0;
async function cargar() {
  const esta = ++consulta;
  error.value = "";
  if (desde.value && hasta.value && desde.value > hasta.value) {
    error.value = "La fecha «Desde» no puede ser posterior a «Hasta».";
    dias.value = [];
    cargando.value = false;
    return;
  }
  cargando.value = true;
  try {
    const { data } = await tramiteService.obtenerHistorial(desde.value, hasta.value);
    if (esta === consulta) dias.value = data.dias ?? [];
  } catch (e) {
    // El mensaje del servidor tal cual (p. ej. el límite de días del rango).
    if (esta === consulta) {
      error.value = e.userMessage || "No fue posible cargar tu historial.";
      dias.value = [];
    }
  } finally {
    if (esta === consulta) cargando.value = false;
  }
}

/** El día llega como aaaa-mm-dd (ya en hora RD): se arma como fecha local para no correrlo. */
const tituloDia = (valor) => {
  const [a, m, d] = String(valor).split("-").map(Number);
  const texto = new Date(a, m - 1, d).toLocaleDateString("es-DO", {
    weekday: "long",
    day: "numeric",
    month: "long",
    year: "numeric",
  });
  return texto.charAt(0).toUpperCase() + texto.slice(1);
};

/** La hora del movimiento llega en UTC; se muestra en hora RD. */
const hora = (valor) =>
  new Date(valor).toLocaleTimeString("es-DO", {
    hour: "2-digit",
    minute: "2-digit",
    timeZone: ZONA_RD,
  });

watch([desde, hasta], cargar);
onMounted(cargar);
</script>

<template>
  <!-- PC: el regreso y las fechas en una fila, los días en rejilla (pantalla-tramite.css). -->
  <section class="tramite-historial">
    <div class="tramite-filtros tramite-columna">
      <router-link to="/tramite" class="chofer-boton secundario">
        <ArrowLeft :size="18" /> Volver al inicio
      </router-link>

      <div class="chofer-card">
        <h2>Mi historial</h2>
        <div class="rango">
          <label class="selector-fecha">
            Desde
            <input v-model="desde" type="date" :max="hasta || hoy" />
          </label>
          <label class="selector-fecha">
            Hasta
            <input v-model="hasta" type="date" :min="desde" :max="hoy" />
          </label>
        </div>
      </div>
    </div>

    <div v-if="cargando" class="chofer-vacio">Cargando…</div>
    <p v-else-if="error" class="chofer-aviso">{{ error }}</p>
    <div v-else-if="dias.length" class="tramite-dias">
      <div v-for="dia in dias" :key="dia.fecha" class="chofer-card">
        <h2>{{ tituloDia(dia.fecha) }}</h2>
        <div
          v-for="(mov, i) in dia.movimientos"
          :key="`${mov.numeroEnvio}-${mov.accion}-${mov.fecha}-${i}`"
          class="chofer-fila"
        >
          <div class="detalle">
            <strong>{{ mov.numeroEnvio }}</strong>
            <small>{{ mov.filial }} · {{ hora(mov.fecha) }}</small>
            <small>{{ mov.equipos }} equipo(s)</small>
          </div>
          <span class="etiqueta" :class="acciones[mov.accion]?.tono">
            {{ acciones[mov.accion]?.texto || mov.accion }}
          </span>
        </div>
      </div>
    </div>
    <p v-else class="chofer-vacio">No tienes movimientos en esas fechas.</p>
  </section>
</template>

<style scoped>
.rango {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 10px;
}
.selector-fecha {
  display: grid;
  gap: 6px;
  min-width: 0;
}
.selector-fecha input {
  width: 100%;
  min-width: 0;
  min-height: 44px;
  padding: 0 8px;
  border: 1px solid var(--border);
  border-radius: 8px;
  /* 16px: iOS no hace zoom al tocar el campo. */
  font-size: 16px;
}
.detalle {
  overflow-wrap: anywhere;
}
.etiqueta {
  flex: none;
  max-width: 45%;
  padding: 3px 10px;
  border-radius: 999px;
  font-size: 13px;
  font-weight: 600;
  text-align: center;
}
.etiqueta.ok {
  background: #e7f6ee;
  color: #1a7f4b;
}
.etiqueta.neutro {
  background: #eef1f4;
  color: var(--muted);
}
</style>
