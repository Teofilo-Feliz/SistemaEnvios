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
 * El plan del día obligatorio. Encendido, la filial solo ve a los choferes que tienen su filial en
 * la ruta de hoy; apagado, elige entre todos los choferes activos, como siempre. Sin su fila en la
 * base (falta el script) vale apagado.
 */
const emit = defineEmits(["cambio"]);
const CODIGO = "PLAN_DIARIO_REQUERIDO";

const ui = useUiStore();
const reglas = useReglasStore();
const parametro = ref(null);
const cargado = ref(false);
const cambiando = ref(false);
const activo = computed(() => parametro.value?.valor === 1);

async function cargar() {
  try {
    const lista = (await parametroService.listarPlanDiario()).data;
    parametro.value = lista.find((p) => p.codigo === CODIGO) || null;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible consultar el plan del día.", "error");
  } finally {
    cargado.value = true;
  }
}

async function alternar() {
  const encender = !activo.value;
  if (
    !(await confirmAction({
      title: encender
        ? "¿Hacer obligatorio el plan del día?"
        : "¿Apagar el plan del día obligatorio?",
      html: encender
        ? "<p>Las filiales dejarán de ver a los choferes que no tienen su filial en la ruta de hoy.</p>"
        : "<p>Las filiales volverán a elegir entre todos los choferes activos.</p>",
      icon: encender ? "warning" : "question",
      confirmText: encender ? "Encender" : "Apagar",
    }))
  )
    return;
  cambiando.value = true;
  try {
    await parametroService.actualizar(CODIGO, encender ? 1 : 0);
    ui.notify(
      encender ? "Plan del día obligatorio encendido." : "Plan del día obligatorio apagado.",
      "success",
    );
    emit("cambio");
    // Las pantallas de este navegador siguen el cambio sin tener que recargar.
    reglas.refrescar();
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el plan del día.", "error");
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
      <strong>No está configurado el plan del día</strong>
      Falta ejecutar el script del plan del día en la base. Mientras tanto queda apagado.
    </div>
  </div>
  <template v-else>
    <div class="cfg-block">
      <div class="cfg-hero" :class="{ 'is-off': !activo }">
        <div>
          <h3 v-if="activo">La filial solo ve a los choferes de su ruta de hoy</h3>
          <h3 v-else>Las filiales eligen entre todos los choferes activos</h3>
          <p v-if="activo">
            Si hoy no tiene chofer programado, crea el envío sin chofer y puede pedir un viaje de
            emergencia.
          </p>
          <p v-else>
            El plan del día se puede llenar igual y el vehículo se registra en cada envío.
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
            etiqueta="Plan del día obligatorio"
            @alternar="alternar"
          />
        </div>
      </div>
    </div>

    <div class="cfg-note informativa">
      <Info :size="16" />
      <span>
        El día se cuenta en hora de República Dominicana. Esté como esté este interruptor, cada
        envío registra el vehículo del chofer cuando el chofer tiene plan para hoy.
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
