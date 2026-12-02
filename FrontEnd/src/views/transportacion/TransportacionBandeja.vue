<script setup>
/**
 * "Recepción del chofer": lo entregado a un chofer que todavía no confirmó con el QR, sea la
 * filial en la ida, Transportación en la vuelta o un cambio de chofer.
 *
 * Lo normal es que el chofer confirme desde su teléfono y el envío desaparezca de aquí solo. Si
 * no puede (sin batería, sin datos, sin usuario), Transportación confirma en su nombre con un
 * motivo: queda como confirmación manual en la línea de tiempo.
 *
 * Arriba, "Por confirmar en la sede": lo que los choferes dicen haber dejado aquí. No cuenta como
 * recibido hasta que Transportación lo verifica en "Recibir del chofer", sea escaneando el QR del
 * chofer, con el código corto que muestra su teléfono o desde esta lista.
 *
 * El QR es de un solo uso: el primero de Transportación que lo escanea (o escribe el código) lo
 * toma, y solo esa persona puede confirmarlo (por el QR, el código o desde aquí). Un lote tomado
 * dice quién lo está recibiendo; si lo intenta otro, el servidor responde "Ya lo está recibiendo
 * {nombre}.". El superadministrador puede liberarlo si esa persona no va a terminar.
 */
import { computed, nextTick, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import Swal from "sweetalert2";
import { LockOpen, PackageCheck, RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import Pagination from "@/components/common/Pagination.vue";
import { transporteService } from "@/services/transporteService";
import { custodiaService } from "@/services/custodiaService";
import { recepcionSedeService } from "@/services/recepcionSedeService";
import { aPagina, filas } from "@/services/paginacion";
import { haceCuanto } from "@/utils/fechas";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction, escapeHtml, notifyNotificationsChanged } from "@/utils/confirm";
import { useAuthStore } from "@/stores/authStore";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { useConsultaPeriodica } from "@/composables/useConsultaPeriodica";

const router = useRouter();
const route = useRoute();
const ui = useUiStore();
const auth = useAuthStore();
const loading = ref(true);
const rows = ref([]);
const page = ref(1);
const pageSize = 10;
const totalItems = ref(0);

const columns = [
  { key: "number", label: "Envío" },
  { key: "route", label: "Recorrido" },
  { key: "driver", label: "Chofer" },
  { key: "type", label: "Transporte" },
  { key: "since", label: "Entregado" },
];

// Una consulta vieja (el sondeo) que responde tarde no repinta lo que trajo una más nueva.
let consulta = 0;
// El error se avisa una vez, no en cada sondeo mientras dure la caída.
let errorAvisado = false;

async function load() {
  const numero = ++consulta;
  try {
    const pagina = await transporteService.pendingCustody({ page: page.value, pageSize });
    if (numero !== consulta) return;
    errorAvisado = false;
    // Se confirmó el último de una página que no es la primera: volver a la anterior en vez de
    // mostrar "ninguno" con otros esperando.
    if (!filas(pagina).length && page.value > 1) {
      page.value -= 1;
      return;
    }
    totalItems.value = aPagina(pagina).totalItems;
    rows.value = filas(pagina).map((item) => ({
      id: item.envioId,
      envioId: item.envioId,
      number: item.numeroEnvio,
      route: `${item.ubicacionOrigen} → ${item.ubicacionDestino}`,
      driver: `${item.nombreChofer} · ${item.numeroEmpleadoChofer}`,
      type: item.nombreTipoTransporte,
      since: item.fechaEntrega ? new Date(item.fechaEntrega).toLocaleString("es-DO") : "—",
      canConfirm: true,
      confirmTitle: "Confirmar en nombre del chofer",
    }));
  } catch (error) {
    if (numero === consulta && !errorAvisado) {
      errorAvisado = true;
      ui.notify(error.userMessage || "No fue posible cargar la bandeja.", "error");
    }
  } finally {
    loading.value = false;
  }
}

async function confirmar(row) {
  const { isConfirmed, value } = await Swal.fire({
    title: "Confirmar en nombre del chofer",
    html: `<p>${escapeHtml(row.number)} · ${escapeHtml(row.driver)}</p>
      <p>Úsalo solo si el chofer no puede confirmar desde su teléfono. Desde ahora él responde por los equipos.</p>`,
    input: "textarea",
    inputPlaceholder: "¿Por qué no confirmó él? Ej.: se le descargó el teléfono",
    inputAttributes: { maxlength: "2000" },
    showCancelButton: true,
    cancelButtonText: "Cancelar",
    confirmButtonText: "Confirmar recepción",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#6b7c87",
    inputValidator: (v) => (v?.trim() ? undefined : "Escribe el motivo."),
  });
  if (!isConfirmed) return;
  try {
    await custodiaService.confirmarManual(row.envioId, value.trim());
    ui.notify("Recepción confirmada en nombre del chofer. El envío salió a ruta.", "success");
    notifyNotificationsChanged();
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible confirmar la recepción.", "error");
  } finally {
    await load();
  }
}

// ---- Por confirmar en la sede ----

const lotes = ref([]);
const cargandoSede = ref(true);
const codigo = ref("");
const abriendo = ref(false);
const errorCodigo = ref("");
const campoCodigo = ref(null);

/**
 * Desde el aviso "Entrega del chofer por recibir" (campana o toast) se llega con ?foco=codigo: el
 * cursor queda en "Código del chofer", listo para escribir el del teléfono. Luego se quita de la
 * URL, para que otro clic en un aviso vuelva a llevar el cursor aunque ya se esté aquí.
 */
async function enfocarCodigoSiSePide() {
  if (route.query.foco !== "codigo") return;
  await nextTick();
  campoCodigo.value?.focus();
  campoCodigo.value?.scrollIntoView({ block: "center", behavior: "smooth" });
  const { foco: _foco, ...resto } = route.query;
  router.replace({ query: resto });
}
watch(() => route.query.foco, enfocarCodigoSiSePide);
let consultaSede = 0;
let errorSedeAvisado = false;

const totalPorConfirmar = computed(() => lotes.value.reduce((n, x) => n + x.envios.length, 0));
const rutaRecibir = (lote) => ({
  path: "/transportacion/recibir",
  query: { envios: lote.envios.map((x) => x.envioId).join(",") },
});
const textoLote = (lote) =>
  `${lote.chofer} · ${lote.envios.length} ${lote.envios.length === 1 ? "envío" : "envíos"} · ` +
  `${lote.envios.length === 1 ? "entregado" : "entregados"} ${haceCuanto(lote.entregadoEn)}`;

async function cargarSede() {
  const numero = ++consultaSede;
  try {
    const { data } = await recepcionSedeService.pendientes();
    if (numero !== consultaSede) return;
    errorSedeAvisado = false;
    lotes.value = (data.porConfirmar ?? []).filter((x) => x.envios?.length);
  } catch (error) {
    if (numero === consultaSede && !errorSedeAvisado) {
      errorSedeAvisado = true;
      ui.notify(error.userMessage || "No fue posible cargar lo que hay por confirmar.", "error");
    }
  } finally {
    cargandoSede.value = false;
  }
}

/** El código corto del teléfono del chofer abre su lote, igual que si se escaneara el QR. */
async function abrirCodigo() {
  // El teléfono del chofer lo muestra en dos grupos ("USJ 9EY"): se escribe con ese espacio.
  const valor = codigo.value.replace(/[\s-]/g, "").toUpperCase();
  errorCodigo.value = "";
  if (!valor) {
    errorCodigo.value = "Escribe el código que muestra el teléfono del chofer.";
    return;
  }
  abriendo.value = true;
  try {
    const { data } = await recepcionSedeService.loteCodigo(valor);
    // Con el QR vencido el lote se recibe desde la bandeja, por sus envíos.
    router.push(
      data.token && !data.vencido
        ? { path: "/transportacion/recibir", query: { token: data.token } }
        : rutaRecibir(data),
    );
  } catch (error) {
    errorCodigo.value =
      error.response?.status === 404
        ? "No hay una entrega pendiente con ese código."
        : error.userMessage || "No fue posible buscar el código.";
  } finally {
    abriendo.value = false;
  }
}

// Solo el superadministrador suelta un lote tomado (la ruta exige parametros.administrar).
const puedeLiberar = computed(() => auth.can("parametros.administrar"));
// El primer envío del lote que se está liberando, para no mandarlo dos veces.
const liberando = ref(null);

/**
 * Quien tomó el lote deja de poder confirmarlo; el código no cambia y el chofer lo vuelve a
 * mostrar. Va por el primer envío del lote: el servidor suelta todo el lote al que pertenece.
 */
async function liberar(lote) {
  if (liberando.value) return;
  const ok = await confirmAction({
    title: "Liberar la entrega",
    text: `${lote.escaneadoPor} dejará de poder confirmar. El chofer podrá mostrar su código otra vez.`,
    confirmText: "Sí, liberar",
    icon: "warning",
  });
  if (!ok) return;
  liberando.value = lote.envios[0].envioId;
  try {
    await recepcionSedeService.liberarPorEnvio(lote.envios[0].envioId);
    ui.notify("Entrega liberada. Cualquiera de Transportación puede recibirla.", "success");
  } catch (error) {
    // 409: ya no estaba tomado (venció, se confirmó o lo liberó otro); la recarga lo muestra.
    ui.notify(error.userMessage || "No fue posible liberar la entrega.", "error");
  } finally {
    liberando.value = null;
    await cargarSede();
  }
}

function cargarTodo() {
  return Promise.all([load(), cargarSede()]);
}

onMounted(() => {
  enfocarCodigoSiSePide();
  cargarTodo();
});
// Al volver a esta pestaña los datos pueden haber cambiado en otra máquina.
useRefrescoAlVolver(cargarTodo);
// Los choferes confirman y entregan desde su teléfono: las listas cambian solas mientras se mira.
useConsultaPeriodica(cargarTodo, 30000);
watch(page, () => {
  loading.value = true;
  load();
});
</script>

<template>
  <div>
    <PageHeader
      title="Recepción del chofer"
      subtitle="Lo que los choferes dejaron en la sede y lo entregado a un chofer que todavía no confirma"
    >
      <button class="btn btn-ghost" :disabled="loading" @click="cargarTodo">
        <RefreshCw :size="15" /> Actualizar
      </button>
    </PageHeader>

    <BaseCard :title="`Por confirmar en la sede (${totalPorConfirmar})`" class="sede">
      <form class="codigo" @submit.prevent="abrirCodigo">
        <label for="codigo-chofer">Código del chofer</label>
        <div class="codigo-fila">
          <input
            id="codigo-chofer"
            ref="campoCodigo"
            v-model="codigo"
            class="form-control"
            maxlength="8"
            autocomplete="off"
            autocapitalize="characters"
            spellcheck="false"
            placeholder="Ej.: K7P2QX"
            :aria-invalid="Boolean(errorCodigo)"
            aria-describedby="codigo-ayuda codigo-error"
          />
          <button type="submit" class="btn btn-primary" :disabled="abriendo">
            {{ abriendo ? "Buscando…" : "Abrir" }}
          </button>
        </div>
        <small id="codigo-ayuda">El que muestra el teléfono del chofer debajo del QR.</small>
        <p id="codigo-error" class="codigo-error" aria-live="polite">{{ errorCodigo }}</p>
      </form>

      <div v-if="cargandoSede" class="page-loading">Cargando…</div>
      <p v-else-if="!lotes.length" class="sin-lotes">
        Ningún chofer espera que confirmes una entrega en la sede.
      </p>
      <ul v-else class="lotes">
        <li v-for="lote in lotes" :key="lote.envios[0].envioId" class="lote">
          <div class="lote-texto">
            <strong>{{ textoLote(lote) }}</strong>
            <small>{{ lote.envios.map((x) => x.numeroEnvio).join(", ") }}</small>
            <p v-if="lote.escaneadoPor" class="lote-tomado">
              Lo está recibiendo <strong>{{ lote.escaneadoPor }}</strong>
            </p>
          </div>
          <!-- Tomado: "Recibir" sigue disponible porque quien lo tomó puede terminar desde aquí;
               el frontend no sabe si es él. A cualquier otro el servidor le responde 409. -->
          <div class="lote-acciones">
            <button
              v-if="lote.escaneadoPor && puedeLiberar"
              type="button"
              class="btn btn-secondary"
              :disabled="liberando !== null"
              @click="liberar(lote)"
            >
              <LockOpen :size="15" />
              {{ liberando === lote.envios[0].envioId ? "Liberando…" : "Liberar" }}
            </button>
            <router-link :to="rutaRecibir(lote)" class="btn btn-primary">
              <PackageCheck :size="15" /> Recibir
            </router-link>
          </div>
        </li>
      </ul>
    </BaseCard>

    <BaseCard title="Esperando la confirmación del chofer" :padded="false">
      <div v-if="loading" class="page-loading">Cargando…</div>
      <div v-else-if="!rows.length" class="empty-state">
        Ningún envío espera la confirmación de un chofer.
      </div>
      <BaseTable
        v-else
        :columns="columns"
        :rows="rows"
        @confirm="confirmar"
        @view="(row) => router.push(`/envios/${row.envioId}`)"
      />
      <Pagination
        :page="page"
        :total="totalItems"
        :page-size="pageSize"
        @update:page="page = $event"
      />
    </BaseCard>
  </div>
</template>

<style scoped>
.sede {
  margin-bottom: 18px;
}
.codigo {
  margin-bottom: 14px;
}
.codigo label {
  display: block;
  margin-bottom: 4px;
  font-weight: 600;
}
.codigo-fila {
  display: flex;
  gap: 8px;
  max-width: 360px;
}
.codigo-fila .form-control {
  flex: 1 1 auto;
  height: 40px;
  /* 16px: iOS no hace zoom al tocar el campo. */
  font-size: 16px;
  letter-spacing: 0.12em;
  text-transform: uppercase;
}
.codigo-fila .btn {
  flex: 0 0 auto;
  min-height: 40px;
}
.codigo small {
  display: block;
  margin-top: 4px;
  color: var(--muted);
}
.codigo-error {
  margin: 4px 0 0;
}
.codigo-error:empty {
  display: none;
}
.codigo-error {
  color: #b42318;
  font-weight: 600;
}
.sin-lotes {
  margin: 0;
  color: var(--muted);
}
.lotes {
  display: grid;
  gap: 10px;
  margin: 0;
  padding: 0;
  list-style: none;
}
.lote {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  padding: 12px 14px;
  border: 1px solid var(--border);
  border-radius: 8px;
}
.lote-texto {
  min-width: 0;
  flex: 1 1 220px;
}
.lote-texto strong,
.lote-texto small {
  display: block;
  overflow-wrap: anywhere;
}
.lote-texto small {
  color: var(--muted);
}
.lote .btn {
  flex: 0 0 auto;
  min-height: 40px;
}
/* Alguien de Transportación ya escaneó el QR: se dice quién, sin color propio. */
.lote-tomado {
  margin: 4px 0 0;
  overflow-wrap: anywhere;
}
.lote-acciones {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
.lote-acciones .btn:disabled {
  opacity: 0.45;
  cursor: not-allowed;
}
</style>
