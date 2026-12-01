<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRouter } from "vue-router";
import { RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import Pagination from "@/components/common/Pagination.vue";
import { aPagina, filas } from "@/services/paginacion";
import BaseCard from "@/components/common/BaseCard.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import { notificacionService } from "@/services/notificacionService";
import { useAuthStore } from "@/stores/authStore";
import { useUiStore } from "@/stores/uiStore";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import {
  RUTA_RECEPCION_CHOFER,
  RUTA_RESPALDO_TRAMITE,
  TIPO_SIN_EQUIPOS_PARA_RECOGER,
  TIPO_TECNOLOGIA_SIN_CONFIRMAR,
  TIPOS_A_PANTALLA_TRAMITE,
  TIPOS_A_RECEPCION_CHOFER,
  esEntregadoPorTramite,
  rutaRecibirDeTramite,
  rutaTecnologiaSinConfirmar,
} from "@/config/vistasTecnologia";

// Una sola pantalla para todos los perfiles: qué avisos entran lo decide el servidor por el
// perfil. El Global (superadministrador) ve todos y es el único con filtros y con historial.
const router = useRouter();
const auth = useAuthStore();
const ui = useUiStore();
const loading = ref(true);
const rows = ref([]);
const page = ref(1);
const pageSize = 10;
const totalItems = ref(0);

const TIPOS = [
  { valor: "", texto: "Todos los tipos" },
  { valor: "ENVIO_DISPONIBLE_TECNOLOGIA", texto: "Envío listo para retirar (Tecnología)" },
  { valor: "ENVIO_DISPONIBLE_TRAMITE", texto: "Equipos por recoger (Trámite y Archivo)" },
  { valor: "TRAMITE_SIN_RECOGER", texto: "Envío sin recoger (Trámite y Archivo)" },
  { valor: "TRAMITE_TRASLADO_DEMORADO", texto: "Traslado demorado (Trámite y Archivo)" },
  { valor: "TRAMITE_FALTANTE_EN_RECOGIDA", texto: "Faltante al recoger (Trámite y Archivo)" },
  { valor: "TRAMITE_RECEPCION_SIN_TRAMITE", texto: "Recibido sin Trámite (Trámite y Archivo)" },
  {
    valor: "TRAMITE_SIN_EQUIPOS_PARA_RECOGER",
    texto: "Envío sin equipos para recoger (Tecnología)",
  },
  { valor: "CUSTODIA_ESCANEO_SIN_CONFIRMAR", texto: "Chofer sin confirmar" },
  { valor: "CUSTODIA_QR_VENCIDO", texto: "QR vencido" },
  { valor: "CUSTODIA_RECEPCION_PENDIENTE", texto: "Recepción pendiente en filial" },
  { valor: "CUSTODIA_INCIDENCIA_EN_RUTA", texto: "Problema en el camino / cambio rechazado" },
  { valor: "CUSTODIA_FALTANTE_EN_CAMBIO", texto: "Faltan equipos tras un cambio de chofer" },
  { valor: "SEDE_SIN_CONFIRMAR", texto: "Entrega del chofer sin confirmar (Transportación)" },
  {
    valor: "SEDE_PROBLEMA_EN_RECEPCION",
    texto: "Problema al recibir del chofer (Transportación)",
  },
  {
    valor: "TECNOLOGIA_SIN_CONFIRMAR",
    texto: "Entrega de Trámite sin confirmar (Tecnología y Trámite y Archivo)",
  },
  {
    valor: "TRAMITE_PROBLEMA_EN_TECNOLOGIA",
    texto: "Problema al recibir en Tecnología (Trámite y Archivo)",
  },
  { valor: "GLPI_TICKET_RECHAZADO", texto: "Ticket rechazado por GLPI" },
  { valor: "GLPI_TICKET_SIN_VALIDAR", texto: "Tickets sin validar en GLPI" },
  { valor: "GLPI_RESPONDE", texto: "GLPI responde de nuevo" },
];
const tipo = ref("");
const buscar = ref("");
const incluirResueltas = ref(false);

const titulo = computed(() =>
  auth.perfilNombre === "Tecnologia" ? "Notificaciones de Tecnología" : "Notificaciones",
);
const subtitulo = computed(() => {
  if (auth.esGlobal)
    return "Todos los avisos del sistema: Tecnología, Trámite y Archivo y custodia de los choferes";
  if (auth.perfilNombre === "Tecnologia")
    return "Avisos de envíos que Transportación ya recibió y están listos para retirar";
  if (auth.perfilNombre === "TramiteArchivo")
    return "Avisos de envíos que llegaron a Transportación y están listos para recoger";
  return "Alertas de custodia: chofer sin confirmar, QR vencido, recepción pendiente, entregas en la sede sin confirmar y problemas en el camino";
});

const columns = computed(() => [
  { key: "title", label: "Notificación" },
  { key: "message", label: "Mensaje" },
  { key: "shipment", label: "Envío" },
  ...(auth.esGlobal ? [{ key: "destino", label: "Para" }] : []),
  ...(auth.esGlobal && incluirResueltas.value ? [{ key: "estado", label: "Estado" }] : []),
  { key: "created", label: "Recibida" },
]);

// Los equipos por recoger se recogen desde la vista de Trámite y Archivo. Un aviso sin envío
// ("GLPI responde de nuevo") lleva a donde se actúa: Configuración. Los avisos de
// TIPOS_A_PANTALLA_TRAMITE: Trámite y Archivo va a su pantalla (no puede abrir el detalle); Global
// abre el detalle del envío. El envío sin equipos para recoger lleva a donde Tecnología lo recibe.
// Lo que el chofer dejó en la sede sin confirmar: a la bandeja (el problema al recibirlo, al detalle).
// Lo que Trámite entregó en Tecnología sin confirmar: Tecnología a "Recibir de Trámite" con el envío
// marcado, Trámite y Archivo a su pantalla. El problema al recibirlo (TRAMITE_PROBLEMA_EN_TECNOLOGIA):
// Trámite y Archivo a /tramite, Global al detalle.
// El aviso de que Trámite dejó el envío en Tecnología: a "Recibir de Trámite", donde se confirma.
const verAviso = (row) => {
  if (row.tipo === "ENVIO_DISPONIBLE_TRAMITE") return router.push("/tramite");
  if (row.envioId && esEntregadoPorTramite(row.tipo, row.title))
    return router.push(rutaRecibirDeTramite(row.envioId));
  if (row.tipo === TIPO_SIN_EQUIPOS_PARA_RECOGER) return router.push(RUTA_RESPALDO_TRAMITE);
  if (TIPOS_A_RECEPCION_CHOFER.includes(row.tipo)) return router.push(RUTA_RECEPCION_CHOFER);
  if (row.tipo === TIPO_TECNOLOGIA_SIN_CONFIRMAR)
    return router.push(rutaTecnologiaSinConfirmar(row.envioId, auth.perfilNombre));
  if (auth.perfilNombre === "TramiteArchivo" && TIPOS_A_PANTALLA_TRAMITE.includes(row.tipo))
    return router.push("/tramite");
  return router.push(
    row.envioId ? `/envios/${row.envioId}` : "/administracion/configuracion?seccion=glpi",
  );
};
const DESTINOS = {
  TECNOLOGIA: "Tecnología",
  TRAMITE: "Trámite y Archivo",
  TRANSPORTACION: "Filial y Transportación",
  GLOBAL: "Administración",
};

async function load() {
  loading.value = true;
  try {
    const params = { page: page.value, pageSize };
    if (auth.esGlobal) {
      if (tipo.value) params.tipo = tipo.value;
      if (buscar.value.trim()) params.buscar = buscar.value.trim();
      if (incluirResueltas.value) params.incluirResueltas = true;
    }
    const pagina = await notificacionService.mias(params);
    totalItems.value = aPagina(pagina).totalItems;
    rows.value = filas(pagina).map((item) => ({
      id: item.notificacionId,
      envioId: item.envioId,
      tipo: item.tipo,
      title: item.titulo,
      shipment: item.numeroEnvio || "—",
      destino: DESTINOS[item.destinatarioRol] || item.destinatarioRol,
      estado: item.pendiente ? "Pendiente" : "Resuelta",
      created: new Date(item.fechaCreacion).toLocaleString("es-DO"),
      message: item.mensaje,
    }));
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible cargar las notificaciones.", "error");
  } finally {
    loading.value = false;
  }
}

function filtrar() {
  if (page.value === 1) load();
  else page.value = 1;
}

onMounted(load);
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(load);
watch(page, load);
watch([tipo, incluirResueltas], filtrar);
</script>

<template>
  <div>
    <PageHeader :title="titulo" :subtitle="subtitulo">
      <button class="btn btn-ghost" :disabled="loading" @click="load">
        <RefreshCw :size="15" /> Actualizar
      </button>
    </PageHeader>
    <div v-if="auth.esGlobal" class="simple-toolbar filtros-notificaciones">
      <select v-model="tipo" class="form-control" aria-label="Tipo de notificación">
        <option v-for="opcion in TIPOS" :key="opcion.valor" :value="opcion.valor">
          {{ opcion.texto }}
        </option>
      </select>
      <input
        v-model="buscar"
        class="form-control"
        placeholder="Número de envío"
        @keyup.enter="filtrar"
      />
      <label class="incluir-resueltas">
        <input v-model="incluirResueltas" type="checkbox" /> Incluir resueltas
      </label>
      <button class="btn btn-primary" :disabled="loading" @click="filtrar">Buscar</button>
    </div>
    <BaseCard :title="incluirResueltas ? 'Avisos' : 'Avisos pendientes'" :padded="false">
      <BaseTable :columns="columns" :rows="rows" :loading="loading" @view="verAviso" />
      <Pagination
        :page="page"
        :total="totalItems"
        :page-size="pageSize"
        @update:page="page = $event"
      />
    </BaseCard>
  </div>
</template>

<style scoped>
.filtros-notificaciones {
  flex-wrap: wrap;
  align-items: center;
}
.incluir-resueltas {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  white-space: nowrap;
}
</style>
