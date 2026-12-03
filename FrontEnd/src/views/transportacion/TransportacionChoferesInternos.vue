<script setup>
import { ref } from "vue";
import { RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import ChoferesInternos from "@/components/transportes/ChoferesInternos.vue";

const choferes = ref(null);
</script>
<template>
  <div>
    <PageHeader
      title="Choferes"
      subtitle="Choferes internos de Transportación y su vínculo con LogiTrack"
      ><button class="btn btn-secondary" @click="choferes?.cargar()">
        <RefreshCw :size="16" /> Actualizar
      </button></PageHeader
    >
    <ChoferesInternos ref="choferes" />
  </div>
</template>
