<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { CheckCircle2, XCircle } from "lucide-vue-next";
import { choferService } from "@/services/choferService";
import { obtenerUbicacion } from "@/composables/useUbicacion";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { useUiStore } from "@/stores/uiStore";

const route = useRoute();
const router = useRouter();
const ui = useUiStore();
const token = computed(() => route.params.token);

const cargando = ref(true);
const enviando = ref(false);
const error = ref("");
const entrega = ref(null);
const marcados = reactive(new Set());
const rechazando = ref(false);
const motivo = ref("");

const pendiente = computed(() => entrega.value?.resultado === "Pendiente");
const todos = computed(
  () =>
    entrega.value &&
    entrega.value.equipos.length > 0 &&
    marcados.size === entrega.value.equipos.length,
);
const faltantes = computed(
  () => entrega.value?.equipos.filter((x) => !marcados.has(x.envioEquipoId)) ?? [],
);

const mensajeResultado = {
  Confirmada: "Ya confirmaste esta entrega. Los equipos están a tu cargo.",
  Rechazada: "Esta entrega fue rechazada. El envío volvió a quien lo entregó.",
  Reemplazada: "Esta entrega fue reasignada a otro chofer.",
  Vencida: "Este QR venció. Pide a quien entrega que genere uno nuevo.",
  Finalizada: "Esta entrega ya se completó.",
};

async function cargar() {
  error.value = "";
  try {
    // Las marcas de una carga anterior no valen: la lista de equipos pudo cambiar.
    marcados.clear();
    const { data } = await choferService.abrirEntrega(token.value, route.query.desde);
    entrega.value = data;
  } catch (e) {
    error.value = e.userMessage || "No fue posible abrir la entrega.";
  } finally {
    cargando.value = false;
  }
}

function alternar(id) {
  if (marcados.has(id)) marcados.delete(id);
  else marcados.add(id);
}

async function confirmar() {
  const ok = await confirmAction({
    title: "Confirmar que tienes los equipos",
    html: `<p>Desde este momento <strong>respondes tú</strong> por los ${entrega.value.equipos.length} equipo(s) del envío ${escapeHtml(entrega.value.numeroEnvio)}.</p>`,
    confirmText: "Sí, los tengo",
  });
  if (!ok) return;
  enviando.value = true;
  try {
    const ubicacion = await obtenerUbicacion();
    await choferService.confirmar(token.value, {
      envioEquipoIds: [...marcados],
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    ui.notify("Entrega confirmada. El envío está en tránsito contigo.", "success");
    router.push("/chofer");
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible confirmar la entrega.", "error");
    await cargar();
  } finally {
    enviando.value = false;
  }
}

async function rechazar() {
  if (!motivo.value.trim()) {
    ui.notify("Indica por qué no recibes el envío.", "error");
    return;
  }
  enviando.value = true;
  try {
    const ubicacion = await obtenerUbicacion();
    await choferService.rechazar(token.value, {
      motivo: motivo.value.trim(),
      envioEquipoIdsFaltantes: faltantes.value.map((x) => x.envioEquipoId),
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    ui.notify("Entrega rechazada. Quien entregó verá tu motivo.", "success");
    router.push("/chofer");
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible rechazar la entrega.", "error");
    // Pudo haberse procesado o reasignado entretanto: se muestra cómo quedó.
    rechazando.value = false;
    await cargar();
  } finally {
    enviando.value = false;
  }
}

onMounted(cargar);
// Atrás/adelante entre dos entregas reutiliza la pantalla: sin esto mostraba los equipos de la otra.
watch(token, () => {
  cargando.value = true;
  entrega.value = null;
  cargar();
});
</script>

<template>
  <section>
    <div v-if="cargando" class="chofer-vacio">Abriendo la entrega…</div>

    <template v-else-if="error">
      <p class="chofer-aviso">{{ error }}</p>
      <button type="button" class="chofer-boton" @click="cargar">Reintentar</button>
      <router-link to="/chofer" class="chofer-boton secundario">Volver a mis envíos</router-link>
    </template>

    <template v-else-if="entrega">
      <div class="chofer-card">
        <h2>Envío {{ entrega.numeroEnvio }}</h2>
        <div>
          De <strong>{{ entrega.origen }}</strong> a <strong>{{ entrega.destino }}</strong>
        </div>
      </div>

      <template v-if="!pendiente">
        <p class="chofer-aviso info">
          {{ mensajeResultado[entrega.resultado] ?? "Esta entrega ya no está pendiente." }}
        </p>
        <router-link to="/chofer" class="chofer-boton secundario">Volver a mis envíos</router-link>
      </template>

      <template v-else-if="!rechazando">
        <div class="chofer-card">
          <h2>Verifica cada equipo ({{ marcados.size }}/{{ entrega.equipos.length }})</h2>
          <label
            v-for="equipo in entrega.equipos"
            :key="equipo.envioEquipoId"
            class="chofer-fila equipo"
          >
            <input
              type="checkbox"
              :checked="marcados.has(equipo.envioEquipoId)"
              @change="alternar(equipo.envioEquipoId)"
            />
            <span class="detalle">
              <strong>{{ equipo.tipoEquipo }} · {{ equipo.marca }} {{ equipo.modelo }}</strong>
              <small
                >Activo {{ equipo.codigoActivo || "—" }} · Serie
                {{ equipo.numeroSerie || "—" }}</small
              >
            </span>
          </label>
        </div>
        <button
          type="button"
          class="chofer-boton"
          :disabled="!todos || enviando"
          @click="confirmar"
        >
          <CheckCircle2 :size="20" /> Confirmo que tengo los equipos
        </button>
        <p v-if="!todos" class="chofer-vacio">Marca todos los equipos para confirmar.</p>
        <button
          type="button"
          class="chofer-boton peligro"
          style="margin-top: 10px"
          :disabled="enviando"
          @click="rechazando = true"
        >
          <XCircle :size="20" /> Falta algo / Rechazar
        </button>
      </template>

      <template v-else>
        <div class="chofer-card">
          <h2>Rechazar la entrega</h2>
          <p v-if="faltantes.length">
            Equipos que <strong>no</strong> marcaste:
            {{ faltantes.map((x) => x.codigoActivo || x.numeroSerie).join(", ") }}
          </p>
          <label for="motivo">¿Por qué no recibes el envío?</label>
          <textarea id="motivo" v-model="motivo" rows="4" maxlength="2000" class="motivo" />
        </div>
        <button
          type="button"
          class="chofer-boton peligro"
          :disabled="enviando || !motivo.trim()"
          @click="rechazar"
        >
          Rechazar entrega
        </button>
        <button
          type="button"
          class="chofer-boton secundario"
          style="margin-top: 10px"
          :disabled="enviando"
          @click="rechazando = false"
        >
          Volver
        </button>
      </template>
    </template>
  </section>
</template>

<style scoped>
.equipo {
  cursor: pointer;
}
.equipo input {
  width: 26px;
  height: 26px;
  flex: none;
}
.motivo {
  width: 100%;
  margin-top: 6px;
  padding: 10px;
  border: 1px solid var(--border);
  border-radius: 8px;
  font-size: 15px;
}
</style>
