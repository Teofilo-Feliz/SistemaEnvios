<script setup>
import { computed, onMounted, ref } from "vue";
import { Info } from "lucide-vue-next";
import Interruptor from "./Interruptor.vue";
import { parametroService } from "@/services/parametroService";
import { useUiStore } from "@/stores/uiStore";
import { useReglasStore } from "@/stores/reglasStore";
import { confirmAction } from "@/utils/confirm";
import { fechaHora } from "@/utils/fechas";

/**
 * El sonido de las notificaciones nuevas, para todo el sistema. Apagado, no suena para nadie;
 * encendido, cada usuario puede todavía silenciarlo en su dispositivo desde Preferencias.
 */
const emit = defineEmits(["cambio"]);
const CODIGO = "SONIDO_NOTIFICACIONES_ACTIVO";

const ui = useUiStore();
const reglas = useReglasStore();
const parametro = ref(null);
const cargado = ref(false);
const cambiando = ref(false);
const activo = computed(() => parametro.value?.valor !== 0);

async function cargar() {
  try {
    const lista = (await parametroService.listarNotificaciones()).data;
    parametro.value = lista.find((p) => p.codigo === CODIGO) || null;
  } catch (e) {
    ui.notify(
      e.userMessage || "No fue posible consultar el sonido de las notificaciones.",
      "error",
    );
  } finally {
    cargado.value = true;
  }
}

async function alternar() {
  const encender = !activo.value;
  if (
    !(await confirmAction({
      title: encender ? "¿Encender el sonido?" : "¿Apagar el sonido?",
      html: encender
        ? "<p>Las notificaciones nuevas sonarán otra vez para quien lo tenga encendido en sus preferencias.</p>"
        : "<p>Ninguna notificación nueva sonará, para ningún usuario. La campana y los avisos siguen igual, solo sin sonido.</p>",
      icon: encender ? "question" : "warning",
      confirmText: encender ? "Encender" : "Apagar",
    }))
  )
    return;
  cambiando.value = true;
  try {
    await parametroService.actualizar(CODIGO, encender ? 1 : 0);
    ui.notify(encender ? "Sonido encendido." : "Sonido apagado.", "success");
    emit("cambio");
    // El sonido de este navegador sigue el cambio sin tener que recargar.
    reglas.refrescar();
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el sonido.", "error");
  } finally {
    cambiando.value = false;
  }
}

onMounted(cargar);
</script>

<template>
  <div v-if="!cargado" class="cfg-block"><div class="cfg-empty">Cargando…</div></div>
  <div v-else-if="!parametro" class="cfg-block">
    <div class="cfg-empty">
      <strong>No está configurado el sonido</strong>
      Falta ejecutar el script de más configurables en la base de datos. Mientras tanto, el sonido
      queda encendido.
    </div>
  </div>
  <template v-else>
    <div class="cfg-block">
      <div class="cfg-hero" :class="{ 'is-off': !activo }">
        <div>
          <h3 v-if="activo">Las notificaciones nuevas suenan</h3>
          <h3 v-else>Las notificaciones no suenan</h3>
          <p v-if="activo">
            Cuando llega un aviso nuevo a la campana suena un tono breve, distinto para las alertas
            urgentes. Cada usuario puede silenciarlo en su dispositivo.
          </p>
          <p v-else>
            Ningún aviso nuevo suena, para ningún usuario. La campana y los avisos siguen
            funcionando igual.
          </p>
          <p v-if="parametro.fechaModificacion" class="ultimo">
            Último cambio el {{ fechaHora(parametro.fechaModificacion)
            }}<template v-if="parametro.modificadoPor"> por {{ parametro.modificadoPor }}</template
            >.
          </p>
        </div>
        <div class="cfg-hero-state">
          <span>{{ activo ? "Encendido" : "Apagado" }}</span>
          <Interruptor
            :activo="activo"
            :disabled="cambiando"
            etiqueta="Sonido de las notificaciones nuevas"
            @alternar="alternar"
          />
        </div>
      </div>
    </div>

    <div class="cfg-note informativa">
      <Info :size="16" />
      <span>
        Este es el interruptor general. Encendido, cada usuario decide en sus Preferencias si quiere
        oírlo en su dispositivo; apagado aquí, no suena para nadie.
      </span>
    </div>
  </template>
</template>

<style scoped>
.ultimo {
  font-size: 13px !important;
  color: var(--muted) !important;
}
.informativa {
  border-color: #cfdde5;
  background: #f1f6f9;
  color: #3d5f70;
}
</style>
