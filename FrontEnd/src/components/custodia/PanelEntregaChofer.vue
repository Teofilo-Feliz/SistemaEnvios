<script setup>
import { computed, onMounted, ref, watch } from "vue";
import QRCode from "qrcode";
import Swal from "sweetalert2";
import { Ban, FileWarning, Printer, RotateCcw, ShieldCheck, UserRoundCog } from "lucide-vue-next";
import BaseCard from "@/components/common/BaseCard.vue";
import { custodiaService } from "@/services/custodiaService";
import { urlDeEntrega } from "@/services/choferService";
import { transporteService } from "@/services/transporteService";
import { catalogoService } from "@/services/catalogoService";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";
import { useAvisoSinPlan } from "@/composables/useAvisoSinPlan";
import { escapeHtml } from "@/utils/confirm";
import { useAuthStore } from "@/stores/authStore";
import { useUiStore } from "@/stores/uiStore";

/**
 * Lo que ve quien entrega el envío al chofer: el QR y, en vivo, si el chofer ya lo escaneó y si
 * confirmó. La regla en la filial es "sin el ✅ en pantalla, los equipos no salen".
 */
const props = defineProps({
  envioId: { type: [Number, String], required: true },
  /** Texto de cada equipo para la hoja impresa. Es referencial: lo que vale es la pantalla. */
  equipos: { type: Array, default: () => [] },
  /** El transporte del envío; con él se puede cambiar el chofer mientras se le espera. */
  transporte: { type: Object, default: null },
  /** Vuelta (Tecnología → filial): quien entrega al chofer es Transportación, no la filial. */
  haciaFilial: { type: Boolean, default: false },
});
const emit = defineEmits(["cambio"]);
const auth = useAuthStore();
const ui = useUiStore();
const { confirmarSinPlan } = useAvisoSinPlan();
const cambiando = ref(false);
// En un cambio de chofer en ruta decidió Transportación: la filial no lo cambia por su cuenta.
const esCambioEnRuta = computed(() => Boolean(estado.value?.entregadoPorChoferInternoId));
const puedeCambiarChofer = computed(
  () =>
    Boolean(props.transporte?.transporteId) &&
    auth.can("transportes.gestionar") &&
    !(esCambioEnRuta.value && auth.esFilial),
);

// Llegó otro chofer antes de que el asignado confirmara. El QR anterior deja de servir y se genera
// otro para el nuevo: así nadie confirma con un código que ya no le corresponde.
async function cambiarChofer() {
  let choferes = [];
  try {
    choferes = await catalogoService.allInternalDrivers({ soloActivos: true });
  } catch (e) {
    return ui.notify(e.userMessage || "No fue posible cargar los choferes.", "error");
  }
  const opciones = Object.fromEntries(
    choferes
      // Sin usuario vinculado nadie podría confirmar el QR nuevo. En un cambio en ruta, el chofer
      // original ya tiene el envío: no se le "entrega" a sí mismo.
      .filter(
        (x) =>
          x.activo &&
          x.usuarioId &&
          x.choferInternoId !== estado.value?.choferInternoId &&
          x.choferInternoId !== estado.value?.entregadoPorChoferInternoId,
      )
      // SweetAlert pinta las opciones como HTML: los nombres vienen de fuera del sistema.
      .map((x) => [
        x.choferInternoId,
        `${escapeHtml(x.nombreCompleto)} (${escapeHtml(x.numeroEmpleado)})`,
      ]),
  );
  if (!Object.keys(opciones).length)
    return ui.notify("No hay otro chofer activo con usuario vinculado.", "warning");
  const { isConfirmed, value } = await Swal.fire({
    title: "Cambiar chofer",
    html: `<p>El QR de <strong>${escapeHtml(estado.value?.nombreChofer)}</strong> dejará de servir y se generará uno nuevo.</p>`,
    input: "select",
    inputOptions: opciones,
    inputPlaceholder: "Selecciona el chofer que llegó",
    showCancelButton: true,
    confirmButtonText: "Cambiar",
    cancelButtonText: "Cancelar",
    confirmButtonColor: "#3d5f70",
    inputValidator: (v) => (v ? undefined : "Selecciona un chofer."),
  });
  if (!isConfirmed) return;
  // Transportación (la filial tiene su propio aviso de ruta): con el plan del día obligatorio, un
  // chofer sin plan hoy se avisa pero no se bloquea.
  if (!auth.esFilial) {
    const nuevo = choferes.find((x) => x.choferInternoId === Number(value));
    if (!(await confirmarSinPlan(nuevo))) return;
  }
  cambiando.value = true;
  try {
    await transporteService.update(props.transporte.transporteId, {
      tipoTransporteId: props.transporte.tipoTransporteId,
      choferInternoId: Number(value),
      observaciones: props.transporte.observaciones || null,
    });
    ui.notify("Chofer cambiado. Muéstrale el QR nuevo.", "success");
    await consultar();
    emit("cambio");
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el chofer.", "error");
  } finally {
    cambiando.value = false;
  }
}

const estado = ref(null);
const qr = ref("");
const pendiente = computed(() => estado.value?.resultado === "Pendiente");
// El QR es de un solo uso a la vista: en cuanto el chofer lo escanea deja de mostrarse (ni imagen,
// ni hoja impresa, ni enlace de prueba). El servidor ya lo liga al chofer asignado; esto es solo
// de pantalla.
const mostrarQr = computed(() => pendiente.value && !estado.value?.fechaPrimerEscaneo);

// Contingencias: el chofer no confirma desde su teléfono. Declara quien entregó, y solo si hay
// constancia de que el chofer escaneó; en un cambio en ruta entregó Transportación, no la filial.
// Confirmar en su nombre es solo de Transportación. El backend vuelve a comprobar todo esto.
const puedeDeclarar = computed(
  () =>
    pendiente.value &&
    Boolean(estado.value?.fechaPrimerEscaneo) &&
    auth.can("transportes.gestionar") &&
    // Declara quien entregó: la filial en la ida; Transportación en la vuelta o en un cambio en
    // ruta. En la ida Transportación no entregó nada y el backend la rechaza.
    ((auth.esFilial && !esCambioEnRuta.value) ||
      (auth.perfilNombre === "Transportacion" && (props.haciaFilial || esCambioEnRuta.value))),
);
const puedeConfirmarManual = computed(
  () => pendiente.value && auth.can("transportes.confirmar") && !auth.esFilial,
);
// El chofer escaneó y se fue sin confirmar ni rechazar, o un cambio en ruta ya no hace falta:
// Transportación anula la entrega y el envío vuelve a quien lo tenía.
const puedeAnular = computed(
  () => pendiente.value && auth.can("transportes.gestionar") && !auth.esFilial,
);
const actuando = ref(false);

async function pedirMotivo({ titulo, html, boton }) {
  const { isConfirmed, value } = await Swal.fire({
    title: titulo,
    html,
    input: "textarea",
    inputPlaceholder: "Motivo (obligatorio)",
    inputAttributes: { maxlength: "2000" },
    showCancelButton: true,
    confirmButtonText: boton,
    cancelButtonText: "Cancelar",
    confirmButtonColor: "#3d5f70",
    inputValidator: (v) => (v?.trim() ? undefined : "Indica el motivo."),
  });
  return isConfirmed ? value.trim() : null;
}

async function declararRetiro() {
  const motivo = await pedirMotivo({
    titulo: "Declarar retiro sin confirmación",
    html: `<p>Declaras que <strong>${escapeHtml(estado.value?.nombreChofer)}</strong> se llevó los equipos sin confirmar en su teléfono. Queda a tu nombre y él verá un aviso para reconocerlo.</p>`,
    boton: "Declarar retiro",
  });
  if (!motivo) return;
  await actuar(
    () => custodiaService.declararRetiro(props.envioId, motivo),
    "Retiro declarado. El chofer verá el aviso.",
  );
}

async function confirmarManual() {
  const motivo = await pedirMotivo({
    titulo: "Confirmar en nombre del chofer",
    html: `<p>Confirmas que <strong>${escapeHtml(estado.value?.nombreChofer)}</strong> tiene los equipos sin que él lo haga desde su teléfono. Indica por qué (sin batería, sin datos, sin usuario…).</p>`,
    boton: "Confirmar",
  });
  if (!motivo) return;
  await actuar(
    () => custodiaService.confirmarManual(props.envioId, motivo),
    "Confirmado en nombre del chofer.",
  );
}

async function anular() {
  const motivo = await pedirMotivo({
    titulo: "Anular la entrega",
    html: esCambioEnRuta.value
      ? `<p>El cambio a <strong>${escapeHtml(estado.value?.nombreChofer)}</strong> se anula y el envío sigue con el chofer anterior.</p>`
      : `<p><strong>${escapeHtml(estado.value?.nombreChofer)}</strong> no confirmó: el envío vuelve a quien lo entregó.</p>`,
    boton: "Anular entrega",
  });
  if (!motivo) return;
  const ok = await actuar(
    () => custodiaService.anularEntrega(props.envioId, motivo),
    "Entrega anulada.",
  );
  if (ok) emit("cambio");
}

// El QR venció sin escanearse y el envío volvió a quien lo entregó: se genera otro para el mismo
// chofer (o se cambia el chofer en el transporte antes).
async function entregarDeNuevo() {
  const ok = await actuar(
    () => custodiaService.entregarAChofer(props.envioId),
    "Entregado de nuevo. Muéstrale el QR nuevo al chofer.",
  );
  if (ok) {
    sondeo?.reanudar();
    emit("cambio");
  }
}

async function actuar(llamada, exito) {
  actuando.value = true;
  try {
    await llamada();
    ui.notify(exito, "success");
    return true;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible completar la acción.", "error");
    return false;
  } finally {
    actuando.value = false;
    await consultar();
  }
}

let sondeo = null;

async function consultar() {
  try {
    const { data } = await custodiaService.estadoEntrega(props.envioId);
    const antes = estado.value?.resultado;
    estado.value = data || null;
    // Quien entrega necesita que la pantalla del envío se actualice cuando el chofer actúa.
    if (antes === "Pendiente" && estado.value?.resultado !== "Pendiente") emit("cambio");
  } catch {
    // Un fallo de red no debe tapar el último estado conocido ni cortar la espera: la próxima
    // consulta lo corrige.
    return;
  }
  // Solo se sigue consultando mientras hay algo que esperar del chofer. Se decide con una
  // respuesta real, nunca tras un fallo.
  if (pendiente.value) sondeo?.reanudar();
  else sondeo?.detener();
}

// Fuera del intervalo de Configuración: espera a que el chofer escanee, como useChequeoDeCampana.
sondeo = useConsultaPeriodica(consultar, 5000);

watch(
  () => estado.value?.tokenQr,
  async (token) => {
    qr.value = token
      ? await QRCode.toDataURL(urlDeEntrega(token), {
          width: 260,
          margin: 1,
          errorCorrectionLevel: "M",
        })
      : "";
  },
);

const esDesarrollo = import.meta.env.DEV;
const enlace = computed(() => (estado.value?.tokenQr ? urlDeEntrega(estado.value.tokenQr) : ""));
async function copiarEnlace() {
  try {
    await navigator.clipboard.writeText(enlace.value);
  } catch {
    window.prompt("Copia el enlace:", enlace.value);
  }
}

const hora = (fecha) =>
  fecha ? new Date(fecha).toLocaleTimeString("es-DO", { hour: "2-digit", minute: "2-digit" }) : "";
const diaYHora = (fecha) =>
  fecha
    ? `${new Date(fecha).toLocaleDateString("es-DO", { day: "2-digit", month: "2-digit" })} a las ${hora(fecha)}`
    : "";

function imprimir() {
  const e = estado.value;
  const ventana = window.open("", "_blank", "width=720,height=900");
  if (!ventana) return;
  const lista = props.equipos.length
    ? `<ol>${props.equipos.map((x) => `<li>${escapeHtml(x)}</li>`).join("")}</ol>`
    : "";
  ventana.document.write(`<!doctype html><html lang="es"><head><meta charset="utf-8">
    <title>Entrega ${escapeHtml(e.numeroEnvio)}</title>
    <style>body{font-family:system-ui,sans-serif;margin:32px;color:#2d3f4a}h1{font-size:20px}
    .qr{text-align:center;margin:24px 0}.qr img{width:300px;height:300px}
    small{color:#5f6e78}ol{padding-left:20px}</style></head><body>
    <h1>Envío ${escapeHtml(e.numeroEnvio)}</h1>
    <p>Chofer: <strong>${escapeHtml(e.nombreChofer)}</strong></p>
    <div class="qr"><img src="${qr.value}" alt="QR de la entrega"></div>
    <p>El chofer escanea este código con su flota, verifica cada equipo y confirma.</p>
    ${lista ? `<h2 style="font-size:15px">Equipos (${props.equipos.length})</h2>${lista}<small>Lista referencial al momento de imprimir. La que vale es la que el chofer ve en su pantalla.</small>` : ""}
    </body></html>`);
  ventana.document.close();
  ventana.addEventListener("load", () => ventana.print());
}

onMounted(consultar);
</script>

<template>
  <BaseCard v-if="estado" title="Entrega al chofer" class="panel-entrega">
    <template v-if="pendiente">
      <div class="panel-entrega-cuerpo">
        <img
          v-if="qr && mostrarQr"
          :src="qr"
          alt="QR de la entrega al chofer"
          class="panel-entrega-qr"
        />
        <div class="panel-entrega-estado">
          <p>
            Chofer: <strong>{{ estado.nombreChofer }}</strong>
          </p>
          <p v-if="!estado.choferVinculado" class="panel-aviso">
            Este chofer no tiene usuario vinculado; no podrá confirmar desde su flota.
          </p>
          <p v-if="estado.fechaPrimerEscaneo" class="panel-linea">
            👁 {{ estado.nombreChofer }} escaneó a las {{ hora(estado.fechaPrimerEscaneo) }} —
            revisando equipos
          </p>
          <p v-else class="panel-linea">⏳ Esperando al chofer…</p>
          <p v-if="estado.fechaVencimiento" class="panel-nota">
            Si nadie lo escanea, el QR vence el {{ diaYHora(estado.fechaVencimiento) }} y el envío
            vuelve a quien lo entregó.
          </p>
          <p class="panel-nota">No entregues los equipos hasta ver la confirmación aquí.</p>
          <div class="panel-acciones">
            <button v-if="mostrarQr" type="button" class="btn btn-secondary" @click="imprimir">
              <Printer :size="16" /> Imprimir QR
            </button>
            <button
              v-if="puedeCambiarChofer"
              type="button"
              class="btn btn-secondary"
              :disabled="cambiando"
              @click="cambiarChofer"
            >
              <UserRoundCog :size="16" /> Cambiar chofer
            </button>
            <button
              v-if="puedeDeclarar"
              type="button"
              class="btn btn-secondary"
              :disabled="actuando"
              @click="declararRetiro"
            >
              <FileWarning :size="16" /> Declarar retiro sin confirmación
            </button>
            <button
              v-if="puedeConfirmarManual"
              type="button"
              class="btn btn-secondary"
              :disabled="actuando"
              @click="confirmarManual"
            >
              <ShieldCheck :size="16" /> Confirmar en nombre del chofer
            </button>
            <button
              v-if="puedeAnular"
              type="button"
              class="btn btn-ghost"
              :disabled="actuando"
              @click="anular"
            >
              <Ban :size="16" /> Anular entrega
            </button>
          </div>
          <!-- Solo en desarrollo: en local el QR apunta a localhost y un teléfono no puede
               abrirlo. Abrir este enlace en la sesión del chofer equivale a escanearlo. -->
          <div v-if="esDesarrollo && mostrarQr" class="panel-dev">
            <small>Prueba local — enlace del QR (ábrelo en la sesión del chofer):</small>
            <code>{{ enlace }}</code>
            <button type="button" class="btn btn-ghost" @click="copiarEnlace">Copiar enlace</button>
          </div>
        </div>
      </div>
    </template>
    <div v-else-if="estado.resultado === 'Confirmada'">
      <p v-if="estado.tipoConfirmacion === 'Declarada'" class="panel-linea panel-ok">
        ✅ Retiro declarado a las {{ hora(estado.fechaConfirmacion) }}: {{ estado.nombreChofer }}
        se llevó los equipos sin confirmar en su teléfono. Los equipos están a su cargo.
      </p>
      <p v-else-if="estado.tipoConfirmacion === 'Manual'" class="panel-linea panel-ok">
        ✅ Transportación confirmó en nombre de {{ estado.nombreChofer }} a las
        {{ hora(estado.fechaConfirmacion) }}. Los equipos están a su cargo.
      </p>
      <p v-else class="panel-linea panel-ok">
        ✅ {{ estado.nombreChofer }} confirmó {{ estado.equiposTotales }}/{{
          estado.equiposTotales
        }}
        equipos a las {{ hora(estado.fechaConfirmacion) }}. Los equipos están a su cargo.
      </p>
      <p v-if="estado.tipoConfirmacion && estado.tipoConfirmacion !== 'Chofer'" class="panel-nota">
        Motivo: <em>{{ estado.motivo }}</em>
      </p>
    </div>
    <div v-else-if="estado.resultado === 'Rechazada'" class="panel-devuelto">
      <strong>Devuelto por el chofer</strong>
      <p>
        {{ estado.nombreChofer }} rechazó la entrega el {{ diaYHora(estado.fechaFin) }}:
        <em>{{ estado.motivo }}</em>
      </p>
      <p v-if="esCambioEnRuta" class="panel-nota">
        El envío sigue con el chofer anterior. Transportación decide: cambiar a otro chofer o que
        siga el mismo.
      </p>
      <p v-else class="panel-nota">
        Corrige lo necesario y vuelve a entregar con «Entregar a chofer».
      </p>
    </div>
    <div v-else-if="estado.resultado === 'Vencida'" class="panel-devuelto">
      <strong>QR vencido</strong>
      <p>{{ estado.nombreChofer }} no escaneó el QR; venció el {{ diaYHora(estado.fechaFin) }}.</p>
      <p v-if="esCambioEnRuta" class="panel-nota">
        El envío sigue con el chofer anterior. Transportación decide: cambiar a otro chofer o que
        siga el mismo.
      </p>
      <template v-else>
        <p class="panel-nota">El envío volvió a quien lo entregó.</p>
        <button
          v-if="auth.can('transportes.gestionar')"
          type="button"
          class="btn btn-secondary"
          style="margin-top: 8px"
          :disabled="actuando"
          @click="entregarDeNuevo"
        >
          <RotateCcw :size="16" /> Entregar de nuevo
        </button>
      </template>
    </div>
  </BaseCard>
</template>

<style scoped>
.panel-entrega-cuerpo {
  display: flex;
  flex-wrap: wrap;
  gap: 20px;
  align-items: center;
}
.panel-entrega-qr {
  width: 220px;
  height: 220px;
  border: 1px solid var(--border);
  border-radius: 8px;
}
.panel-entrega-estado {
  flex: 1;
  min-width: min(220px, 100%);
  overflow-wrap: anywhere;
}
/* Teléfono: el QR se centra sobre el texto y los botones ocupan todo el ancho. */
@media (max-width: 480px) {
  .panel-entrega-cuerpo {
    justify-content: center;
  }
  .panel-acciones .btn {
    flex: 1 1 100%;
  }
}
.panel-linea {
  font-size: 15px;
  font-weight: 600;
}
.panel-ok {
  color: #1a7f4b;
}
.panel-error {
  color: #b42318;
}
.panel-aviso {
  color: #7a4b00;
  background: #fff4e5;
  border-radius: 6px;
  padding: 6px 10px;
}
.panel-nota {
  color: var(--muted);
}
.panel-acciones {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
.panel-devuelto {
  border-left: 4px solid #b25e09;
  background: #fff1e0;
  border-radius: 6px;
  padding: 10px 14px;
  color: #6b3a05;
}
.panel-devuelto p {
  margin: 6px 0 0;
}
.panel-dev {
  margin-top: 12px;
  padding: 8px 10px;
  border: 1px dashed var(--border);
  border-radius: 6px;
  display: grid;
  gap: 4px;
}
.panel-dev code {
  word-break: break-all;
  font-size: 13px;
}
</style>
