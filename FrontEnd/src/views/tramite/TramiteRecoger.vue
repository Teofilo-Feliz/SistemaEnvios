<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import { ArrowLeft, CheckCircle2 } from "lucide-vue-next";
import { tramiteService } from "@/services/tramiteService";
import { obtenerUbicacion } from "@/composables/useUbicacion";
import { confirmAction } from "@/utils/confirm";
import { useUiStore } from "@/stores/uiStore";
import { useReglasStore } from "@/stores/reglasStore";
import EquipoVerificacionFila from "@/components/tramite/EquipoVerificacionFila.vue";
import "@/assets/styles/verificacion-columnas.css";

const route = useRoute();
const router = useRouter();
const ui = useUiStore();

/** Los envíos elegidos en el inicio llegan como ?envios=1,2,3. */
const pedidos = computed(() =>
  String(route.query.envios ?? "")
    .split(",")
    .map((x) => Number.parseInt(x, 10))
    .filter((x) => Number.isInteger(x) && x > 0),
);

const cargando = ref(true);
const enviando = ref(false);
const error = ref("");
const fallaCarga = ref(false);
const envios = ref([]);
const resumen = ref(null);
// Lo verificado, por equipo: { resultado, comentario }. Vive fuera de la lista de envíos para
// que un error de red o una recarga no lo borre: se reintenta sin volver a tocar cada equipo.
const verificacion = reactive({});

const equipos = computed(() => envios.value.flatMap((x) => x.equipos));
const verificados = computed(() => equipos.value.filter((x) => estado(x).resultado).length);
// El mínimo lo fija el superadministrador (Configuración › Límites de operación).
const reglas = useReglasStore().reglas;
const comentarioValido = (v) =>
  v.resultado === "Recibido" || v.comentario.trim().length >= reglas.minCaracteresMotivo;
// Un envío puede no traer equipos que verificar (Transportación reportó todos como faltantes): se
// recoge igual, así que basta con que haya algún envío y que lo que sí hay esté verificado.
const listo = computed(
  () =>
    envios.value.length > 0 &&
    equipos.value.every((x) => estado(x).resultado && comentarioValido(estado(x))),
);
const conProblema = computed(
  () =>
    equipos.value.filter((x) => estado(x).resultado && estado(x).resultado !== "Recibido").length,
);

const estado = (equipo) => verificacion[equipo.envioEquipoId];

/**
 * Trae lo que sigue por recoger y se queda con lo elegido. Si un compañero se llevó alguno
 * entretanto, desaparece de aquí (y de la URL); lo verificado de los demás se conserva.
 */
async function cargar() {
  fallaCarga.value = false;
  try {
    const { data } = await tramiteService.obtenerPendientes();
    const quedan = (data.porRecoger ?? []).filter((x) => pedidos.value.includes(x.envioId));
    // "Recibido" no viene preseleccionado: cada equipo empieza sin resultado. Lo ya verificado
    // de una carga anterior se conserva.
    for (const equipo of quedan.flatMap((x) => x.equipos))
      verificacion[equipo.envioEquipoId] ??= { resultado: null, comentario: "" };
    envios.value = quedan;
    const ids = quedan.map((x) => x.envioId);
    if (ids.length !== pedidos.value.length)
      router.replace({ query: ids.length ? { envios: ids.join(",") } : {} });
  } catch (e) {
    error.value = e.userMessage || "No fue posible cargar los envíos.";
    fallaCarga.value = true;
  } finally {
    cargando.value = false;
  }
}

async function confirmar() {
  if (!listo.value || enviando.value) return;
  const ok = await confirmAction({
    title: "Confirmar la recogida",
    html:
      `<p>Recoges ${envios.value.length} envío(s) con ${equipos.value.length} equipo(s).</p>` +
      (conProblema.value
        ? `<p><strong>${conProblema.value}</strong> equipo(s) quedarán reportados con problema (faltante, incompleto o dañado) y Transportación será avisada. Los incompletos y dañados te los llevas igual.</p>`
        : "") +
      "<p>Desde este momento respondes por lo que recogiste.</p>",
    confirmText: "Sí, los recojo",
  });
  if (!ok) return;
  enviando.value = true;
  error.value = "";
  try {
    const ubicacion = await obtenerUbicacion();
    const { data } = await tramiteService.recoger({
      envios: envios.value.map((envio) => ({
        envioId: envio.envioId,
        equipos: envio.equipos.map((equipo) => {
          const v = estado(equipo);
          return {
            envioEquipoId: equipo.envioEquipoId,
            resultado: v.resultado,
            comentario: v.resultado === "Recibido" ? null : v.comentario.trim(),
          };
        }),
      })),
      latitud: ubicacion?.latitud ?? null,
      longitud: ubicacion?.longitud ?? null,
    });
    resumen.value = { recogidos: data.recogidos ?? [] };
  } catch (e) {
    // El mensaje del servidor, tal cual. Lo verificado no se toca: se corrige y se reintenta.
    error.value = e.userMessage || "No fue posible registrar la recogida.";
    // Un 409 es que algo cambió (p. ej. "ya lo recogió {nombre}"): se recarga para que ese envío
    // salga de la lista. Un 400 puede ser que cambiaron los equipos del envío entretanto ("los
    // equipos indicados no son los del envío", "faltan equipos por verificar"): la recarga trae
    // los actuales y conserva lo verificado de los que siguen; el mensaje queda a la vista.
    // Sin respuesta (red caída) no hay nada nuevo que traer.
    const status = e.response?.status;
    if (status === 409 || status === 400) await cargar();
  } finally {
    enviando.value = false;
  }
}

onMounted(cargar);
</script>

<template>
  <section>
    <div v-if="cargando" class="chofer-vacio">Cargando los equipos…</div>

    <!-- Terminado: lo que pasó a tus manos, con sus faltantes si los hubo. -->
    <template v-else-if="resumen">
      <div class="chofer-card">
        <h2>Recogida registrada</h2>
        <template v-if="resumen.recogidos.length">
          <p class="subtitulo">Llevas encima ({{ resumen.recogidos.length }}):</p>
          <ul class="lista">
            <li v-for="numero in resumen.recogidos" :key="numero">
              <strong>{{ numero }}</strong>
            </li>
          </ul>
          <p v-if="conProblema" class="nota">
            Los equipos con problema quedaron reportados. El envío sigue hacia Tecnología con esa
            incidencia.
          </p>
        </template>
      </div>
      <router-link to="/tramite" class="chofer-boton">
        <ArrowLeft :size="20" /> Volver al inicio
      </router-link>
    </template>

    <template v-else-if="!envios.length">
      <p class="chofer-aviso">
        {{ error || "Ninguno de los envíos elegidos sigue por recoger en Transportación." }}
      </p>
      <button v-if="fallaCarga" type="button" class="chofer-boton" @click="cargar">
        Reintentar
      </button>
      <router-link to="/tramite" class="chofer-boton secundario" style="margin-top: 10px">
        <ArrowLeft :size="20" /> Volver al inicio
      </router-link>
    </template>

    <!-- PC: los equipos a la izquierda y el resumen con "Confirmar" fijo a la derecha. -->
    <div v-else class="tramite-recoger verificacion-columnas">
      <div class="tramite-columna verificacion-lista">
        <p class="chofer-aviso info">
          Revisa cada equipo y marca qué encontraste. Si está pero le falta algo (la fuente, el
          cargador), márcalo Incompleto: te lo llevas igual. Falta es solo cuando el equipo no está.
        </p>

        <div v-for="envio in envios" :key="envio.envioId" class="chofer-card">
          <h2>{{ envio.numeroEnvio }} · {{ envio.filial }}</h2>
          <p v-if="envio.equiposFaltantes" class="nota faltantes">
            {{
              envio.equipos.length
                ? `${envio.equiposFaltantes} equipo(s) ya reportado(s) como faltante(s) al recibirlo en Transportación: no se verifican aquí.`
                : "Transportación reportó todos sus equipos como faltantes. No hay nada que verificar: recógelo igual y llévalo a Tecnología, que lo cierra con incidencia."
            }}
          </p>
          <EquipoVerificacionFila
            v-for="equipo in envio.equipos"
            :key="equipo.envioEquipoId"
            v-model:resultado="estado(equipo).resultado"
            v-model:comentario="estado(equipo).comentario"
            :equipo="equipo"
          />
        </div>
      </div>

      <div class="pie tramite-panel verificacion-panel">
        <p class="contador" aria-live="polite">
          Verificados {{ verificados }} de {{ equipos.length }}
        </p>
        <p v-if="error" class="chofer-aviso" role="alert">{{ error }}</p>
        <button
          type="button"
          class="chofer-boton accion"
          :disabled="!listo || enviando"
          @click="confirmar"
        >
          <CheckCircle2 :size="20" /> {{ enviando ? "Guardando…" : "Confirmar recogida" }}
        </button>
        <router-link to="/tramite" class="chofer-boton secundario" style="margin-top: 10px">
          <ArrowLeft :size="20" /> Volver
        </router-link>
      </div>
    </div>
  </section>
</template>

<style scoped>
.chofer-card h2 {
  overflow-wrap: anywhere;
}
.subtitulo {
  margin: 8px 0 4px;
  font-weight: 600;
}
.lista {
  margin: 0;
  padding-left: 20px;
}
.lista li {
  padding: 2px 0;
  overflow-wrap: anywhere;
}
.nota {
  margin: 6px 0 0;
  color: var(--muted);
  font-size: 14px;
}
.nota.faltantes {
  margin: 0 0 8px;
}
.contador {
  margin: 4px 0 10px;
  text-align: center;
  font-weight: 600;
}
</style>
