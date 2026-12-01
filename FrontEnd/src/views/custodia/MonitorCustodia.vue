<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { Download, MapPin, RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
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

    <div class="indicadores">
      <div class="indicador" :class="{ ambar: indicadores?.escaneadosSinConfirmar }">
        <span class="valor">{{ indicadores?.escaneadosSinConfirmar ?? "—" }}</span>
        <span class="nombre">Escaneados sin confirmar</span>
      </div>
      <div class="indicador" :class="{ rojo: indicadores?.intentosNoAutorizadosHoy }">
        <span class="valor">{{ indicadores?.intentosNoAutorizadosHoy ?? "—" }}</span>
        <span class="nombre">Intentos no autorizados hoy</span>
      </div>
      <div class="indicador" :class="{ rojo: indicadores?.retirosDeclaradosHoy }">
        <span class="valor">{{ indicadores?.retirosDeclaradosHoy ?? "—" }}</span>
        <span class="nombre">Retiros declarados hoy</span>
      </div>
      <div class="indicador" :class="{ ambar: indicadores?.alertasAbiertas }">
        <span class="valor">{{ indicadores?.alertasAbiertas ?? "—" }}</span>
        <span class="nombre">Alertas abiertas</span>
      </div>
    </div>

    <BaseCard v-if="indicadores?.choferes?.length" title="Choferes con envíos a su cargo">
      <ul class="choferes">
        <li v-for="c in indicadores.choferes" :key="c.choferInternoId">
          <strong>{{ c.nombreCompleto }}</strong>
          <span>{{ c.envios }} envío(s)</span>
          <small>Último movimiento: {{ fecha(c.ultimoEvento) }}</small>
        </li>
      </ul>
    </BaseCard>

    <div class="simple-toolbar filtros">
      <label
        >Desde <input v-model="filtros.desde" type="date" class="form-control" :max="filtros.hasta"
      /></label>
      <label
        >Hasta <input v-model="filtros.hasta" type="date" class="form-control" :min="filtros.desde"
      /></label>
      <select
        v-if="filtraPorFilial"
        v-model="filtros.ubicacionId"
        class="form-control"
        aria-label="Filial"
      >
        <option value="">Todas las filiales</option>
        <option v-for="u in ubicaciones" :key="u.ubicacionId" :value="u.ubicacionId">
          {{ u.nombre }}
        </option>
      </select>
      <select v-model="filtros.choferInternoId" class="form-control" aria-label="Chofer">
        <option value="">Todos los choferes</option>
        <option v-for="c in choferes" :key="c.choferInternoId" :value="c.choferInternoId">
          {{ c.nombreCompleto }}
        </option>
      </select>
      <select v-model="filtros.tipo" class="form-control" aria-label="Tipo de evento">
        <option value="">Todos los eventos</option>
        <option v-for="(texto, codigo) in EVENTOS_CUSTODIA" :key="codigo" :value="codigo">
          {{ texto }}
        </option>
      </select>
      <input
        v-model="filtros.numeroEnvio"
        class="form-control"
        placeholder="Número de envío"
        @keyup.enter="buscar"
      />
      <button class="btn btn-primary" :disabled="cargando" @click="buscar">Buscar</button>
    </div>

    <BaseCard :padded="false">
      <div v-if="cargando" class="page-loading">Cargando eventos…</div>
      <div v-else-if="!eventos.length" class="empty-state">
        No hay eventos de custodia con estos filtros.
      </div>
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
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
  gap: 12px;
  margin-bottom: 16px;
}
.indicador {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 14px 16px;
  border: 1px solid var(--border);
  border-radius: 10px;
  background: #fff;
}
.indicador .valor {
  font-size: 28px;
  font-weight: 700;
  color: #2b3a44;
}
.indicador .nombre {
  color: #5b6779;
}
.indicador.rojo {
  border-color: #e7b3b6;
  background: #fff6f6;
}
.indicador.rojo .valor {
  color: #b4232a;
}
.indicador.ambar {
  border-color: #ecd29b;
  background: #fffaf0;
}
.indicador.ambar .valor {
  color: #9a5b00;
}
.choferes {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(220px, 1fr));
  gap: 10px;
  margin: 0;
  padding: 0;
  list-style: none;
}
.choferes li {
  display: flex;
  flex-direction: column;
}
.choferes small {
  color: #5b6779;
}
.filtros {
  flex-wrap: wrap;
  margin-top: 16px;
}
.filtros label {
  display: flex;
  align-items: center;
  gap: 6px;
  white-space: nowrap;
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
.choferes li {
  min-width: 0;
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
  .filtros label {
    flex: 1 1 150px;
    white-space: normal;
  }
}
</style>
