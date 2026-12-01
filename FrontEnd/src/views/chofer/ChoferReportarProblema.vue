<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import { AlertTriangle } from "lucide-vue-next";
import { choferService } from "@/services/choferService";
import { obtenerUbicacion } from "@/composables/useUbicacion";
import { cargarTiposIncidencia, esTipoPorEquipo, tiposActivos } from "@/utils/tiposIncidencia";
import { useUiStore } from "@/stores/uiStore";

// El chofer solo avisa: qué pasó y, si faltan o se dañaron equipos, cuáles. Qué hacer después
// (seguir con él o pasarlo a otro chofer) lo decide Transportación.
const route = useRoute();
const router = useRouter();
const ui = useUiStore();
const envioId = computed(() => Number(route.params.id));
const numero = computed(() => route.query.numero || "");

const cargando = ref(true);
const error = ref("");
const enviando = ref(false);
const equipos = ref([]);
const tipo = ref("");
const descripcion = ref("");
const afectados = reactive(new Set());

const porEquipo = computed(() => esTipoPorEquipo(tipo.value));
const listo = computed(
  () => tipo.value && descripcion.value.trim() && (!porEquipo.value || afectados.size > 0),
);

async function cargar() {
  error.value = "";
  try {
    const [{ data }] = await Promise.all([
      choferService.equiposDeEnvio(envioId.value),
      cargarTiposIncidencia({ chofer: true }),
    ]);
    equipos.value = data;
  } catch (e) {
    error.value = e.userMessage || "No fue posible abrir el envío.";
  } finally {
    cargando.value = false;
  }
}

function alternar(id) {
  if (afectados.has(id)) afectados.delete(id);
  else afectados.add(id);
}

async function enviar() {
  enviando.value = true;
  try {
    const ubicacion = await obtenerUbicacion();
    await choferService.reportarIncidencia(envioId.value, {
      tipo: tipo.value,
      descripcion: descripcion.value.trim(),
      envioEquipoIds: porEquipo.value ? [...afectados] : [],
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    ui.notify("Transportación fue notificada. Espera sus instrucciones.", "success");
    router.push("/chofer");
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible enviar el reporte.", "error");
  } finally {
    enviando.value = false;
  }
}

onMounted(cargar);
</script>

<template>
  <section>
    <div v-if="cargando" class="chofer-vacio">Abriendo el envío…</div>

    <template v-else-if="error">
      <p class="chofer-aviso">{{ error }}</p>
      <router-link to="/chofer" class="chofer-boton secundario">Volver a mis envíos</router-link>
    </template>

    <template v-else>
      <div class="chofer-card">
        <h2><AlertTriangle :size="18" /> Reportar un problema {{ numero }}</h2>
        <p style="margin: 0">
          Transportación recibe el aviso y te dirá si sigues o si otro chofer recoge el envío.
        </p>
      </div>

      <div class="chofer-card">
        <h2>¿Qué pasó?</h2>
        <div class="tipos">
          <button
            v-for="t in tiposActivos()"
            :key="t.codigo"
            type="button"
            class="tipo"
            :class="{ elegido: tipo === t.codigo }"
            @click="tipo = t.codigo"
          >
            {{ t.nombre }}
          </button>
        </div>
      </div>

      <div v-if="porEquipo" class="chofer-card">
        <h2>¿Qué equipos? ({{ afectados.size }})</h2>
        <label v-for="equipo in equipos" :key="equipo.envioEquipoId" class="chofer-fila equipo">
          <input
            type="checkbox"
            :checked="afectados.has(equipo.envioEquipoId)"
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

      <div class="chofer-card">
        <label for="descripcion"><h2>Cuéntalo</h2></label>
        <textarea
          id="descripcion"
          v-model="descripcion"
          rows="4"
          maxlength="2000"
          class="motivo"
          placeholder="Ej.: se pinchó una goma en Bonao, estoy esperando la grúa"
        />
      </div>

      <button
        type="button"
        class="chofer-boton peligro"
        :disabled="!listo || enviando"
        @click="enviar"
      >
        Avisar a Transportación
      </button>
      <router-link to="/chofer" class="chofer-boton secundario" style="margin-top: 10px"
        >Cancelar</router-link
      >
    </template>
  </section>
</template>

<style scoped>
.tipos {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  gap: 8px;
}
.tipo,
.detalle {
  overflow-wrap: anywhere;
}
.tipo {
  min-height: 48px;
  border: 1px solid var(--border);
  border-radius: 8px;
  background: #fff;
  font-size: 15px;
  cursor: pointer;
}
.tipo.elegido {
  border-color: #b4232a;
  background: #fdecec;
  font-weight: 600;
}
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
