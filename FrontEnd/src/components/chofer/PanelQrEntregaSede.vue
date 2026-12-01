<script setup>
import { computed, nextTick, onBeforeUnmount, ref, watch } from "vue";
import QRCode from "qrcode";
import { cuandoRD } from "@/utils/fechas";

/**
 * Lo que el chofer le muestra a Transportación al dejar los envíos en la sede: el QR (lo escanean
 * con su propio teléfono y confirman con su sesión) y el código corto, por si la cámara no lee.
 * La entrega solo cuenta cuando Transportación confirma; hasta entonces el chofer responde.
 *
 * Trámite y Archivo lo usa igual al entregar en Tecnología: cambian la pantalla a la que lleva el
 * QR y los textos. Los valores por defecto son los del chofer, que no pasa nada de eso.
 */
const props = defineProps({
  token: { type: String, default: "" },
  codigo: { type: String, default: "" },
  /** UTC (ISO). Después de esa hora el código ya no sirve y el chofer genera otro. */
  venceEn: { type: String, default: "" },
  abierto: { type: Boolean, default: false },
  /** Los números de envío del lote, para que el chofer sepa de qué entrega es el código. */
  numerosEnvio: { type: Array, default: () => [] },
  /** Ruta de la pantalla que confirma: el QR lleva `${origin}${urlBase}?token=…`. */
  urlBase: { type: String, default: "/transportacion/recibir" },
  titulo: { type: String, default: "Entrega en la sede" },
  instruccion: {
    type: String,
    default: "Muéstrale este código a Transportación para que confirme la entrega.",
  },
  /** Texto alternativo del QR: dice quién lo escanea. */
  textoQr: { type: String, default: "QR para que Transportación confirme la entrega" },
  nota: {
    type: String,
    default: "Sigues respondiendo por los equipos hasta que Transportación confirme.",
  },
});

function urlDelQr(token) {
  return `${window.location.origin}${props.urlBase}?token=${encodeURIComponent(token)}`;
}
const emit = defineEmits(["cerrar"]);

const qr = ref("");
const qrFallo = ref(false);
const botonListo = ref(null);
let focoAnterior = null;

// "ABC234" se dicta y se escribe mejor en dos grupos de tres.
const codigoVisible = computed(() => {
  const c = (props.codigo || "").toUpperCase();
  return c.length === 6 ? `${c.slice(0, 3)} ${c.slice(3)}` : c;
});
// Para el lector de pantalla, letra por letra: "ABC" se leería como una palabra.
const codigoDeletreado = computed(() => (props.codigo || "").toUpperCase().split("").join(" "));

// El chofer puede quedarse con el panel abierto mientras espera: el reloj avanza para que el
// código se marque vencido a su hora, sin tener que cerrar y abrir.
const ahora = ref(Date.now());
let reloj = null;
const vencido = computed(
  () => Boolean(props.venceEn) && new Date(props.venceEn).getTime() <= ahora.value,
);

watch(
  () => props.token,
  async (token) => {
    qrFallo.value = false;
    if (!token) {
      qr.value = "";
      return;
    }
    try {
      // El QR se genera al doble del tamaño en pantalla para que se vea nítido en pantallas densas.
      const imagen = await QRCode.toDataURL(urlDelQr(token), {
        width: 640,
        margin: 2,
        errorCorrectionLevel: "M",
      });
      // Si el token cambió mientras se dibujaba (código renovado), no se pinta el viejo.
      if (props.token === token) qr.value = imagen;
    } catch {
      // El código corto es el respaldo: se avisa y se sigue.
      if (props.token === token) {
        qr.value = "";
        qrFallo.value = true;
      }
    }
  },
  { immediate: true },
);

function alTeclear(evento) {
  if (evento.key === "Escape") {
    evento.preventDefault();
    emit("cerrar");
  } else if (evento.key === "Tab") {
    // Único control del diálogo: el foco no se escapa a la pantalla de atrás.
    evento.preventDefault();
    botonListo.value?.focus();
  }
}

watch(
  () => props.abierto,
  async (abierto) => {
    if (abierto) {
      focoAnterior = document.activeElement;
      document.addEventListener("keydown", alTeclear);
      ahora.value = Date.now();
      clearInterval(reloj);
      reloj = setInterval(() => (ahora.value = Date.now()), 15000);
      await nextTick();
      botonListo.value?.focus();
    } else {
      document.removeEventListener("keydown", alTeclear);
      clearInterval(reloj);
      reloj = null;
      // Al cerrar, el foco vuelve a donde estaba (el botón que lo abrió), si sigue en pantalla.
      if (focoAnterior?.isConnected) focoAnterior.focus();
      focoAnterior = null;
    }
  },
  { immediate: true },
);

onBeforeUnmount(() => {
  document.removeEventListener("keydown", alTeclear);
  clearInterval(reloj);
});
</script>

<template>
  <div
    v-if="abierto"
    class="qr-sede"
    role="dialog"
    aria-modal="true"
    aria-labelledby="qr-sede-titulo"
    aria-describedby="qr-sede-instruccion"
  >
    <div class="qr-sede-cuerpo">
      <h2 id="qr-sede-titulo" class="qr-sede-titulo">{{ titulo }}</h2>
      <p id="qr-sede-instruccion" class="qr-sede-instruccion">{{ instruccion }}</p>

      <img v-if="qr" :src="qr" :alt="textoQr" class="qr-sede-imagen" :class="{ vencido }" />

      <p v-else-if="qrFallo" class="chofer-aviso qr-sede-vence">
        No se pudo dibujar el QR; dicta el código.
      </p>

      <p class="qr-sede-codigo">
        <span aria-hidden="true">{{ codigoVisible }}</span>
        <span class="sr-only">Código {{ codigoDeletreado }}</span>
      </p>

      <div aria-live="polite">
        <p v-if="vencido" class="chofer-aviso qr-sede-vence">
          Este código venció {{ cuandoRD(venceEn) }}<br />Cierra y genera uno nuevo.
        </p>
        <p v-else-if="venceEn" class="qr-sede-vence">Vence {{ cuandoRD(venceEn) }}</p>
      </div>

      <p v-if="numerosEnvio.length" class="qr-sede-envios">
        {{ numerosEnvio.length }} envío(s): {{ numerosEnvio.join(", ") }}
      </p>
      <p class="qr-sede-nota">{{ nota }}</p>

      <button ref="botonListo" type="button" class="chofer-boton" @click="emit('cerrar')">
        Listo
      </button>
    </div>
  </div>
</template>

<style scoped>
/* A pantalla completa y sobre blanco: el QR necesita contraste para leerse rápido. */
.qr-sede {
  position: fixed;
  inset: 0;
  z-index: 60;
  overflow-y: auto;
  background: #fff;
  color: var(--ink);
  font-size: 16px;
  animation: qr-sede-entrar 0.15s ease-out;
}
.qr-sede-cuerpo {
  max-width: 420px;
  margin: 0 auto;
  padding: 20px 16px 28px;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 12px;
  text-align: center;
}
.qr-sede-titulo {
  margin: 0;
  font-size: 20px;
}
.qr-sede-instruccion {
  margin: 0;
  font-size: 17px;
  font-weight: 600;
}
.qr-sede-imagen {
  display: block;
  width: 100%;
  max-width: 320px;
  height: auto;
  aspect-ratio: 1;
  border: 1px solid var(--border);
  border-radius: 10px;
}
.qr-sede-imagen.vencido {
  opacity: 0.25;
}
.qr-sede-codigo {
  margin: 4px 0 0;
  font-family: ui-monospace, "SFMono-Regular", Consolas, "Liberation Mono", monospace;
  font-size: 44px;
  font-weight: 700;
  letter-spacing: 0.08em;
  white-space: nowrap;
  color: var(--primary);
}
.qr-sede-vence {
  margin: 0;
  font-size: 16px;
  font-weight: 600;
}
.qr-sede-envios,
.qr-sede-nota {
  margin: 0;
  font-size: 16px;
  color: var(--muted);
  overflow-wrap: anywhere;
}
.qr-sede .chofer-boton {
  margin-top: 8px;
}
@keyframes qr-sede-entrar {
  from {
    opacity: 0;
  }
  to {
    opacity: 1;
  }
}
@media (prefers-reduced-motion: reduce) {
  .qr-sede {
    animation: none;
  }
}
</style>
