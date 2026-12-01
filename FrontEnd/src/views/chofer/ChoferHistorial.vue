<script setup>
import { onMounted, ref, watch } from "vue";
import { ArrowLeft } from "lucide-vue-next";
import { choferService } from "@/services/choferService";

// Lo que ya terminó para el chofer, por día. La pantalla principal solo muestra lo vigente.
const hoyLocal = () => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
};

const fecha = ref(hoyLocal());
const cargando = ref(true);
const error = ref("");
const items = ref([]);

const etiquetas = {
  Finalizada: { texto: "Entregado", tono: "ok" },
  Rechazada: { texto: "Rechazado", tono: "error" },
  Reemplazada: { texto: "Reasignado a otro chofer", tono: "neutro" },
  Vencida: { texto: "QR vencido", tono: "neutro" },
};

let consulta = 0;
async function cargar() {
  const esta = ++consulta;
  cargando.value = true;
  error.value = "";
  try {
    const { data } = await choferService.historial(fecha.value);
    if (esta === consulta) items.value = data;
  } catch (e) {
    if (esta === consulta) error.value = e.userMessage || "No fue posible cargar tu historial.";
  } finally {
    if (esta === consulta) cargando.value = false;
  }
}

const hora = (valor) =>
  new Date(valor).toLocaleTimeString("es-DO", { hour: "2-digit", minute: "2-digit" });

watch(fecha, cargar);
onMounted(cargar);
</script>

<template>
  <section>
    <router-link to="/chofer" class="chofer-boton secundario">
      <ArrowLeft :size="18" /> Volver a mis envíos
    </router-link>

    <div class="chofer-card" style="margin-top: 12px">
      <h2>Mi historial</h2>
      <label class="selector-fecha">
        Día
        <input v-model="fecha" type="date" :max="hoyLocal()" />
      </label>
    </div>

    <div v-if="cargando" class="chofer-vacio">Cargando…</div>
    <p v-else-if="error" class="chofer-aviso">{{ error }}</p>
    <div v-else-if="items.length" class="chofer-card">
      <div v-for="item in items" :key="`${item.envioId}-${item.fecha}`" class="chofer-fila">
        <div class="detalle">
          <strong>{{ item.numeroEnvio }}</strong>
          <small>{{ item.origen }} → {{ item.destino }} · {{ hora(item.fecha) }}</small>
          <small v-if="item.motivo">Motivo: {{ item.motivo }}</small>
        </div>
        <span class="etiqueta" :class="etiquetas[item.resultado]?.tono">
          {{ etiquetas[item.resultado]?.texto || item.resultado }}
        </span>
      </div>
    </div>
    <p v-else class="chofer-vacio">No tienes movimientos terminados ese día.</p>
  </section>
</template>

<style scoped>
.selector-fecha {
  display: grid;
  gap: 6px;
}
.selector-fecha input {
  min-height: 44px;
  padding: 0 10px;
  border: 1px solid var(--border);
  border-radius: 8px;
  font-size: 15px;
}
/* Un número, una filial o un motivo largos se parten en vez de empujar la fila. */
.detalle {
  overflow-wrap: anywhere;
}
.etiqueta {
  flex: none;
  padding: 3px 10px;
  border-radius: 999px;
  font-size: 13px;
  font-weight: 600;
}
.etiqueta.ok {
  background: #e7f6ee;
  color: #1a7f4b;
}
.etiqueta.error {
  background: #fdecea;
  color: #b42318;
}
.etiqueta.neutro {
  background: #eef1f4;
  color: var(--muted);
}
</style>
