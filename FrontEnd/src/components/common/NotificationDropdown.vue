<script setup>
import { AlertTriangle, Bell } from "lucide-vue-next";
import { useAuthStore } from "@/stores/authStore";
import {
  RUTA_RECEPCION_CHOFER,
  RUTA_RESPALDO_TRAMITE,
  TIPO_SIN_EQUIPOS_PARA_RECOGER,
  TIPOS_A_RECEPCION_CHOFER,
} from "@/config/vistasTecnologia";

defineProps({ items: { type: Array, default: () => [] } });
const auth = useAuthStore();
// Envío sin recoger y traslado demorado: Trámite y Archivo actúa desde su pantalla; los demás
// perfiles (Global) abren el detalle del envío, como con los otros avisos TRAMITE_*.
const TIPOS_A_PANTALLA_TRAMITE = ["TRAMITE_SIN_RECOGER", "TRAMITE_TRASLADO_DEMORADO"];
// Las alertas de custodia, de Trámite y Archivo y las de GLPI piden actuar: van con su mensaje
// completo y en otro color.
const esCustodia = (item) => /^(CUSTODIA_|TRAMITE_|SEDE_|GLPI_)/.test(String(item.tipo));
// Los equipos por recoger se recogen desde la vista de Trámite y Archivo. Un aviso sin envío
// ("GLPI responde de nuevo") lleva a donde se actúa: Configuración. El envío sin equipos para
// recoger es de Tecnología: lleva a donde se recibe (En revisión, sección de respaldo abierta).
// Lo que el chofer dejó en la sede sin confirmar: a la bandeja (el problema al recibirlo, al detalle).
const destino = (item) => {
  if (item.tipo === "ENVIO_DISPONIBLE_TRAMITE") return "/tramite";
  if (item.tipo === TIPO_SIN_EQUIPOS_PARA_RECOGER) return RUTA_RESPALDO_TRAMITE;
  if (TIPOS_A_RECEPCION_CHOFER.includes(item.tipo)) return RUTA_RECEPCION_CHOFER;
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
