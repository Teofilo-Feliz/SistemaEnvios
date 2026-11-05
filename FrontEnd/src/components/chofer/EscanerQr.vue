<script setup>
import { onBeforeUnmount, onMounted, ref } from "vue";
import { useRouter } from "vue-router";
import QrScanner from "qr-scanner";
import { tokenDeQr } from "@/services/choferService";

// Lee el QR con la cámara de la flota dentro de la propia aplicación. También funciona abrir la
// cámara del teléfono: el QR es un enlace normal. Este escáner existe para que el chofer no
// tenga que salir de LogiTrack ni volver a iniciar sesión en otro navegador.
const emit = defineEmits(["cerrar"]);
const router = useRouter();
const video = ref(null);
const error = ref("");
let escaner = null;

function alLeer(resultado) {
  const token = tokenDeQr(resultado.data);
  if (!token) {
    error.value = "Este código no es una entrega de LogiTrack.";
    return;
  }
  escaner?.stop();
  emit("cerrar");
  router.push(`/chofer/entrega/${token}`);
}

onMounted(async () => {
  try {
    escaner = new QrScanner(video.value, alLeer, {
      returnDetailedScanResult: true,
      preferredCamera: "environment",
      highlightScanRegion: true,
      maxScansPerSecond: 5,
    });
    await escaner.start();
  } catch {
    // Sin permiso de cámara, o sin HTTPS: el navegador no deja usarla.
    error.value =
      "No se pudo abrir la cámara. Revisa el permiso de cámara del navegador, o escanea el QR con la cámara del teléfono.";
  }
});

onBeforeUnmount(() => {
  escaner?.destroy();
  escaner = null;
});
</script>

<template>
  <div class="escaner" role="dialog" aria-label="Escanear QR de la entrega">
    <video ref="video" class="escaner-video" playsinline muted />
    <p v-if="error" class="chofer-aviso">{{ error }}</p>
    <p v-else class="escaner-ayuda">Apunta la cámara al QR que te muestra quien entrega.</p>
    <button type="button" class="chofer-boton secundario" @click="emit('cerrar')">Cancelar</button>
  </div>
</template>

<style scoped>
.escaner {
  position: fixed;
  inset: 0;
  z-index: 50;
  display: flex;
  flex-direction: column;
  gap: 12px;
  padding: 16px;
  background: #0f1a20;
  color: #fff;
}
.escaner-video {
  flex: 1;
  width: 100%;
  min-height: 0;
  object-fit: cover;
  border-radius: 10px;
  background: #000;
}
.escaner-ayuda {
  margin: 0;
  text-align: center;
}
</style>
