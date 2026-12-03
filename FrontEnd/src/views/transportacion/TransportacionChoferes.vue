<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import {
  ClipboardCheck,
  Eye,
  History,
  Hourglass,
  RefreshCw,
  Truck,
  UsersRound,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import ResumenAnimado from "@/components/common/ResumenAnimado.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import EmptyState from "@/components/common/EmptyState.vue";
import StatusBadge from "@/components/common/StatusBadge.vue";
import { choferService } from "@/services/choferService";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { cuandoRD, fechaHora } from "@/utils/fechas";

/**
 * La pantalla de un chofer vista desde el sistema: lo que tiene por confirmar, a su cargo, lo que
 * dejó y espera que quien recibe confirme, y lo que espera a otro chofer. Solo consulta, para
 * Transportación y el superadministrador. Es la misma información que el chofer ve en su
 * teléfono, pero sin sus QR ni códigos (el servidor no los manda) y sin sus acciones.
 */
const POR_CONFIRMAR_EN_DESTINO = [
  "PENDIENTE_RECEPCION_TRANSPORTACION",
  "PENDIENTE_RECEPCION_FILIAL",
];

const route = useRoute();
const router = useRouter();
// El chofer elegido va en la dirección (?chofer=): recargar o volver del historial lo conserva.
const choferId = ref(route.query.chofer ? Number(route.query.chofer) : "");
const choferes = ref([]);
const cargandoChoferes = ref(true);
const cargando = ref(false);
const error = ref("");
const datos = ref(null);

const elegido = computed(() => choferes.value.find((c) => c.choferInternoId === choferId.value));

const envios = computed(() =>
  (datos.value?.grupos ?? []).flatMap((g) =>
    g.envios.map((e) => ({ ...e, entregarEn: g.destino })),
  ),
);
const declarados = computed(() => new Set(datos.value?.custodiaDeclaradaPorReconocer ?? []));
const porConfirmar = computed(() => datos.value?.porConfirmar ?? []);
const aCargo = computed(() =>
  envios.value.filter((e) => !POR_CONFIRMAR_EN_DESTINO.includes(e.estadoCodigo)),
);
const enDestino = computed(() =>
  envios.value.filter((e) => POR_CONFIRMAR_EN_DESTINO.includes(e.estadoCodigo)),
);
const esperandoOtro = computed(() => datos.value?.esperandoOtroChofer ?? []);
const total = computed(
  () =>
    porConfirmar.value.length +
    aCargo.value.length +
    enDestino.value.length +
    esperandoOtro.value.length,
);

// Cuántos hay en cada parte, para leer la situación del chofer de un vistazo.
const resumen = computed(() => [
  {
    clave: "porConfirmar",
    texto: "por confirmar",
    cantidad: porConfirmar.value.length,
    tono: "aviso",
    icono: ClipboardCheck,
  },
  {
    clave: "aCargo",
    texto: "a su cargo",
    cantidad: aCargo.value.length,
    tono: "primario",
    icono: Truck,
  },
  {
    clave: "enDestino",
    texto: "esperando que reciban",
    cantidad: enDestino.value.length,
    tono: "ok",
    icono: Hourglass,
  },
  {
    clave: "esperandoOtro",
    texto: "esperando a otro chofer",
    cantidad: esperandoOtro.value.length,
    tono: "neutro",
    icono: UsersRound,
  },
]);

// La sección elegida en las tarjetas del resumen ("" = todas).
const seccion = ref("");
const ver = (clave) => !seccion.value || seccion.value === clave;
watch(datos, () => {
  const item = resumen.value.find((r) => r.clave === seccion.value);
  if (seccion.value && !item?.cantidad) seccion.value = "";
});

/** Cómo está el código que el chofer muestra a quien recibe. */
function estadoCodigo(envio) {
  if (envio.escaneadoSedePor) return `Escaneado por ${envio.escaneadoSedePor}`;
  if (!envio.venceEntregaSede) return "El chofer aún no genera el código";
  if (new Date(envio.venceEntregaSede).getTime() <= Date.now())
    return "Venció: el chofer debe generar uno nuevo";
  return `Vigente; vence ${cuandoRD(envio.venceEntregaSede)}`;
}
const recibe = (envio) =>
  envio.estadoCodigo === "PENDIENTE_RECEPCION_FILIAL" ? envio.destino : "Transportación";

async function cargarChoferes() {
  try {
    choferes.value = (await choferService.choferesDelHistorial()).data;
  } catch (e) {
    error.value = e.userMessage || "No fue posible cargar los choferes.";
  } finally {
    cargandoChoferes.value = false;
  }
}

let consulta = 0;
async function cargar() {
  if (!choferId.value) {
    datos.value = null;
    return;
  }
  const esta = ++consulta;
  cargando.value = true;
  error.value = "";
  try {
    const { data } = await choferService.misEnvios(choferId.value);
    if (esta === consulta) datos.value = data;
  } catch (e) {
    if (esta === consulta) {
      error.value = e.userMessage || "No fue posible cargar los envíos del chofer.";
      datos.value = null;
    }
  } finally {
    if (esta === consulta) cargando.value = false;
  }
}

watch(choferId, (id) => {
  router.replace({ query: id ? { chofer: id } : {} });
  cargar();
});
onMounted(() => {
  cargarChoferes();
  cargar();
});
// Al volver a la pestaña los datos pueden haber cambiado: el chofer sigue trabajando.
useRefrescoAlVolver(cargar);

const verEnvio = (id) => router.push(`/envios/${id}`);
</script>

<template>
  <div>
    <PageHeader
      title="Vista del chofer"
      subtitle="Lo que tiene un chofer ahora mismo, tal como lo ve en su teléfono. Solo consulta."
    >
      <router-link
        class="btn btn-secondary"
        :to="{
          path: '/transportacion/choferes/historial',
          query: choferId ? { chofer: choferId } : {},
        }"
      >
        <History :size="15" /> Historial
      </router-link>
      <button class="btn btn-ghost" :disabled="cargando || !choferId" @click="cargar">
        <RefreshCw :size="15" /> Actualizar
      </button>
    </PageHeader>

    <div class="selector base-card">
      <label class="campo">
        <span>Chofer</span>
        <select v-model="choferId" class="form-control" :disabled="cargandoChoferes">
          <option value="">{{ cargandoChoferes ? "Cargando…" : "Elige un chofer" }}</option>
          <option v-for="c in choferes" :key="c.choferInternoId" :value="c.choferInternoId">
            {{ c.nombre }}{{ c.activo ? "" : " (inactivo)" }}
          </option>
        </select>
      </label>
    </div>

    <ResumenAnimado
      v-if="datos?.vinculado && !cargando"
      class="resumen"
      v-model:seleccionado="seccion"
      :items="resumen"
      seleccionable
      etiqueta="Resumen del chofer; toca una tarjeta para ver solo esa parte"
    />

    <p v-if="error" class="aviso-error">{{ error }}</p>

    <BaseCard v-if="!choferId" :padded="false">
      <EmptyState
        title="Elige un chofer"
        text="Verás lo que tiene por confirmar, a su cargo y lo que espera que le reciban."
      />
    </BaseCard>
    <div v-else-if="cargando && !datos" class="page-loading">Cargando los envíos del chofer…</div>
    <BaseCard v-else-if="datos && !total" :padded="false">
      <EmptyState
        :title="`${elegido?.nombre || 'El chofer'} no tiene envíos a su cargo`"
        text="Lo que ya entregó está en su historial."
      />
    </BaseCard>

    <template v-else-if="datos">
      <!-- Le entregaron estos envíos y aún no confirma que los recibió. -->
      <BaseCard
        v-if="porConfirmar.length && ver('porConfirmar')"
        :title="`Por confirmar (${porConfirmar.length})`"
        :padded="false"
      >
        <div class="table-responsive">
          <table class="data-table">
            <thead>
              <tr>
                <th>Envío</th>
                <th>Desde</th>
                <th>Equipos</th>
                <th>Se lo entregaron</th>
                <th>QR</th>
                <th class="actions-cell">Ver</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="x in porConfirmar" :key="x.envioId">
                <td data-label="Envío">
                  <span class="cell-strong">{{ x.numeroEnvio }}</span>
                </td>
                <td data-label="Desde">{{ x.origen }}</td>
                <td data-label="Equipos">{{ x.cantidadEquipos }}</td>
                <td data-label="Se lo entregaron">{{ fechaHora(x.fechaEntrega) }}</td>
                <td data-label="QR">
                  <span v-if="x.fechaPrimerEscaneo" class="espera"
                    >Escaneado, sin confirmar ({{ fechaHora(x.fechaPrimerEscaneo) }})</span
                  >
                  <span v-else class="sub">Sin escanear</span>
                </td>
                <td class="actions-cell" data-label="Ver">
                  <button class="table-action" title="Ver el envío" @click="verEnvio(x.envioId)">
                    <Eye :size="16" />
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </BaseCard>

      <!-- Lo que lleva encima y aún no entrega. -->
      <BaseCard
        v-if="aCargo.length && ver('aCargo')"
        :title="`A su cargo (${aCargo.length})`"
        :padded="false"
      >
        <div class="table-responsive">
          <table class="data-table">
            <thead>
              <tr>
                <th>Envío</th>
                <th>Ruta</th>
                <th>Entregar en</th>
                <th>Equipos</th>
                <th>Estado</th>
                <th class="actions-cell">Ver</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="x in aCargo" :key="x.envioId">
                <td data-label="Envío">
                  <span class="cell-strong">{{ x.numeroEnvio }}</span>
                  <small v-if="declarados.has(x.envioId)" class="sub espera"
                    >Retiro declarado: falta que lo confirme</small
                  >
                </td>
                <td data-label="Ruta">{{ x.origen }} → {{ x.destino }}</td>
                <td data-label="Entregar en">{{ x.entregarEn }}</td>
                <td data-label="Equipos">{{ x.cantidadEquipos }}</td>
                <td data-label="Estado"><StatusBadge :status="x.estadoCodigo" /></td>
                <td class="actions-cell" data-label="Ver">
                  <button class="table-action" title="Ver el envío" @click="verEnvio(x.envioId)">
                    <Eye :size="16" />
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </BaseCard>

      <!-- Ya los dejó: siguen siendo suyos hasta que Transportación o la filial confirmen. -->
      <BaseCard
        v-if="enDestino.length && ver('enDestino')"
        :title="`Entregados, esperando que los reciban (${enDestino.length})`"
        :padded="false"
      >
        <div class="table-responsive">
          <table class="data-table">
            <thead>
              <tr>
                <th>Envío</th>
                <th>Los recibe</th>
                <th>Equipos</th>
                <th>Código del chofer</th>
                <th class="actions-cell">Ver</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="x in enDestino" :key="x.envioId">
                <td data-label="Envío">
                  <span class="cell-strong">{{ x.numeroEnvio }}</span>
                  <small class="sub">Desde {{ x.origen }}</small>
                </td>
                <td data-label="Los recibe">{{ recibe(x) }}</td>
                <td data-label="Equipos">{{ x.cantidadEquipos }}</td>
                <td data-label="Código del chofer">{{ estadoCodigo(x) }}</td>
                <td class="actions-cell" data-label="Ver">
                  <button class="table-action" title="Ver el envío" @click="verEnvio(x.envioId)">
                    <Eye :size="16" />
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </BaseCard>

      <!-- Transportación se los pasó a otro chofer: responde éste hasta que el nuevo confirme. -->
      <BaseCard
        v-if="esperandoOtro.length && ver('esperandoOtro')"
        :title="`Esperando a otro chofer (${esperandoOtro.length})`"
        :padded="false"
      >
        <div class="table-responsive">
          <table class="data-table">
            <thead>
              <tr>
                <th>Envío</th>
                <th>Va a</th>
                <th>Chofer nuevo</th>
                <th>Desde</th>
                <th class="actions-cell">Ver</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="x in esperandoOtro" :key="x.envioId">
                <td data-label="Envío">
                  <span class="cell-strong">{{ x.numeroEnvio }}</span>
                </td>
                <td data-label="Va a">{{ x.destino }}</td>
                <td data-label="Chofer nuevo">{{ x.choferNuevo }}</td>
                <td data-label="Desde">{{ fechaHora(x.desde) }}</td>
                <td class="actions-cell" data-label="Ver">
                  <button class="table-action" title="Ver el envío" @click="verEnvio(x.envioId)">
                    <Eye :size="16" />
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </BaseCard>
    </template>
  </div>
</template>

<style scoped>
.resumen {
  margin: 0 0 14px;
}
/* El selector, en una franja arriba; el resumen va debajo, en tarjetas (ResumenAnimado). */
.selector {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 12px 24px;
  padding: 14px 16px;
  margin-bottom: 14px;
}
.campo {
  display: grid;
  gap: 5px;
  flex: 0 1 340px;
  min-width: 220px;
  color: var(--muted);
  font-size: 12px;
  font-weight: 600;
}

.base-card + .base-card {
  margin-top: 14px;
}
.sub {
  display: block;
  color: #5b6779;
}
.sub.espera,
.espera {
  color: #9a5b00;
}
.aviso-error {
  margin: 0 0 14px;
  padding: 10px 14px;
  border: 1px solid #f5c2c0;
  border-radius: 8px;
  background: #fdecea;
  color: #b42318;
}

/* Teléfono (la tabla se vuelve tarjetas en main.css): etiqueta a la izquierda y valor a la derecha. */
@media (max-width: 720px) {
  .campo {
    flex-basis: 100%;
  }
  .data-table td {
    flex-wrap: wrap;
    justify-content: flex-end;
    column-gap: 6px;
    overflow-wrap: anywhere;
  }
  .data-table td::before {
    margin-right: auto;
  }
  .sub {
    flex-basis: 100%;
    text-align: right;
  }
}
</style>
