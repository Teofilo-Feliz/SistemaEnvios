<script setup>
import { onBeforeUnmount, onMounted, ref } from "vue";
import { useRouter } from "vue-router";
import QrScanner from "qr-scanner";
import { rutaDeQr } from "@/services/choferService";
// Sus botones y avisos usan las clases de las pantallas del teléfono. El layout del chofer ya las
// carga; soporte técnico lo abre desde el layout general, que no.
import "@/assets/styles/pantalla-movil.css";

// Lee el QR con la cámara del teléfono dentro de la propia aplicación. También funciona abrir la
// cámara del teléfono: el QR es un enlace normal. Este escáner existe para que el chofer (o
// soporte técnico, al recibir de Trámite) no tenga que salir de LogiTrack ni volver a iniciar
// sesión en otro navegador.
const props = defineProps({
  /**
   * Qué QR acepta (ver rutaDeQr): "chofer" (entregas y salidas), "tecnologia" (Trámite) o "filial"
   * (el chofer en la filial).
   */
  destino: { type: String, default: "chofer" },
});
const emit = defineEmits(["cerrar"]);
const router = useRouter();
const video = ref(null);
const error = ref("");
let escaner = null;

function alLeer(resultado) {
  const ruta = rutaDeQr(resultado.data, props.destino);
  if (!ruta) {
    error.value =
      {
        tecnologia: "Este código no es una entrega de Trámite y Archivo.",
        filial: "Este código no es una entrega del chofer en la filial.",
      }[props.destino] ?? "Este código no es una entrega de LogiTrack.";
    return;
  }
  escaner?.stop();
  emit("cerrar");
  router.push(ruta);
}

// La librería avisa "No QR code found" en cada cuadro sin código: eso es normal. Cualquier otro
// error es que el lector mismo no funciona (en iPhone lo bloqueó la política de seguridad: la
// cámara abría y no leía nada, sin decirlo). Se espera a unos seguidos para no alarmar por un
// cuadro suelto, y se avisa con la salida que siempre sirve.
const FALLOS_SEGUIDOS_PARA_AVISAR = 3;
let fallosSeguidos = 0;
function alFallarLectura(motivo) {
  if (motivo === QrScanner.NO_QR_CODE_FOUND) {
    fallosSeguidos = 0;
    return;
  }
  fallosSeguidos += 1;
  if (fallosSeguidos >= FALLOS_SEGUIDOS_PARA_AVISAR && !error.value) {
    error.value =
      "Este teléfono no pudo leer el QR desde la aplicación. Escanéalo con la cámara del teléfono o escribe el código.";
  }
}

onMounted(async () => {
  try {
    escaner = new QrScanner(video.value, alLeer, {
      onDecodeError: alFallarLectura,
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
