<script setup>
import { Info, Volume2 } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import Interruptor from "@/components/configuracion/Interruptor.vue";
import { usePreferenciaSonido } from "@/composables/useAvisoDeNuevas";

/**
 * Preferencias personales. Por ahora, solo el sonido de las notificaciones nuevas. Se guarda en
 * este dispositivo (localStorage), no en la cuenta: quien usa la PC de la oficina y el teléfono
 * decide en cada uno. El interruptor general del superadministrador manda sobre este.
 */
const sonido = usePreferenciaSonido();
</script>

<template>
  <div>
    <PageHeader title="Preferencias" subtitle="Ajustes de este dispositivo para tu usuario." />
    <BaseCard>
      <div class="pref-fila">
        <span class="pref-icono"><Volume2 :size="20" /></span>
        <div class="pref-texto">
          <strong>Sonido de notificaciones</strong>
          <p>
            Un tono breve cuando llega una notificación nueva a la campana, distinto para las
            alertas urgentes. Solo en este dispositivo.
          </p>
          <p v-if="!sonido.general.value" class="pref-aviso" role="status">
            <Info :size="15" /> El sonido está desactivado para todo el sistema por el
            administrador.
          </p>
        </div>
        <div class="pref-control">
          <span>{{ sonido.suena.value ? "Encendido" : "Apagado" }}</span>
          <Interruptor
            :activo="sonido.suena.value"
            :disabled="!sonido.general.value"
            etiqueta="Sonido de notificaciones"
            @alternar="sonido.cambiar(!sonido.personal.value)"
          />
          <button
            v-if="sonido.suena.value"
            type="button"
            class="btn btn-secondary pref-probar"
            @click="sonido.probar()"
          >
            Probar
          </button>
        </div>
      </div>
    </BaseCard>
  </div>
</template>

<style scoped>
.pref-fila {
  display: flex;
  align-items: flex-start;
  gap: 14px;
}
.pref-icono {
  flex: none;
  width: 38px;
  height: 38px;
  display: grid;
  place-items: center;
  border-radius: 8px;
  background: #e6eef2;
  color: var(--primary);
}
.pref-texto {
  flex: 1;
  min-width: 0;
}
.pref-texto strong {
  font-size: 15px;
  color: var(--ink);
}
.pref-texto p {
  margin: 4px 0 0;
  color: var(--muted);
  font-size: 13px;
}
.pref-aviso {
  display: flex;
  align-items: center;
  gap: 6px;
  margin-top: 8px !important;
  color: #9a6812 !important;
}
.pref-control {
  display: flex;
  align-items: center;
  gap: 10px;
  flex: none;
}
.pref-control > span {
  font-size: 13px;
  font-weight: 600;
  color: var(--muted);
}
/* Teléfono: el control baja debajo del texto, alineado con él. */
@media (max-width: 560px) {
  .pref-fila {
    flex-wrap: wrap;
  }
  .pref-control {
    width: 100%;
    padding-left: 52px;
  }
}
</style>
