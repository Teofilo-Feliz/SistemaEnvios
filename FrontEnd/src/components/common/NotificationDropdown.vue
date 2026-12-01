<script setup>
import { AlertTriangle, Bell } from "lucide-vue-next";
import { useAuthStore } from "@/stores/authStore";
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

defineProps({
  items: { type: Array, default: () => [] },
  // Ids recién llegados (useAvisoDeNuevas): entran deslizándose y quedan resaltados unos segundos.
  nuevas: { type: Set, default: () => new Set() },
  // Ids que dejaron de ser nuevos hace un instante: su resaltado se desvanece.
  apagando: { type: Set, default: () => new Set() },
});
const auth = useAuthStore();
// Las alertas de custodia, de Trámite y Archivo y las de GLPI piden actuar: van con su mensaje
// completo y en otro color.
const esCustodia = (item) =>
  /^(CUSTODIA_|TRAMITE_|SEDE_|GLPI_)/.test(String(item.tipo)) ||
  item.tipo === TIPO_TECNOLOGIA_SIN_CONFIRMAR;
// Los equipos por recoger se recogen desde la vista de Trámite y Archivo. Un aviso sin envío
// ("GLPI responde de nuevo") lleva a donde se actúa: Configuración. El envío sin equipos para
// recoger es de Tecnología: lleva a donde se recibe (En revisión, sección de respaldo abierta).
// Lo que el chofer dejó en la sede sin confirmar: a la bandeja (el problema al recibirlo, al detalle).
// Los avisos de TIPOS_A_PANTALLA_TRAMITE: Trámite y Archivo a su pantalla (no puede abrir el
// detalle); Global, al detalle del envío.
// Lo que Trámite entregó en Tecnología sin confirmar: Tecnología a "Recibir de Trámite" con el envío
// marcado, Trámite y Archivo a su pantalla. El problema al recibirlo (TRAMITE_PROBLEMA_EN_TECNOLOGIA):
// Trámite y Archivo a /tramite, Global al detalle.
// El aviso de que Trámite dejó el envío en Tecnología: a "Recibir de Trámite", donde se confirma.
const destino = (item) => {
  if (item.tipo === "ENVIO_DISPONIBLE_TRAMITE") return "/tramite";
  if (item.envioId && esEntregadoPorTramite(item.tipo, item.titulo))
    return rutaRecibirDeTramite(item.envioId);
  if (item.tipo === TIPO_SIN_EQUIPOS_PARA_RECOGER) return RUTA_RESPALDO_TRAMITE;
  if (TIPOS_A_RECEPCION_CHOFER.includes(item.tipo)) return RUTA_RECEPCION_CHOFER;
  if (item.tipo === TIPO_TECNOLOGIA_SIN_CONFIRMAR)
    return rutaTecnologiaSinConfirmar(item.envioId, auth.perfilNombre);
  if (auth.perfilNombre === "TramiteArchivo" && TIPOS_A_PANTALLA_TRAMITE.includes(item.tipo))
    return "/tramite";
  return item.envioId ? `/envios/${item.envioId}` : "/administracion/configuracion?seccion=glpi";
};
const titulo = (item) => (item.numeroEnvio ? `${item.titulo} · ${item.numeroEnvio}` : item.titulo);
</script>

<template>
  <div class="dropdown-panel notifications">
    <div class="dropdown-heading"><strong>Notificaciones</strong></div>
    <div v-if="!items.length" class="notification-item">
      <Bell class="info" :size="18" />
      <div><p>No tienes notificaciones pendientes.</p></div>
    </div>
    <RouterLink
      v-for="item in items"
      :key="item.notificacionId"
      class="notification-item"
      :class="{
        'es-nueva': nuevas.has(item.notificacionId),
        'se-apaga': apagando.has(item.notificacionId),
      }"
      :to="destino(item)"
    >
      <AlertTriangle v-if="esCustodia(item)" class="warning" :size="18" />
      <Bell v-else class="info" :size="18" />
      <div>
        <p>{{ titulo(item) }}</p>
        <p v-if="esCustodia(item)" class="notification-detalle">{{ item.mensaje }}</p>
        <small>{{ new Date(item.fechaCreacion).toLocaleString("es-DO") }}</small>
      </div>
    </RouterLink>
    <RouterLink class="dropdown-footer" to="/notificaciones">Ver todas</RouterLink>
  </div>
</template>

<style scoped>
.notification-detalle {
  color: #5b6779;
  white-space: normal;
  margin-top: 2px !important;
}
</style>
