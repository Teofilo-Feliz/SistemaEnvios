<script setup>
import { onMounted, ref } from "vue";
import { Info } from "lucide-vue-next";
import Interruptor from "./Interruptor.vue";
import SeccionParentescos from "./SeccionParentescos.vue";
import { configuracionService } from "@/services/configuracionService";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction } from "@/utils/confirm";
import { fechaHora } from "@/utils/fechas";

/**
 * Transporte privado: la filial entrega el envío a un responsable que lo lleva directo a
 * Tecnología. Es el mismo tipo de transporte de "Transportes y choferes"; aquí solo el Global lo
 * activa o desactiva. Debajo, con el transporte privado activo, el catálogo de parentescos que se
 * eligen en él: apagado no hay nada que configurar, porque nadie los elige.
 */
const emit = defineEmits(["cambio"]);
const ui = useUiStore();
const estado = ref(null);
const cambiando = ref(false);

async function cargar() {
  try {
    estado.value = (await configuracionService.transportePrivado()).data;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible consultar el transporte privado.", "error");
  }
}

async function alternar() {
  const activar = !estado.value.activo;
  const enCurso = estado.value.enviosEnCurso;
  const html = activar
    ? "<p>Las filiales podrán volver a elegir transporte privado al asignar transporte a un envío.</p>"
    : `<p>Ningún envío nuevo podrá salir por transporte privado: la opción deja de aparecer al asignar transporte.</p><p>${
        enCurso
          ? `Los <strong>${enCurso}</strong> envío(s) que ya lo usan terminan su recorrido normal.`
          : "Ningún envío en curso lo usa ahora."
      }</p>`;
  if (
    !(await confirmAction({
      title: activar ? "¿Activar el transporte privado?" : "¿Desactivar el transporte privado?",
      html,
      icon: activar ? "question" : "warning",
      confirmText: activar ? "Activar" : "Desactivar",
    }))
  )
    return;
  cambiando.value = true;
  try {
    await configuracionService.cambiarTransportePrivado(activar);
    ui.notify(
      activar ? "Transporte privado activado." : "Transporte privado desactivado.",
      "success",
    );
    emit("cambio");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el transporte privado.", "error");
  } finally {
    cambiando.value = false;
  }
}

onMounted(cargar);
</script>

<template>
  <div v-if="!estado" class="cfg-block"><div class="cfg-empty">Cargando…</div></div>
  <div v-else-if="!estado.existe" class="cfg-block">
    <div class="cfg-empty">
      <strong>No existe el transporte privado</strong>
      La base no tiene el tipo de transporte con código PRIVADO.
    </div>
  </div>
  <template v-else>
    <div class="cfg-block">
      <div class="cfg-hero" :class="{ 'is-off': !estado.activo }">
        <div>
          <h3 v-if="estado.activo">Las filiales pueden enviar por su cuenta</h3>
          <h3 v-else>Solo se envía con Transportación</h3>
          <p v-if="estado.activo">
            Al asignar transporte, la filial puede elegir a una persona de confianza que lleva el
            envío directo a Tecnología.
          </p>
          <p v-else>
            La opción de transporte privado no aparece al asignar transporte. Todo envío nuevo sale
            con un chofer de Transportación.
          </p>
          <p v-if="estado.fechaModificacion" class="ultimo">
            Último cambio el {{ fechaHora(estado.fechaModificacion)
            }}<template v-if="estado.modificadoPor"> por {{ estado.modificadoPor }}</template
            >.
          </p>
        </div>
        <div class="cfg-hero-state">
          <span>{{ estado.activo ? "Activo" : "Desactivado" }}</span>
          <Interruptor
            :activo="estado.activo"
            :disabled="cambiando"
            etiqueta="Transporte privado"
            @alternar="alternar"
          />
        </div>
      </div>
    </div>

    <div v-if="estado.enviosEnCurso" class="cfg-note informativa">
      <Info :size="16" />
      <span>
        Hay {{ estado.enviosEnCurso }} envío(s) en curso con transporte privado. Si lo desactiva,
        esos envíos terminan su recorrido normal: nada queda trabado.
      </span>
    </div>

    <h3 class="subtitulo">Parentescos</h3>
    <SeccionParentescos v-if="estado.activo" @cambio="emit('cambio')" />
    <div v-else class="cfg-note informativa">
      <Info :size="16" />
      <span>
        Los parentescos se configuran con el transporte privado activo. La lista se conserva: al
        activarlo de nuevo aparece como estaba.
      </span>
    </div>
  </template>
</template>

<style scoped>
.ultimo {
  font-size: 13px !important;
  color: var(--muted) !important;
}
.subtitulo {
  margin: 22px 0 10px;
  font-size: 15px;
  font-weight: 700;
}
.informativa {
  border-color: #cfdde5;
  background: #f1f6f9;
  color: #3d5f70;
}
</style>
