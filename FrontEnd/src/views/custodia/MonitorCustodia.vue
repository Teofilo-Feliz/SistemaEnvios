<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { useRouter } from "vue-router";
import {
  BellRing,
  Download,
  MapPin,
  PackageMinus,
  RefreshCw,
  ScanLine,
  Search,
  ShieldAlert,
  Truck,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import ResumenAnimado from "@/components/common/ResumenAnimado.vue";
import EmptyState from "@/components/common/EmptyState.vue";
import ModalCard from "@/components/common/ModalCard.vue";
import LineaDeTiempoEnvio from "@/components/custodia/LineaDeTiempoEnvio.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import Pagination from "@/components/common/Pagination.vue";
import { custodiaService } from "@/services/custodiaService";
import { catalogoService } from "@/services/catalogoService";
import { aPagina, filas } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { useAuthStore } from "@/stores/authStore";
import { useReglasStore } from "@/stores/reglasStore";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { colorEvento, enlaceMapa, EVENTOS_CUSTODIA } from "@/utils/eventosCustodia";

// Qué pasó con la custodia de los envíos: indicadores del día arriba, y abajo cada escaneo,
// confirmación y alerta con sus filtros. Cada perfil ve lo de su alcance (lo decide el backend).
const ui = useUiStore();
const router = useRouter();
const auth = useAuthStore();
const reglas = useReglasStore().reglas;

// Día calendario local (el navegador está en hora de RD, igual que el backend cuenta "hoy").
const dia = (fecha) => fecha.toLocaleDateString("en-CA");
const hace = (dias) => {
  const d = new Date();
  d.setDate(d.getDate() - dias);
  return dia(d);
};

const filtros = reactive({
  // Los últimos N días contando hoy; N lo fija el superadministrador (Límites de operación).
  desde: hace(reglas.diasHistorialPorDefecto - 1),
  hasta: hace(0),
  ubicacionId: "",
  choferInternoId: "",
  tipo: "",
  numeroEnvio: "",
});
const indicadores = ref(null);
const eventos = ref([]);
const cargando = ref(true);
const exportando = ref(false);
const page = ref(1);
const pageSize = 20;
const totalItems = ref(0);
const ubicaciones = ref([]);
const choferes = ref([]);

// La filial solo ve lo suyo: elegir otra filial no le serviría de nada.
const filtraPorFilial = computed(() => auth.perfilNombre !== "Filial");

// Los filtros de la última búsqueda: paginar y exportar usan estos, no lo que se esté
// cambiando en los selectores sin haber pulsado "Buscar".
const aplicados = ref(null);
// El envío cuya línea de tiempo se está viendo. Se abre aquí y no en el detalle: el monitor
// muestra envíos que ya llegaron, y su detalle puede no estar al alcance del perfil.
const envioAbierto = ref(null);

const leerFiltros = () => ({
  desde: filtros.desde || undefined,
  hasta: filtros.hasta || undefined,
  ubicacionId: filtros.ubicacionId || undefined,
  choferInternoId: filtros.choferInternoId || undefined,
  tipo: filtros.tipo || undefined,
  numeroEnvio: filtros.numeroEnvio.trim() || undefined,
});

const fecha = (valor) =>
  valor
    ? new Date(valor).toLocaleString("es-DO", {
        day: "2-digit",
        month: "short",
        hour: "2-digit",
        minute: "2-digit",
      })
    : "—";

async function cargarIndicadores() {
  try {
    const { data } = await custodiaService.indicadores();
    indicadores.value = data;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los indicadores.", "error");
  }
}

async function cargarEventos() {
  cargando.value = true;
  try {
    const respuesta = await custodiaService.eventos({
      ...aplicados.value,
      page: page.value,
      pageSize,
    });
    eventos.value = filas(respuesta);
    totalItems.value = aPagina(respuesta).totalItems;
  } catch (e) {
    // Sin esto quedaban las filas de la búsqueda anterior bajo los filtros nuevos.
    eventos.value = [];
    totalItems.value = 0;
    ui.notify(e.userMessage || "No fue posible cargar los eventos.", "error");
  } finally {
    cargando.value = false;
  }
}

// Filtrar vuelve a la primera página: quedarse en la 7 de un resultado nuevo parece "no hay nada".
function buscar() {
  aplicados.value = leerFiltros();
  if (page.value === 1) cargarEventos();
  else page.value = 1;
}

async function exportar() {
  exportando.value = true;
  try {
    const respuesta = await custodiaService.exportar(aplicados.value);
    const nombre =
      /filename="?([^";]+)"?/.exec(respuesta.headers["content-disposition"] || "")?.[1] ||
      `custodia_${filtros.desde}_${filtros.hasta}.csv`;
    const url = URL.createObjectURL(respuesta.data);
    const enlace = document.createElement("a");
    enlace.href = url;
    enlace.download = nombre;
    enlace.click();
    // Más tarde: revocarlo justo después del clic cancela la descarga en algunos navegadores.
    setTimeout(() => URL.revokeObjectURL(url), 10000);
  } catch (e) {
    // Con responseType "blob" el error también llega como Blob: el mensaje del backend va dentro.
    let mensaje = e.userMessage;
    if (e.response?.data instanceof Blob) {
      try {
        const cuerpo = JSON.parse(await e.response.data.text());
        mensaje = cuerpo.detail || cuerpo.message || mensaje;
      } catch {
        /* sin cuerpo legible: queda el mensaje genérico */
      }
    }
    ui.notify(mensaje || "No fue posible exportar los eventos.", "error");
  } finally {
    exportando.value = false;
  }
}

// Los selectores son ayuda, no requisito: si un catálogo no carga, se filtra sin él.
async function cargarCatalogos() {
  const [u, c] = await Promise.allSettled([
    filtraPorFilial.value ? catalogoService.allLocations() : Promise.resolve([]),
    catalogoService.allInternalDrivers(),
  ]);
  if (u.status === "fulfilled") ubicaciones.value = u.value;
  if (c.status === "fulfilled") choferes.value = c.value;
}

function actualizar() {
  aplicados.value ??= leerFiltros();
  cargarIndicadores();
  cargarEventos();
}

// Los indicadores en tarjetas. Los de hoy filtran la tabla de abajo por ese evento y por hoy;
// "Alertas abiertas" lleva a los avisos, donde se atienden; los escaneados sin confirmar son lo
// pendiente ahora (no un evento de hoy) y solo informan.
const TARJETA_TIPO = { intentos: "ESCANEO_NO_AUTORIZADO", retiros: "RETIRO_DECLARADO" };
const resumen = computed(() => {
  const i = indicadores.value;
  return [
    {
      clave: "escaneados",
      texto: "escaneados sin confirmar",
      cantidad: i?.escaneadosSinConfirmar ?? 0,
      tono: "aviso",
      icono: ScanLine,
      inerte: true,
      ayuda: "Entregas que el chofer escaneó y aún no confirma, en este momento.",
    },
    {
      clave: "intentos",
      texto: "intentos no autorizados hoy",
      cantidad: i?.intentosNoAutorizadosHoy ?? 0,
      tono: "error",
      icono: ShieldAlert,
    },
    {
      clave: "retiros",
      texto: "retiros declarados hoy",
      cantidad: i?.retirosDeclaradosHoy ?? 0,
      tono: "error",
      icono: PackageMinus,
    },
    {
      clave: "alertas",
      texto: "alertas abiertas",
      cantidad: i?.alertasAbiertas ?? 0,
      tono: "aviso",
      icono: BellRing,
      ayuda: "Abrir los avisos para atenderlas",
    },
  ];
});
const tarjeta = computed({
  get() {
    const a = aplicados.value;
    const hoy = hace(0);
    if (!a?.tipo || a.desde !== hoy || a.hasta !== hoy) return "";
    return Object.keys(TARJETA_TIPO).find((k) => TARJETA_TIPO[k] === a.tipo) ?? "";
  },
  set(clave) {
    if (clave === "alertas") {
      router.push("/notificaciones");
      return;
    }
    if (TARJETA_TIPO[clave]) {
      filtros.tipo = TARJETA_TIPO[clave];
      filtros.desde = filtros.hasta = hace(0);
    } else {
      // Quitar el filtro: el tipo fuera y el rango de siempre.
      filtros.tipo = "";
      filtros.desde = hace(reglas.diasHistorialPorDefecto - 1);
      filtros.hasta = hace(0);
    }
    buscar();
  },
});

// Tocar un chofer de la lista muestra sus eventos (y otra vez, quita el filtro).
const choferFiltrado = computed(() => aplicados.value?.choferInternoId ?? "");
function verChofer(id) {
  filtros.choferInternoId = choferFiltrado.value === id ? "" : id;
  buscar();
}

onMounted(() => {
  actualizar();
  cargarCatalogos();
});
watch(page, cargarEventos);
useRefrescoAlVolver(actualizar);
useConsultaPeriodica(cargarIndicadores, 60000);
</script>

<template>
  <div>
    <PageHeader
      title="Monitor de custodia"
      subtitle="Quién tuvo cada envío y qué pasó: escaneos, confirmaciones y alertas"
    >
      <button class="btn btn-ghost" :disabled="exportando" @click="exportar">
        <Download :size="15" /> Exportar
      </button>
      <button class="btn btn-ghost" :disabled="cargando" @click="actualizar">
        <RefreshCw :size="15" /> Actualizar
      </button>
    </PageHeader>

    <ResumenAnimado
      v-if="indicadores"
      v-model:seleccionado="tarjeta"
      class="indicadores"
      :items="resumen"
      seleccionable
      etiqueta="Indicadores; toca uno para ver esos eventos"
    />

    <BaseCard v-if="indicadores?.choferes?.length" title="Choferes con envíos a su cargo">
      <ul class="choferes">
        <li v-for="c in indicadores.choferes" :key="c.choferInternoId">
          <button
            type="button"
            class="chofer"
            :class="{ elegido: choferFiltrado === c.choferInternoId }"
            :aria-pressed="choferFiltrado === c.choferInternoId"
            :title="
              choferFiltrado === c.choferInternoId
                ? 'Quitar el filtro'
                : `Ver los eventos de ${c.nombreCompleto}`
            "
            @click="verChofer(c.choferInternoId)"
          >
            <span class="chofer-icono" aria-hidden="true"><Truck :size="18" /></span>
            <span class="chofer-datos">
              <strong>{{ c.nombreCompleto }}</strong>
              <small>Último movimiento: {{ fecha(c.ultimoEvento) }}</small>
            </span>
            <span class="chofer-envios" :title="`${c.envios} envío(s) a su cargo`">{{
              c.envios
            }}</span>
          </button>
        </li>
      </ul>
    </BaseCard>

    <!-- Cada filtro con su nombre arriba, como en los historiales; Buscar cierra la fila. -->
    <form class="filtros base-card" @submit.prevent="buscar">
      <label class="campo">
        <span>Desde</span>
        <input v-model="filtros.desde" type="date" class="form-control" :max="filtros.hasta" />
      </label>
      <label class="campo">
        <span>Hasta</span>
        <input v-model="filtros.hasta" type="date" class="form-control" :min="filtros.desde" />
      </label>
      <label v-if="filtraPorFilial" class="campo ancho">
        <span>Filial</span>
        <select v-model="filtros.ubicacionId" class="form-control">
          <option value="">Todas las filiales</option>
          <option v-for="u in ubicaciones" :key="u.ubicacionId" :value="u.ubicacionId">
            {{ u.nombre }}
          </option>
        </select>
      </label>
      <label class="campo ancho">
        <span>Chofer</span>
        <select v-model="filtros.choferInternoId" class="form-control">
          <option value="">Todos los choferes</option>
          <option v-for="c in choferes" :key="c.choferInternoId" :value="c.choferInternoId">
            {{ c.nombreCompleto }}
          </option>
        </select>
      </label>
      <label class="campo ancho">
        <span>Evento</span>
        <select v-model="filtros.tipo" class="form-control">
          <option value="">Todos los eventos</option>
          <option v-for="(texto, codigo) in EVENTOS_CUSTODIA" :key="codigo" :value="codigo">
            {{ texto }}
          </option>
        </select>
      </label>
      <label class="campo">
        <span>Envío</span>
        <input v-model="filtros.numeroEnvio" class="form-control" placeholder="Número de envío" />
      </label>
      <button type="submit" class="btn btn-primary buscar" :disabled="cargando">
        <Search :size="15" /> Buscar
      </button>
    </form>

    <BaseCard :padded="false">
      <div v-if="cargando" class="page-loading">Cargando eventos…</div>
      <EmptyState
        v-else-if="!eventos.length"
        title="Sin eventos con estos filtros"
        text="Prueba con otras fechas, otro tipo de evento o quita el filtro del chofer."
      />
      <div v-else class="table-responsive">
        <table class="data-table">
          <thead>
            <tr>
              <th>Fecha</th>
              <th>Envío</th>
              <th>Evento</th>
              <th>Chofer asignado</th>
              <th>Usuario</th>
              <th>Ruta</th>
              <th>Observaciones</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="x in eventos" :key="x.eventoCustodiaId">
              <td data-label="Fecha">{{ fecha(x.fecha) }}</td>
              <td data-label="Envío">
                <button
                  type="button"
                  class="enlace cell-strong"
                  title="Ver la línea de tiempo"
                  @click="envioAbierto = x"
                >
                  {{ x.numeroEnvio }}
                </button>
              </td>
              <td data-label="Evento">
                <span class="evento" :class="colorEvento(x.tipo)">{{ x.titulo }}</span>
                <a
                  v-if="enlaceMapa(x)"
                  :href="enlaceMapa(x)"
                  target="_blank"
                  rel="noopener"
                  class="mapa"
                  ><MapPin :size="13" /> Ver en mapa</a
                >
              </td>
              <td data-label="Chofer">{{ x.nombreChofer || "—" }}</td>
              <td data-label="Usuario">{{ x.usuario }}</td>
              <td data-label="Ruta">{{ x.origen }} → {{ x.destino }}</td>
              <td data-label="Observaciones" class="obs">{{ x.observaciones || "—" }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </BaseCard>
    <Pagination
      :page="page"
      :total="totalItems"
      :page-size="pageSize"
      @update:page="page = $event"
    />
    <ModalCard
      :open="Boolean(envioAbierto)"
      eyebrow="Línea de tiempo"
      :title="envioAbierto?.numeroEnvio || ''"
      width="640px"
      @close="envioAbierto = null"
    >
      <LineaDeTiempoEnvio v-if="envioAbierto" :envio-id="envioAbierto.envioId" />
      <router-link v-if="envioAbierto" :to="`/envios/${envioAbierto.envioId}`" class="btn btn-ghost"
        >Abrir el envío</router-link
      >
    </ModalCard>
  </div>
</template>

<style scoped>
.indicadores {
  margin-bottom: 16px;
}
.choferes {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(270px, 1fr));
  gap: 10px;
  margin: 0;
  padding: 0;
  list-style: none;
}
.choferes li {
  display: grid;
  min-width: 0;
}
/* Cada chofer, una fila tocable: camión, nombre y último movimiento, y cuántos lleva. */
.chofer {
  display: flex;
  align-items: center;
  gap: 10px;
  width: 100%;
  padding: 10px 12px;
  border: 1px solid var(--border);
  border-radius: 10px;
  background: #fff;
  color: var(--ink);
  font: inherit;
  text-align: left;
  cursor: pointer;
  transition:
    border-color 160ms ease,
    box-shadow 160ms ease;
}
.chofer:hover {
  border-color: var(--primary);
}
.chofer:focus-visible {
  outline: 3px solid var(--primary);
  outline-offset: 2px;
}
.chofer.elegido {
  border-color: var(--primary);
  box-shadow: 0 0 0 2px var(--primary);
}
.chofer-icono {
  display: grid;
  flex: none;
  place-items: center;
  width: 34px;
  height: 34px;
  border-radius: 9px;
  background: #eef4f8;
  color: var(--primary);
}
.chofer-datos {
  display: grid;
  flex: 1;
  min-width: 0;
}
.chofer-datos small {
  overflow: hidden;
  color: #5b6779;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.chofer-envios {
  flex: none;
  min-width: 28px;
  padding: 3px 8px;
  border-radius: 999px;
  background: var(--primary);
  color: #fff;
  font-size: 13px;
  font-weight: 700;
  text-align: center;
  font-variant-numeric: tabular-nums;
}
@media (prefers-reduced-motion: reduce) {
  .chofer {
    transition: none;
  }
}
/* Los filtros en una franja: a lo ancho en la PC; en el teléfono, de a dos o a todo el ancho. */
.filtros {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 12px 14px;
  margin: 16px 0 14px;
  padding: 14px 16px;
}
.campo {
  display: grid;
  gap: 5px;
  flex: 1 1 150px;
  min-width: 0;
  color: var(--muted);
  font-size: 12px;
  font-weight: 600;
}
.campo.ancho {
  flex: 1.4 1 190px;
}
.buscar {
  flex: none;
}
.evento {
  display: inline-block;
  padding: 2px 8px;
  border-radius: 999px;
  font-size: 13px;
  font-weight: 600;
  background: #eef1f4;
  color: #3d4b55;
}
.evento.rojo {
  background: #fdecec;
  color: #8a1c22;
}
.evento.ambar {
  background: #fff3dc;
  color: #8a5300;
}
.evento.verde {
  background: #e6f4ea;
  color: #1f6b3a;
}
.mapa {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  margin-left: 6px;
  font-size: 13px;
}
.enlace {
  padding: 0;
  border: 0;
  background: none;
  color: inherit;
  text-decoration: underline;
  cursor: pointer;
}
.obs {
  max-width: 320px;
  white-space: pre-line;
  overflow-wrap: anywhere;
}
.chofer-datos strong {
  overflow-wrap: anywhere;
}
/* Teléfono (la tabla se vuelve tarjetas en main.css): la etiqueta queda a la izquierda y el
   evento con su enlace al mapa, o una observación larga, bajan a otra línea a la derecha en vez
   de desbordar la tarjeta. */
@media (max-width: 720px) {
  .data-table td {
    flex-wrap: wrap;
    justify-content: flex-end;
    row-gap: 4px;
    overflow-wrap: anywhere;
  }
  .data-table td::before {
    margin-right: auto;
  }
  .obs {
    max-width: none;
  }
  .campo {
    flex: 1 1 calc(50% - 7px);
  }
  .campo.ancho,
  .buscar {
    flex: 1 1 100%;
  }
  .buscar {
    justify-content: center;
  }
}
</style>
