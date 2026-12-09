<script setup>
import { computed, nextTick, onBeforeUnmount, ref, watch } from "vue";
import QRCode from "qrcode";
import { cuandoRD } from "@/utils/fechas";
import { confirmAction } from "@/utils/confirm";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";

/**
 * Lo que el chofer le muestra a Transportación al dejar los envíos en la sede: el QR (lo escanean
 * con su propio teléfono y confirman con su sesión) y el código corto, por si la cámara no lee.
 * La entrega solo cuenta cuando Transportación confirma; hasta entonces el chofer responde.
 *
 * Trámite y Archivo lo usa igual al entregar en Tecnología: cambian la pantalla a la que lleva el
 * QR y los textos. Los valores por defecto son los del chofer, que no pasa nada de eso.
 *
 * El QR es de un solo uso: el primero que lo escanea con permiso lo toma. Mientras está abierto,
 * el panel pregunta cada 5 s cómo va (`consultarEstado`): al tomarse, el QR y el código
 * desaparecen y se ve quién lo está recibiendo; al confirmarse, quién lo recibió.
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
  /**
   * () => Promise<EstadoEntregaQrResponse>: { estado: "Esperando" | "Escaneado" | "Confirmado" |
   * "Vencido", escaneadoPor, fechaEscaneo, confirmadoPor, fechaConfirmacion }. Sin ella el panel
   * no consulta y se ve como antes.
   */
  consultarEstado: { type: Function, default: null },
  /** Si se ofrece "Generar otro código" cuando el lote está tomado (hace falta el token). */
  puedeLiberar: { type: Boolean, default: true },
  /** Si la lista ya dice que lo tomaron: el panel abre directo en Escaneado. */
  escaneadoPor: { type: String, default: "" },
  fechaEscaneo: { type: String, default: "" },
});

function urlDelQr(token) {
  return `${window.location.origin}${props.urlBase}?token=${encodeURIComponent(token)}`;
}
// liberar: el padre pide otro código con liberar=true y vuelve a abrir el panel con él.
// confirmado: el padre recarga su lista (una sola vez por entrega).
// refrescar: el código que se ve ya no es el del lote (alguien generó otro o liberó la toma), o no
// hay código que mostrar; el padre pide el vigente y vuelve a abrir el panel con él.
const emit = defineEmits(["cerrar", "liberar", "confirmado", "refrescar"]);

const qr = ref("");
const qrFallo = ref(false);
const cuerpo = ref(null);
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
const vencidoPorHora = computed(
  () => Boolean(props.venceEn) && new Date(props.venceEn).getTime() <= ahora.value,
);

// --- Estado de la entrega (QR de un solo uso) -------------------------------------------------

// Lo último que respondió el servidor para este token; null mientras no ha respondido.
const estado = ref(null);
// Cada apertura, cierre o código nuevo sube la generación: una respuesta que salió antes ya no
// habla de lo que se ve y se descarta.
let generacion = 0;
let avisoConfirmado = false;
// Se pide el código vigente una sola vez por código a la vista: el padre responde abriendo el
// panel con otro, y eso empieza de nuevo.
let refrescoPedido = false;
const liberando = ref(false);
// Mientras la confirmación de "Generar otro código" está en pantalla, el teclado es suyo.
let confirmando = false;

function reiniciarEstado() {
  generacion++;
  avisoConfirmado = false;
  refrescoPedido = false;
  liberando.value = false;
  // Si la lista ya trae quién lo tomó, se abre en Escaneado sin esperar la primera consulta.
  estado.value = props.escaneadoPor
    ? {
        estado: "Escaneado",
        escaneadoPor: props.escaneadoPor,
        fechaEscaneo: props.fechaEscaneo || null,
      }
    : null;
}

// Lo que se ve. Escaneado y Confirmado los dice el servidor; Vencido también lo dice el reloj,
// para que el código no se siga mostrando como válido entre una consulta y la siguiente.
const fase = computed(() => {
  const delServidor = estado.value?.estado;
  if (delServidor === "Confirmado" || delServidor === "Escaneado") return delServidor;
  if (delServidor === "Vencido" || vencidoPorHora.value) return "Vencido";
  return "Esperando";
});
// El servidor dice que el lote ya tiene otro código: el que se ve no sirve y no se muestra.
const reemplazado = computed(() => Boolean(estado.value?.codigoReemplazado));
const muestraCodigo = computed(
  () => !reemplazado.value && (fase.value === "Esperando" || fase.value === "Vencido"),
);

// La hora termina en "a. m."/"p. m.": el punto final no se repite.
const conPunto = (texto) => (texto.endsWith(".") ? texto : `${texto}.`);
const textoEscaneado = computed(() => {
  const e = estado.value;
  const hora = e?.fechaEscaneo ? ` ${cuandoRD(e.fechaEscaneo)}` : "";
  return conPunto(`Escaneado por ${e?.escaneadoPor || "otra persona"}${hora}`);
});
const textoConfirmado = computed(() => {
  const e = estado.value;
  if (!e?.confirmadoPor) return "✅ Entrega confirmada.";
  const hora = e.fechaConfirmacion ? ` ${cuandoRD(e.fechaConfirmacion)}` : "";
  return conPunto(`✅ Recibido por ${e.confirmadoPor}${hora}`);
});

async function consultar() {
  if (!props.abierto || !props.consultarEstado || fase.value === "Confirmado") return;
  const desde = generacion;
  try {
    // Con el token a la vista: así el servidor dice si el lote ya tiene otro código.
    const respuesta = await props.consultarEstado(props.token);
    if (desde !== generacion || !props.abierto || !respuesta?.estado) return;
    estado.value = respuesta;
    // Otro código, o Esperando sin código que mostrar (se abrió tomado y alguien lo liberó).
    const sinCodigo = respuesta.estado === "Esperando" && !props.codigo;
    if ((respuesta.codigoReemplazado || sinCodigo) && !refrescoPedido) {
      refrescoPedido = true;
      emit("refrescar");
    }
    if (respuesta.estado === "Confirmado") {
      sondeo.detener();
      if (!avisoConfirmado) {
        avisoConfirmado = true;
        emit("confirmado");
      }
    }
  } catch {
    // Un fallo de red no cambia lo que se ve: la siguiente consulta corrige.
  }
}

// Sin abrir no se consulta: arranca detenida y se reanuda al abrir.
// Fuera del intervalo de Configuración: espera a que se escanee el QR, como useChequeoDeCampana.
const sondeo = useConsultaPeriodica(consultar, 5000);
sondeo.detener();

async function generarOtro() {
  if (liberando.value || confirmando) return;
  const nombre = estado.value?.escaneadoPor || "Quien lo escaneó";
  confirmando = true;
  let ok = false;
  try {
    ok = await confirmAction({
      title: "Generar otro código",
      text: `${nombre} dejará de poder confirmar esta entrega.`,
      confirmText: "Sí, generar otro",
    });
  } finally {
    confirmando = false;
  }
  // Mientras se decidía pudo confirmarse o cerrarse: entonces no hay nada que liberar.
  if (!ok || !props.abierto || fase.value !== "Escaneado") return;
  liberando.value = true;
  emit("liberar");
}

watch(
  () => props.token,
  async (token) => {
    // Código nuevo (otro QR o se liberó la toma): lo que se sabía era del anterior.
    reiniciarEstado();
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

// Otro código con el mismo token (el servidor genera token nuevo al liberar, pero no se depende de
// eso): también es una entrega nueva a la vista.
watch(
  () => props.codigo,
  (codigo, antes) => {
    if (codigo && codigo !== antes) reiniciarEstado();
  },
);

// La lista se recarga mientras el panel está abierto: si ya dice que lo tomaron y el panel aún
// no lo sabe, se adopta sin esperar la consulta.
watch(
  () => props.escaneadoPor,
  (nombre) => {
    if (nombre && props.abierto && fase.value !== "Escaneado" && fase.value !== "Confirmado")
      estado.value = {
        estado: "Escaneado",
        escaneadoPor: nombre,
        fechaEscaneo: props.fechaEscaneo || null,
      };
  },
);

function alTeclear(evento) {
  if (confirmando) return;
  if (evento.key === "Escape") {
    evento.preventDefault();
    emit("cerrar");
  } else if (evento.key === "Tab") {
    // El foco no se escapa a la pantalla de atrás: da la vuelta entre los botones del panel.
    evento.preventDefault();
    const botones = [...(cuerpo.value?.querySelectorAll("button:not([disabled])") ?? [])];
    if (!botones.length) return;
    const i = botones.indexOf(document.activeElement);
    const siguiente = evento.shiftKey
      ? botones[(i <= 0 ? botones.length : i) - 1]
      : botones[(i + 1) % botones.length];
    siguiente.focus();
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
      reiniciarEstado();
      if (props.consultarEstado) {
        consultar();
        sondeo.reanudar();
      }
      await nextTick();
      botonListo.value?.focus();
    } else {
      sondeo.detener();
      generacion++;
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
    :aria-describedby="muestraCodigo ? 'qr-sede-instruccion qr-sede-estado' : 'qr-sede-estado'"
  >
    <div ref="cuerpo" class="qr-sede-cuerpo">
      <h2 id="qr-sede-titulo" class="qr-sede-titulo">{{ titulo }}</h2>

      <!-- Escaneado o confirmado, el QR y el código ya no sirven a nadie más: no se muestran. -->
      <template v-if="muestraCodigo">
        <p id="qr-sede-instruccion" class="qr-sede-instruccion">{{ instruccion }}</p>

        <img
          v-if="qr"
          :src="qr"
          :alt="textoQr"
          class="qr-sede-imagen"
          :class="{ vencido: fase === 'Vencido' }"
        />

        <p v-else-if="qrFallo" class="chofer-aviso qr-sede-vence">
          No se pudo dibujar el QR; dicta el código.
        </p>

        <p v-if="codigo" class="qr-sede-codigo">
          <span aria-hidden="true">{{ codigoVisible }}</span>
          <span class="sr-only">Código {{ codigoDeletreado }}</span>
        </p>
      </template>

      <div id="qr-sede-estado" aria-live="polite" class="qr-sede-estado">
        <div v-if="fase === 'Escaneado'" class="chofer-aviso info qr-sede-tomado">
          <p class="qr-sede-tomado-quien">{{ textoEscaneado }}</p>
          <p>Está verificando los equipos.</p>
        </div>
        <p v-else-if="fase === 'Confirmado'" class="qr-sede-confirmado">{{ textoConfirmado }}</p>
        <p v-else-if="reemplazado" class="qr-sede-vence">
          Se generó otro código para esta entrega. Cargando el vigente…
        </p>
        <p v-else-if="fase === 'Vencido'" class="chofer-aviso qr-sede-vence">
          <template v-if="venceEn">Este código venció {{ cuandoRD(venceEn) }}<br /></template>
          <template v-else>Este código venció.<br /></template>
          Cierra y genera uno nuevo.
        </p>
        <p v-else-if="venceEn" class="qr-sede-vence">Vence {{ cuandoRD(venceEn) }}</p>
      </div>

      <p v-if="numerosEnvio.length" class="qr-sede-envios">
        {{ numerosEnvio.length }} envío(s): {{ numerosEnvio.join(", ") }}
      </p>
      <p v-if="fase !== 'Confirmado'" class="qr-sede-nota">{{ nota }}</p>

      <button
        v-if="fase === 'Escaneado' && puedeLiberar"
        type="button"
        class="chofer-boton secundario"
        :disabled="liberando"
        @click="generarOtro"
      >
        Generar otro código
      </button>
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
.qr-sede-estado {
  width: 100%;
}
.qr-sede-vence {
  margin: 0;
  font-size: 16px;
  font-weight: 600;
}
/* Lo tomó alguien: el aviso ocupa el lugar del QR, grande para leerlo de un vistazo. */
.qr-sede-tomado {
  margin: 8px 0 0;
  font-size: 17px;
  overflow-wrap: anywhere;
}
.qr-sede-tomado p {
  margin: 0;
}
.qr-sede-tomado .qr-sede-tomado-quien {
  font-weight: 700;
  margin-bottom: 4px;
}
.qr-sede-confirmado {
  margin: 8px 0 0;
  font-size: 19px;
  font-weight: 700;
  overflow-wrap: anywhere;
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
