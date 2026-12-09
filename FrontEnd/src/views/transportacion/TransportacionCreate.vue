<script setup>
/**
 * Asignar chofer a los envíos que Tecnología entregó a Transportación.
 *
 * Los envíos se listan agrupados por destino —así se planifica la salida: lo que va a la misma
 * filial puede salir con el mismo chofer—. Cada uno tiene su botón, y además se pueden marcar
 * varios (hasta el tope configurado) para dárselos al mismo chofer de una vez: es una "salida", con un solo QR. El
 * chofer lo escanea, ve todos los envíos con su destino y confirma cada uno por separado.
 *
 * El tipo de transporte no se pregunta: desde aquí siempre sale en el transporte de la
 * institución, y el servidor usa el tipo interno.
 */
import { computed, nextTick, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import QRCode from "qrcode";
import {
  ArrowLeft,
  Check,
  CheckCircle2,
  CircleDashed,
  MapPin,
  RefreshCw,
  ScanLine,
  Search,
  Truck,
  XCircle,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import ModalCard from "@/components/common/ModalCard.vue";
import { envioService } from "@/services/envioService";
import { filas } from "@/services/paginacion";
import { isInternalTransport } from "@/utils/transport";
import { custodiaService } from "@/services/custodiaService";
import { catalogoService } from "@/services/catalogoService";
import { urlDeSalida } from "@/services/choferService";
import { useUiStore } from "@/stores/uiStore";
import { useReglasStore } from "@/stores/reglasStore";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";
import { useAvisoSinPlan } from "@/composables/useAvisoSinPlan";
import "@/assets/styles/shipment-create.css";

/**
 * El mismo tope que aplica el servidor (MAX_ENVIOS_POR_SALIDA): lo fija el superadministrador en
 * Configuración › Límites de operación.
 */
const reglas = useReglasStore().reglas;
const { confirmarSinPlan } = useAvisoSinPlan();
const maximoPorSalida = computed(() => reglas.maxEnviosPorSalida);

const router = useRouter();
const route = useRoute();
const ui = useUiStore();
const loading = ref(true);
const saving = ref(false);
const shipments = ref([]);
const locations = ref([]);
const drivers = ref([]);
const busqueda = ref("");

// Envíos marcados con la casilla, para asignarlos juntos.
const seleccion = ref([]);
// Envíos del popup de chofer: uno (botón de la fila) o los marcados.
const enviosDelPopup = ref([]);
const choferId = ref(null);
const busquedaChofer = ref("");
const errorChofer = ref("");
// La salida recién creada: su QR y el estado de cada envío.
const salida = ref(null);
const qrSalida = ref("");

function nombreUbicacion(id) {
  return locations.value.find((x) => x.ubicacionId === id)?.nombre || `Ubicación #${id}`;
}

const visibles = computed(() => {
  const texto = busqueda.value.trim().toLowerCase();
  if (!texto) return shipments.value;
  return shipments.value.filter(
    (x) =>
      x.numeroEnvio.toLowerCase().includes(texto) ||
      nombreUbicacion(x.ubicacionDestinoId).toLowerCase().includes(texto) ||
      nombreUbicacion(x.ubicacionOrigenId).toLowerCase().includes(texto),
  );
});

// Agrupados por destino, los destinos en orden alfabético y, dentro, por número de envío.
const grupos = computed(() => {
  const porDestino = new Map();
  for (const envio of visibles.value) {
    const id = envio.ubicacionDestinoId;
    if (!porDestino.has(id)) porDestino.set(id, { id, nombre: nombreUbicacion(id), envios: [] });
    porDestino.get(id).envios.push(envio);
  }
  const lista = [...porDestino.values()].sort((a, b) => a.nombre.localeCompare(b.nombre, "es"));
  for (const g of lista) g.envios.sort((a, b) => a.numeroEnvio.localeCompare(b.numeroEnvio, "es"));
  return lista;
});

// --- Selección -------------------------------------------------------------------------------
const seleccionados = computed(() =>
  shipments.value.filter((x) => seleccion.value.includes(x.envioId)),
);
const lleno = computed(() => seleccion.value.length >= maximoPorSalida.value);
const destinosSeleccionados = computed(() => [
  ...new Set(seleccionados.value.map((x) => nombreUbicacion(x.ubicacionDestinoId))),
]);

function estaMarcado(envio) {
  return seleccion.value.includes(envio.envioId);
}
function alternar(envio) {
  if (estaMarcado(envio)) seleccion.value = seleccion.value.filter((id) => id !== envio.envioId);
  else if (!lleno.value) seleccion.value = [...seleccion.value, envio.envioId];
}
function grupoCompleto(grupo) {
  return grupo.envios.every(estaMarcado);
}
function grupoParcial(grupo) {
  return !grupoCompleto(grupo) && grupo.envios.some(estaMarcado);
}
// "Todos los de este destino": marca hasta llenar el cupo de la salida, o desmarca el grupo.
function alternarGrupo(grupo) {
  if (grupoCompleto(grupo)) {
    const ids = new Set(grupo.envios.map((x) => x.envioId));
    seleccion.value = seleccion.value.filter((id) => !ids.has(id));
    return;
  }
  const nuevos = [...seleccion.value];
  for (const envio of grupo.envios) {
    if (nuevos.length >= maximoPorSalida.value) break;
    if (!nuevos.includes(envio.envioId)) nuevos.push(envio.envioId);
  }
  if (nuevos.length - seleccion.value.length < grupo.envios.filter((x) => !estaMarcado(x)).length)
    ui.notify(`Una salida admite hasta ${maximoPorSalida.value} envíos.`, "warning");
  seleccion.value = nuevos;
}
function limpiarSeleccion() {
  seleccion.value = [];
}

// --- Choferes ----------------------------------------------------------------------------------
// Sin tildes ni mayúsculas: «angel» encuentra a «Ángel», y «4104» o «emp4104» al EMP-4104.
const normalizar = (valor) =>
  String(valor ?? "")
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .toLowerCase();
const soloAlfanumerico = (valor) => normalizar(valor).replace(/[^a-z0-9]/g, "");
const choferesVisibles = computed(() => {
  const texto = normalizar(busquedaChofer.value.trim());
  const lista = [...drivers.value].sort((a, b) =>
    a.nombreCompleto.localeCompare(b.nombreCompleto, "es"),
  );
  if (!texto) return lista;
  // Varias palabras: cada una tiene que estar en el nombre o en el código («jose enc»).
  const palabras = texto.split(/\s+/);
  return lista.filter((x) => {
    const nombre = normalizar(x.nombreCompleto);
    const codigo = soloAlfanumerico(x.numeroEmpleado);
    return palabras.every(
      (p) => nombre.includes(p) || (soloAlfanumerico(p) && codigo.includes(soloAlfanumerico(p))),
    );
  });
});
const choferElegido = computed(() =>
  drivers.value.find((x) => x.choferInternoId === choferId.value),
);

function iniciales(nombre) {
  return String(nombre || "")
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((p) => p[0].toUpperCase())
    .join("");
}

async function load() {
  loading.value = true;
  try {
    // La etapa se pide al servidor; aquí solo queda descartar los que ya tienen transporte.
    // Solo choferes activos: a uno dado de baja no se le puede entregar un envío.
    const [e, l, d] = await Promise.all([
      envioService.paged({ pageSize: 100, estadoCodigos: ["EN_TRANSPORTACION"] }),
      catalogoService.allLocations(),
      catalogoService.allInternalDrivers({ soloActivos: true }),
    ]);
    // También los institucionales que un chofer devolvió (rechazó, venció o se anuló la entrega):
    // conservan el transporte de aquella salida, pero vuelven a esperar chofer y el servidor lo
    // reasigna al nuevo. Antes se descartaban por tener transporte y quedaban sin poder salir.
    shipments.value = filas(e).filter(
      (x) =>
        !x.tipoTransporteId || (isInternalTransport(x.estrategiaTransporte) && !x.choferACargo),
    );
    locations.value = l;
    drivers.value = d;
    // Lo marcado que ya no espera chofer (otro lo asignó) sale de la selección.
    const vigentes = new Set(shipments.value.map((x) => x.envioId));
    seleccion.value = seleccion.value.filter((id) => vigentes.has(id));
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los envíos por asignar.", "error");
  } finally {
    loading.value = false;
  }
}

function abrirPopup(envios) {
  enviosDelPopup.value = envios;
  choferId.value = null;
  busquedaChofer.value = "";
  errorChofer.value = "";
}
function cerrarPopup() {
  if (saving.value) return;
  enviosDelPopup.value = [];
}

async function asignar() {
  const envios = enviosDelPopup.value;
  if (!envios.length) return;
  if (!choferElegido.value) {
    errorChofer.value =
      envios.length === 1
        ? "Elige el chofer que llevará este envío."
        : "Elige el chofer que llevará estos envíos.";
    return;
  }
  errorChofer.value = "";
  // Con el plan del día obligatorio, un chofer sin plan hoy se avisa pero no se bloquea. Mientras
  // se consulta, el botón queda ocupado para no asignar dos veces.
  saving.value = true;
  if (!(await confirmarSinPlan(choferElegido.value))) {
    saving.value = false;
    return;
  }
  try {
    // Todo o nada: si uno no se puede entregar, no sale ninguno y el mensaje dice cuál.
    const { data } = await custodiaService.entregarEnSalida({
      envioIds: envios.map((x) => x.envioId),
      choferInternoId: choferElegido.value.choferInternoId,
    });
    const asignados = new Set(envios.map((x) => x.envioId));
    shipments.value = shipments.value.filter((x) => !asignados.has(x.envioId));
    seleccion.value = seleccion.value.filter((id) => !asignados.has(id));
    saving.value = false;
    enviosDelPopup.value = [];
    await mostrarSalida(data);
  } catch (e) {
    errorChofer.value = e.userMessage || "No fue posible asignar el chofer.";
    saving.value = false;
  }
}

// --- QR de la salida y estado en vivo ------------------------------------------------------------
const entregasSalida = computed(() => salida.value?.entregas ?? []);
const pendientesSalida = computed(
  () => entregasSalida.value.filter((x) => x.entrega.resultado === "Pendiente").length,
);
// En cuanto el chofer escanea la salida, el QR deja de mostrarse: queda solo la lista de estados.
// Cuentan solo las entregas pendientes: una reemplazada (cambio de chofer), vencida o ya resuelta
// nunca se marca como escaneada al escanear la salida y dejaría el QR visible para siempre.
// Es solo de pantalla; el servidor ya liga la salida al chofer.
const salidaEscaneada = computed(
  () =>
    entregasSalida.value.some((x) => Boolean(x.entrega.fechaPrimerEscaneo)) &&
    entregasSalida.value
      .filter((x) => x.entrega.resultado === "Pendiente")
      .every((x) => Boolean(x.entrega.fechaPrimerEscaneo)),
);

async function mostrarSalida(data) {
  salida.value = data;
  qrSalida.value = await QRCode.toDataURL(urlDeSalida(data.tokenSalida), {
    width: 260,
    margin: 1,
    errorCorrectionLevel: "M",
  });
  sondeo.reanudar();
}
function cerrarSalida() {
  salida.value = null;
  qrSalida.value = "";
  sondeo.detener();
}

async function consultarSalida() {
  if (!salida.value) return sondeo.detener();
  try {
    const { data } = await custodiaService.estadoSalida(salida.value.tokenSalida);
    if (salida.value?.tokenSalida !== data.tokenSalida) return;
    salida.value = data;
    if (!data.entregas.some((x) => x.entrega.resultado === "Pendiente")) sondeo.detener();
  } catch {
    // Un fallo pasajero no cierra nada: se vuelve a intentar en la próxima consulta.
  }
}
// Fuera del intervalo de Configuración: espera a que el chofer escanee, como useChequeoDeCampana.
const sondeo = useConsultaPeriodica(consultarSalida, 5000);
sondeo.detener();

const estadoEntrega = {
  Confirmada: { texto: "Confirmado por el chofer", icono: CheckCircle2, clase: "ok" },
  Finalizada: { texto: "Entregado", icono: CheckCircle2, clase: "ok" },
  Rechazada: { texto: "Rechazado", icono: XCircle, clase: "mal" },
  Vencida: { texto: "QR vencido", icono: XCircle, clase: "mal" },
  Reemplazada: { texto: "Reasignado", icono: XCircle, clase: "mal" },
};
function textoPendiente(entrega) {
  return entrega.fechaPrimerEscaneo ? "Escaneado, verificando equipos" : "Esperando al chofer";
}

// ---- Desde el aviso "Envío por asignar chofer" ----

/** Los envíos que trae la URL: ?envio=5 (un aviso) o ?envios=5,6,7 (varios avisos juntos). */
function idsDelAviso() {
  return String(route.query.envios ?? route.query.envio ?? "")
    .split(",")
    .map((x) => Number.parseInt(x, 10))
    .filter((x) => Number.isInteger(x) && x > 0);
}

/**
 * Marca lo que pide el aviso (hasta el tope por salida), dice lo que ya no espera chofer y lleva la
 * vista a la primera fila marcada. Luego quita los envíos de la URL: otro clic en un aviso vuelve a
 * marcar aunque ya se esté aquí.
 */
async function marcarDesdeAviso() {
  const ids = idsDelAviso();
  if (!ids.length) return;
  const vigentes = new Set(shipments.value.map((x) => x.envioId));
  const esperan = ids.filter((id) => vigentes.has(id));
  const nuevos = esperan.filter((id) => !seleccion.value.includes(id));
  const caben = Math.max(0, maximoPorSalida.value - seleccion.value.length);
  seleccion.value = [...seleccion.value, ...nuevos.slice(0, caben)];

  const yaNo = ids.length - esperan.length;
  if (yaNo)
    ui.notify(
      yaNo === 1
        ? "Uno de los envíos del aviso ya no espera chofer."
        : `${yaNo} envíos del aviso ya no esperan chofer.`,
      "info",
    );
  if (nuevos.length > caben)
    ui.notify(
      `Se marcaron ${caben} de ${nuevos.length}: el tope por salida es ${maximoPorSalida.value}.`,
      "info",
    );

  const { envio: _envio, envios: _envios, ...resto } = route.query;
  router.replace({ query: resto });
  await nextTick();
  document
    .querySelector(".asignar-envio.marcado")
    ?.scrollIntoView({ block: "center", behavior: "smooth" });
}

watch(
  () => [route.query.envio, route.query.envios],
  async () => {
    if (!idsDelAviso().length) return;
    await load();
    await marcarDesdeAviso();
  },
);

onMounted(async () => {
  await load();
  await marcarDesdeAviso();
});
</script>
<template>
  <div class="shipment-create-page" :class="{ 'con-seleccion': seleccion.length }">
    <PageHeader
      title="Asignar chofer"
      subtitle="Envíos que Tecnología entregó y esperan chofer, agrupados por destino"
      ><button class="btn btn-secondary" @click="router.push('/transportacion')">
        <ArrowLeft :size="16" /> Volver</button
      ><button class="btn btn-secondary" :disabled="loading" @click="load">
        <RefreshCw :size="16" /> Actualizar
      </button></PageHeader
    >

    <div v-if="loading" class="loading-state">Cargando envíos…</div>

    <div v-else-if="!shipments.length" class="asignar-vacio base-card">
      <Truck :size="28" />
      <strong>No hay envíos esperando chofer</strong>
      <p>Cuando Tecnología entregue un envío a Transportación, aparece aquí.</p>
    </div>

    <template v-else>
      <div class="asignar-barra">
        <label class="asignar-buscar">
          <Search :size="16" />
          <span class="sr-only">Buscar envío</span>
          <input
            v-model="busqueda"
            type="search"
            placeholder="Buscar por número, origen o destino"
          />
        </label>
        <span class="asignar-total"
          >{{ shipments.length }} {{ shipments.length === 1 ? "envío" : "envíos" }} por asignar.
          Marca varios para dárselos al mismo chofer.</span
        >
      </div>

      <p v-if="!grupos.length" class="asignar-sin-resultados">
        Ningún envío coincide con «{{ busqueda }}».
      </p>

      <section v-for="grupo in grupos" :key="grupo.id" class="asignar-grupo base-card">
        <header class="asignar-grupo-cabecera">
          <label class="asignar-casilla" :title="`Marcar todos los envíos a ${grupo.nombre}`">
            <input
              type="checkbox"
              :checked="grupoCompleto(grupo)"
              :indeterminate="grupoParcial(grupo)"
              :aria-label="`Marcar todos los envíos a ${grupo.nombre}`"
              @change="alternarGrupo(grupo)"
            />
          </label>
          <MapPin :size="18" />
          <h2>{{ grupo.nombre }}</h2>
          <span class="status-badge tone-neutral"
            >{{ grupo.envios.length }} {{ grupo.envios.length === 1 ? "envío" : "envíos" }}</span
          >
        </header>

        <ul class="asignar-lista">
          <li
            v-for="envio in grupo.envios"
            :key="envio.envioId"
            class="asignar-envio"
            :class="{ marcado: estaMarcado(envio) }"
          >
            <label class="asignar-casilla">
              <input
                type="checkbox"
                :checked="estaMarcado(envio)"
                :disabled="!estaMarcado(envio) && lleno"
                :aria-label="`Marcar ${envio.numeroEnvio}`"
                @change="alternar(envio)"
              />
            </label>
            <div class="asignar-datos">
              <RouterLink class="asignar-numero" :to="`/envios/${envio.envioId}`">{{
                envio.numeroEnvio
              }}</RouterLink>
              <span class="asignar-ruta"
                >Desde {{ nombreUbicacion(envio.ubicacionOrigenId) }} hacia
                <strong>{{ grupo.nombre }}</strong></span
              >
              <span v-if="envio.observaciones" class="asignar-nota">{{ envio.observaciones }}</span>
            </div>
            <button type="button" class="btn btn-secondary" @click="abrirPopup([envio])">
              <Truck :size="16" /> Asignar chofer
            </button>
          </li>
        </ul>
      </section>
    </template>

    <!-- Barra de la selección: aparece al marcar el primer envío. -->
    <Transition name="asignar-seleccion">
      <div v-if="seleccion.length" class="asignar-seleccion" role="region" aria-label="Selección">
        <div class="asignar-seleccion-texto">
          <strong
            >{{ seleccion.length }}
            {{ seleccion.length === 1 ? "envío marcado" : "envíos marcados" }}</strong
          >
          <span>{{ destinosSeleccionados.join(", ") }}</span>
          <small v-if="lleno">Llegaste al máximo de {{ maximoPorSalida }} por salida.</small>
        </div>
        <button type="button" class="btn btn-ghost" @click="limpiarSeleccion">Desmarcar</button>
        <button type="button" class="btn btn-accion" @click="abrirPopup(seleccionados)">
          <Truck :size="16" />
          {{
            seleccion.length === 1
              ? "Asignar chofer"
              : `Asignar los ${seleccion.length} a un chofer`
          }}
        </button>
      </div>
    </Transition>

    <!-- Popup: elegir el chofer -->
    <ModalCard
      :open="enviosDelPopup.length > 0"
      eyebrow="Asignar chofer"
      :title="
        enviosDelPopup.length === 1
          ? enviosDelPopup[0].numeroEnvio
          : `${enviosDelPopup.length} envíos con el mismo chofer`
      "
      width="540px"
      @close="cerrarPopup"
    >
      <template v-if="enviosDelPopup.length">
        <p v-if="enviosDelPopup.length === 1" class="chofer-destino">
          <MapPin :size="16" />
          <span
            >Desde {{ nombreUbicacion(enviosDelPopup[0].ubicacionOrigenId) }} hacia
            <strong>{{ nombreUbicacion(enviosDelPopup[0].ubicacionDestinoId) }}</strong></span
          >
        </p>
        <ul v-else class="popup-envios">
          <li v-for="envio in enviosDelPopup" :key="envio.envioId">
            <strong>{{ envio.numeroEnvio }}</strong>
            <span><MapPin :size="14" /> {{ nombreUbicacion(envio.ubicacionDestinoId) }}</span>
          </li>
        </ul>

        <label v-if="drivers.length" class="asignar-buscar chofer-buscar">
          <Search :size="16" />
          <span class="sr-only">Buscar chofer</span>
          <input
            v-model="busquedaChofer"
            type="search"
            placeholder="Buscar por nombre o código de empleado"
            autofocus
          />
        </label>
        <small v-if="busquedaChofer.trim() && choferesVisibles.length" class="chofer-conteo">
          {{ choferesVisibles.length }} de {{ drivers.length }} choferes
        </small>

        <p v-if="!drivers.length" class="chofer-vacio">
          No hay choferes activos. Agrégalos en Transportación › Catálogos.
        </p>
        <p v-else-if="!choferesVisibles.length" class="chofer-vacio">
          Ningún chofer coincide con «{{ busquedaChofer }}».
        </p>

        <div v-else class="chofer-lista" role="radiogroup" aria-label="Choferes">
          <label
            v-for="chofer in choferesVisibles"
            :key="chofer.choferInternoId"
            class="chofer-opcion"
            :class="{ elegido: choferId === chofer.choferInternoId }"
          >
            <input
              v-model="choferId"
              class="sr-only"
              type="radio"
              name="chofer"
              :value="chofer.choferInternoId"
            />
            <span class="chofer-avatar" aria-hidden="true">{{
              iniciales(chofer.nombreCompleto)
            }}</span>
            <span class="chofer-texto">
              <strong>{{ chofer.nombreCompleto }}</strong>
              <small
                >Empleado {{ chofer.numeroEmpleado
                }}<template v-if="!chofer.usuarioId">
                  · sin cuenta, no podrá escanear el QR</template
                ></small
              >
            </span>
            <Check v-if="choferId === chofer.choferInternoId" class="chofer-check" :size="18" />
          </label>
        </div>

        <small v-if="errorChofer" class="field-error chofer-error">{{ errorChofer }}</small>
      </template>

      <template #footer>
        <button type="button" class="btn btn-ghost" :disabled="saving" @click="cerrarPopup">
          Cancelar
        </button>
        <button
          type="button"
          class="btn btn-accion"
          :disabled="saving || !choferElegido"
          @click="asignar"
        >
          <Truck :size="16" />
          {{
            saving
              ? "Asignando…"
              : choferElegido
                ? `Asignar a ${choferElegido.nombreCompleto.split(" ")[0]}`
                : "Asignar chofer"
          }}
        </button>
      </template>
    </ModalCard>

    <!-- QR de la salida: el chofer lo escanea una vez y confirma cada envío. -->
    <ModalCard
      :open="Boolean(salida)"
      :eyebrow="salidaEscaneada ? 'Salida escaneada' : 'Muéstrale este QR al chofer'"
      :title="salida ? salida.nombreChofer : ''"
      width="560px"
      @close="cerrarSalida"
    >
      <template v-if="salida">
        <div class="salida-qr">
          <img
            v-if="qrSalida && !salidaEscaneada"
            :src="qrSalida"
            alt="QR de la salida para el chofer"
          />
          <p v-if="salidaEscaneada && pendientesSalida">
            <ScanLine :size="16" />
            <span>El chofer ya escaneó la salida. Esperando que confirme cada envío.</span>
          </p>
          <p v-else-if="!salidaEscaneada">
            <ScanLine :size="16" />
            <span
              >Al escanearlo verá
              {{ entregasSalida.length === 1 ? "el envío" : `los ${entregasSalida.length} envíos` }}
              y confirmará cada uno marcando sus equipos.</span
            >
          </p>
          <p v-if="!salida.choferVinculado" class="salida-aviso">
            Este chofer no tiene cuenta en el sistema: no podrá escanear. Confirma en su nombre
            desde la Recepción del chofer.
          </p>
        </div>

        <ul class="salida-envios">
          <li v-for="item in entregasSalida" :key="item.entrega.asignacionChoferId">
            <div>
              <RouterLink :to="`/envios/${item.entrega.envioId}`" class="asignar-numero">{{
                item.entrega.numeroEnvio
              }}</RouterLink>
              <span class="salida-destino"><MapPin :size="14" /> {{ item.destino }}</span>
            </div>
            <span
              v-if="item.entrega.resultado === 'Pendiente'"
              class="salida-estado"
              :class="{ escaneado: item.entrega.fechaPrimerEscaneo }"
              ><CircleDashed :size="16" /> {{ textoPendiente(item.entrega) }}</span
            >
            <span
              v-else
              class="salida-estado"
              :class="estadoEntrega[item.entrega.resultado]?.clase"
              :title="item.entrega.motivo || ''"
            >
              <component
                :is="estadoEntrega[item.entrega.resultado]?.icono ?? CheckCircle2"
                :size="16"
              />
              {{ estadoEntrega[item.entrega.resultado]?.texto ?? item.entrega.resultado }}
            </span>
          </li>
        </ul>
      </template>

      <template #footer>
        <span class="salida-resumen">
          {{
            pendientesSalida
              ? `${entregasSalida.length - pendientesSalida} de ${entregasSalida.length} confirmados`
              : "El chofer ya revisó todos los envíos"
          }}
        </span>
        <button type="button" class="btn btn-primary" @click="cerrarSalida">Listo</button>
      </template>
    </ModalCard>
  </div>
</template>

<style scoped>
.asignar-barra {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  flex-wrap: wrap;
  margin-bottom: 14px;
}
.asignar-buscar {
  flex: 0 1 380px;
  height: 38px;
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 0 11px;
  border: 1px solid #d7dde7;
  border-radius: var(--radius-sm, 6px);
  background: #fff;
  color: #6c7482;
}
.asignar-buscar:focus-within {
  border-color: var(--primary);
}
.asignar-buscar input {
  flex: 1;
  min-width: 0;
  border: 0;
  outline: 0;
  background: transparent;
  color: #3d4a60;
}
.asignar-total {
  color: var(--muted);
  font-weight: 600;
}
.asignar-sin-resultados {
  color: var(--muted);
}

.asignar-grupo {
  margin-bottom: 14px;
  overflow: hidden;
}
.asignar-grupo-cabecera {
  display: flex;
  align-items: center;
  gap: 9px;
  padding: 13px 16px;
  border-bottom: 1px solid var(--border);
  color: var(--primary);
}
.asignar-grupo-cabecera h2 {
  min-width: 0;
  overflow-wrap: anywhere;
  margin: 0;
  font-size: 16px;
  color: #22323c;
}

.asignar-lista {
  list-style: none;
  margin: 0;
  padding: 0;
}
.asignar-envio {
  display: flex;
  align-items: center;
  gap: 16px;
  padding: 13px 16px;
  border-bottom: 1px solid #edf0f4;
  transition: background-color 0.18s ease;
}
.asignar-envio:last-child {
  border-bottom: 0;
}
.asignar-envio:hover {
  background: #fafbfc;
}
.asignar-datos {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 3px;
}
.asignar-numero {
  align-self: flex-start;
  font-size: 15px;
  font-weight: 700;
  color: var(--primary);
  font-variant-numeric: tabular-nums;
}
.asignar-numero:hover {
  text-decoration: underline;
}
.asignar-ruta {
  color: #4c5970;
}
.asignar-nota {
  color: var(--muted);
  font-size: 12px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.asignar-envio .btn {
  flex: none;
  min-width: 150px;
}

.asignar-vacio {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 8px;
  padding: 48px 16px;
  text-align: center;
  color: var(--muted);
}
.asignar-vacio strong {
  color: #22323c;
  font-size: 15px;
}
.asignar-vacio p {
  margin: 0;
}

/* Popup */
.chofer-destino {
  display: flex;
  align-items: center;
  gap: 8px;
  margin: 0 0 14px;
  padding: 10px 12px;
  border-radius: var(--radius-sm, 6px);
  background: #eef3f5;
  color: #4c5970;
}
.chofer-destino svg {
  flex: none;
  color: var(--primary);
}
.chofer-buscar {
  width: 100%;
  margin-bottom: 10px;
}
.chofer-conteo {
  display: block;
  margin: -4px 0 8px;
  color: var(--muted);
  font-size: 0.78rem;
}
.chofer-lista {
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-height: 340px;
  overflow-y: auto;
  padding: 2px;
}
.chofer-opcion {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 10px 12px;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm, 6px);
  background: #fff;
  cursor: pointer;
  transition:
    border-color 0.15s ease,
    background-color 0.15s ease;
}
.chofer-opcion:hover {
  border-color: #b3c6cf;
  background: #fafbfc;
}
.chofer-opcion:focus-within {
  outline: 2px solid var(--primary);
  outline-offset: 1px;
}
.chofer-opcion.elegido {
  border-color: var(--primary);
  background: #e6eef2;
}
.chofer-avatar {
  flex: none;
  width: 36px;
  height: 36px;
  border-radius: 50%;
  display: grid;
  place-items: center;
  background: #e6eef2;
  color: var(--primary);
  font-weight: 700;
  font-size: 13px;
}
.chofer-opcion.elegido .chofer-avatar {
  background: var(--primary);
  color: #fff;
}
.chofer-texto {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.chofer-texto strong {
  color: #22323c;
}
.chofer-texto small {
  color: var(--muted);
  font-size: 12px;
}
.chofer-check {
  flex: none;
  color: var(--primary);
}
.chofer-vacio {
  margin: 8px 0;
  color: var(--muted);
}
.chofer-error {
  display: block;
  margin-top: 8px;
}

@media (max-width: 720px) {
  .asignar-envio {
    flex-direction: column;
    align-items: stretch;
    gap: 10px;
  }
  .asignar-envio .btn {
    width: 100%;
  }
  .asignar-buscar {
    flex-basis: 100%;
  }
}

/* Selección de varios envíos */
.asignar-casilla {
  flex: none;
  display: grid;
  place-items: center;
  width: 28px;
  height: 28px;
  cursor: pointer;
}
.asignar-casilla input {
  width: 18px;
  height: 18px;
  accent-color: var(--primary);
  cursor: pointer;
}
.asignar-casilla input:disabled {
  cursor: not-allowed;
}
.asignar-envio.marcado {
  background: #f3f7f9;
  box-shadow: inset 3px 0 var(--primary);
}
/* Deja sitio a la barra de selección para que no tape el último envío. */
.con-seleccion {
  padding-bottom: 110px;
}
.asignar-seleccion {
  position: fixed;
  left: calc(var(--sidebar, 260px) + 24px);
  right: 24px;
  bottom: 18px;
  z-index: 60;
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 12px 16px;
  border: 1px solid var(--border);
  border-left: 4px solid var(--primary);
  border-radius: var(--radius, 10px);
  background: #fff;
  box-shadow: 0 12px 30px #1d2c471c;
}
:global(.is-collapsed) .asignar-seleccion {
  left: calc(72px + 24px);
}
.asignar-seleccion-texto {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.asignar-seleccion-texto strong {
  color: #22323c;
}
.asignar-seleccion-texto span {
  color: var(--muted);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.asignar-seleccion-texto small {
  color: #956511;
  font-size: 12px;
}
.asignar-seleccion-enter-active,
.asignar-seleccion-leave-active {
  transition:
    opacity 0.2s ease,
    transform 0.2s ease;
}
.asignar-seleccion-enter-from,
.asignar-seleccion-leave-to {
  opacity: 0;
  transform: translateY(12px);
}

/* Popup con varios envíos */
.popup-envios {
  list-style: none;
  margin: 0 0 14px;
  padding: 4px 12px;
  max-height: 180px;
  overflow-y: auto;
  border-radius: var(--radius-sm, 6px);
  background: #eef3f5;
}
.popup-envios li {
  display: flex;
  justify-content: space-between;
  gap: 12px;
  padding: 7px 0;
  border-bottom: 1px solid #dfe5ec;
  color: #4c5970;
}
.popup-envios li:last-child {
  border-bottom: 0;
}
.popup-envios strong {
  color: #22323c;
  font-variant-numeric: tabular-nums;
}
.popup-envios span {
  display: inline-flex;
  align-items: center;
  gap: 4px;
}

/* QR de la salida */
.salida-qr {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 10px;
  margin-bottom: 14px;
  text-align: center;
}
.salida-qr img {
  width: 220px;
  height: 220px;
  padding: 8px;
  border: 1px solid var(--border);
  border-radius: var(--radius, 10px);
  background: #fff;
}
.salida-qr p {
  display: flex;
  align-items: center;
  gap: 6px;
  margin: 0;
  color: #4c5970;
}
.salida-qr .salida-aviso {
  padding: 8px 10px;
  border-radius: var(--radius-sm, 6px);
  background: #fff3dc;
  color: #956511;
}
.salida-envios {
  list-style: none;
  margin: 0;
  padding: 0;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm, 6px);
}
.salida-envios li {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 10px 12px;
  border-bottom: 1px solid #edf0f4;
}
.salida-envios li:last-child {
  border-bottom: 0;
}
.salida-envios li > div {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
  overflow-wrap: anywhere;
}
.salida-destino {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  color: var(--muted);
}
.salida-estado {
  flex: none;
  display: inline-flex;
  align-items: center;
  gap: 5px;
  font-weight: 600;
  color: var(--muted);
}
.salida-estado.escaneado {
  color: #956511;
}
.salida-estado.ok {
  color: #227955;
}
.salida-estado.mal {
  color: #b42318;
}
.salida-resumen {
  margin-right: auto;
  color: var(--muted);
  font-weight: 600;
}

@media (max-width: 1023px) {
  .asignar-seleccion,
  :global(.is-collapsed) .asignar-seleccion {
    left: 12px;
    right: 12px;
  }
}
@media (max-width: 720px) {
  .asignar-seleccion {
    flex-wrap: wrap;
  }
  .asignar-seleccion .btn-accion {
    flex: 1 1 100%;
  }
}
/* Teléfono: en los popups, el estado de cada envío y su destino bajan debajo del número si no
   caben en la misma línea. */
@media (max-width: 480px) {
  .salida-envios li,
  .popup-envios li {
    flex-wrap: wrap;
    row-gap: 4px;
  }
  .salida-qr img {
    width: min(220px, 100%);
    height: auto;
    aspect-ratio: 1;
  }
}
</style>
