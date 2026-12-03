<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import {
  ClipboardCheck,
  Eye,
  History,
  PackageOpen,
  QrCode,
  RefreshCw,
  Smartphone,
  Truck,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import ResumenAnimado from "@/components/common/ResumenAnimado.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import EmptyState from "@/components/common/EmptyState.vue";
import PanelQrEntregaSede from "@/components/chofer/PanelQrEntregaSede.vue";
import { tramiteService } from "@/services/tramiteService";
import { useAuthStore } from "@/stores/authStore";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { usePanelEntregaTramite } from "@/composables/usePanelEntregaTramite";
import { cuandoRD, fechaHora, haceCuanto } from "@/utils/fechas";
// El panel del QR usa los botones y avisos de las pantallas de teléfono (clases chofer-*).
import "@/assets/styles/pantalla-movil.css";

/**
 * Lo de Trámite y Archivo ahora mismo, para el superadministrador, dentro del sistema: lo que
 * espera en Transportación, lo que lleva encima cada quien y lo entregado que Tecnología aún no
 * confirma. Puede acotarlo a un usuario. Solo consulta, salvo volver a mostrar o generar el código
 * de una entrega trabada (queda registrado). Quien traslada trabaja en su pantalla de teléfono.
 */
const route = useRoute();
const router = useRouter();
const auth = useAuthStore();
if (!auth.esGlobal) router.replace("/tramite");

// Política tramite.renovar (tramite.traslado o parametros.administrar), como en la pantalla de Trámite.
const puedeRenovar = computed(
  () => auth.can("tramite.traslado") || auth.can("parametros.administrar"),
);
const usuarioId = ref(route.query.usuario || "");
const usuarios = ref([]);
const cargando = ref(true);
const error = ref("");
const datos = ref(null);

const elegido = computed(() => usuarios.value.find((u) => u.usuarioId === usuarioId.value));
const porRecoger = computed(() => (usuarioId.value ? [] : (datos.value?.porRecoger ?? [])));
// Lo que lleva el propio superadministrador (si además traslada) va con lo de los demás.
const enTraslado = computed(() =>
  [
    ...(datos.value?.llevoEncima ?? []).map((e) => ({ ...e, llevaNombre: "Tú" })),
    ...(datos.value?.deCompaneros ?? []),
  ].sort((a, b) => new Date(a.desde) - new Date(b.desde)),
);
const porConfirmar = computed(() => datos.value?.porConfirmar ?? []);
const total = computed(
  () => porRecoger.value.length + enTraslado.value.length + porConfirmar.value.length,
);
const resumen = computed(() => [
  ...(usuarioId.value
    ? []
    : [
        {
          clave: "porRecoger",
          texto: "por recoger",
          cantidad: porRecoger.value.length,
          tono: "aviso",
          icono: PackageOpen,
        },
      ]),
  {
    clave: "enTraslado",
    texto: "en traslado",
    cantidad: enTraslado.value.length,
    tono: "primario",
    icono: Truck,
  },
  {
    clave: "porConfirmar",
    texto: "por confirmar en Tecnología",
    cantidad: porConfirmar.value.length,
    tono: "ok",
    icono: ClipboardCheck,
  },
]);

// La sección elegida en las tarjetas del resumen ("" = todas).
const seccion = ref("");
const ver = (clave) => !seccion.value || seccion.value === clave;
// Si ya no hay de lo elegido (o se eligió un usuario y "por recoger" no aplica), se quita.
watch([datos, usuarioId], () => {
  const item = resumen.value.find((r) => r.clave === seccion.value);
  if (seccion.value && !item?.cantidad) seccion.value = "";
});

const faltan = (n) => (n === 1 ? "1 faltante" : `${n} faltantes`);
const equipos = (n) => (n === 1 ? "1 equipo" : `${n} equipos`);
const totalEquipos = (envio) => (envio.equipos?.length ?? 0) + (envio.equiposFaltantes ?? 0);
const equiposLote = (lote) => lote.envios.reduce((s, e) => s + totalEquipos(e), 0);
const desdeLote = (lote) =>
  lote.envios.reduce((min, e) => (!min || e.desde < min ? e.desde : min), "");

/** Cómo está el código que Trámite muestra a soporte técnico. */
function estadoCodigo(lote) {
  if (lote.escaneadoPor) return { texto: `Escaneado por ${lote.escaneadoPor}`, tono: "info" };
  if (!lote.tieneCodigo) return { texto: "Sin código: se genera al mostrarlo", tono: "neutro" };
  if (lote.vencido) return { texto: "Código vencido", tono: "aviso" };
  return { texto: `Vigente; vence ${cuandoRD(lote.venceEn)}`, tono: "ok" };
}

async function cargarUsuarios() {
  try {
    usuarios.value = (await tramiteService.usuariosDelHistorial()).data;
  } catch {
    // Sin la lista se sigue viendo lo de todos: el filtro es una ayuda, no una condición.
    usuarios.value = [];
  }
}

let consulta = 0;
async function cargar() {
  const esta = ++consulta;
  error.value = "";
  try {
    const { data } = await tramiteService.obtenerPendientes(usuarioId.value || null);
    if (esta === consulta) datos.value = data;
  } catch (e) {
    // Con mala señal la recarga puede fallar: se avisa sin borrar lo último que se vio.
    if (esta === consulta) error.value = e.userMessage || "No fue posible cargar los envíos.";
  } finally {
    if (esta === consulta) cargando.value = false;
  }
}

const { panel, estadoDelPanel, liberarPanel, refrescarPanel, claveLote, renovando, mostrarCodigo } =
  usePanelEntregaTramite(cargar, puedeRenovar);
const notaPanel = computed(() =>
  panel.value?.entregadoPor
    ? `${panel.value.entregadoPor} sigue respondiendo por los equipos hasta que soporte técnico confirme.`
    : "Quien entregó sigue respondiendo por los equipos hasta que soporte técnico confirme.",
);

watch(usuarioId, (id) => {
  router.replace({ query: id ? { usuario: id } : {} });
  cargando.value = true;
  cargar();
});
onMounted(() => {
  cargarUsuarios();
  cargar();
});
// Al volver a la pestaña los datos pueden haber cambiado: Trámite sigue trabajando.
useRefrescoAlVolver(cargar);

const verEnvio = (id) => router.push(`/envios/${id}`);
</script>

<template>
  <div>
    <PageHeader
      title="Por recoger y en traslado"
      subtitle="Lo que Trámite y Archivo tiene pendiente ahora: en Transportación, en camino y por confirmar en Tecnología."
    >
      <router-link
        v-if="auth.can('tramite.traslado')"
        class="btn btn-secondary"
        to="/tramite"
        title="La pantalla de Trámite, para recoger y entregar"
      >
        <Smartphone :size="15" /> Pantalla de Trámite
      </router-link>
      <router-link
        class="btn btn-secondary"
        :to="{
          path: '/tramite-archivo/historial',
          query: usuarioId ? { usuario: usuarioId } : {},
        }"
      >
        <History :size="15" /> Historial
      </router-link>
      <button class="btn btn-ghost" :disabled="cargando" @click="cargar">
        <RefreshCw :size="15" /> Actualizar
      </button>
    </PageHeader>

    <div class="selector base-card">
      <label class="campo">
        <span>Usuario</span>
        <select v-model="usuarioId" class="form-control">
          <option value="">Todos los usuarios</option>
          <option v-for="u in usuarios" :key="u.usuarioId" :value="u.usuarioId">
            {{ u.nombre }}
          </option>
        </select>
      </label>
    </div>

    <ResumenAnimado
      v-if="datos && !cargando"
      v-model:seleccionado="seccion"
      class="resumen"
      :items="resumen"
      seleccionable
      etiqueta="Resumen; toca una tarjeta para ver solo esa parte"
    />

    <p v-if="error" class="aviso-error">{{ error }}</p>
    <p v-if="puedeRenovar" class="nota">
      Solo consulta: recoger y entregar lo hace el personal de Trámite y Archivo. Sí puedes mostrar
      o generar de nuevo el código de una entrega por confirmar, si quien entregó no puede.
    </p>

    <div v-if="cargando && !datos" class="page-loading">Cargando…</div>
    <BaseCard v-else-if="datos && !total" :padded="false">
      <EmptyState
        :title="
          usuarioId
            ? `${elegido?.nombre || 'Ese usuario'} no tiene envíos pendientes`
            : 'Nada pendiente en Trámite y Archivo'
        "
        :text="
          usuarioId
            ? 'No lleva envíos encima ni tiene entregas por confirmar.'
            : 'No hay envíos esperando en Transportación, en camino ni por confirmar.'
        "
      />
    </BaseCard>

    <template v-else-if="datos">
      <!-- Lo que espera en Transportación no es de nadie todavía: solo con «Todos». -->
      <BaseCard
        v-if="porRecoger.length && ver('porRecoger')"
        :title="`Por recoger en Transportación (${porRecoger.length})`"
        :padded="false"
      >
        <div class="table-responsive">
          <table class="data-table">
            <thead>
              <tr>
                <th>Envío</th>
                <th>Filial</th>
                <th>Equipos</th>
                <th>Esperando</th>
                <th class="actions-cell">Ver</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="x in porRecoger" :key="x.envioId">
                <td data-label="Envío">
                  <span class="cell-strong">{{ x.numeroEnvio }}</span>
                </td>
                <td data-label="Filial">{{ x.filial }}</td>
                <td data-label="Equipos">
                  {{ equipos(totalEquipos(x)) }}
                  <small v-if="x.equiposFaltantes" class="sub espera">{{
                    faltan(x.equiposFaltantes)
                  }}</small>
                </td>
                <td data-label="Esperando">
                  {{ haceCuanto(x.desde) }}
                  <small class="sub">{{ fechaHora(x.desde) }}</small>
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

      <BaseCard
        v-if="enTraslado.length && ver('enTraslado')"
        :title="`En traslado a Tecnología (${enTraslado.length})`"
        :padded="false"
      >
        <div class="table-responsive">
          <table class="data-table">
            <thead>
              <tr>
                <th>Envío</th>
                <th>Lo lleva</th>
                <th>Filial</th>
                <th>Equipos</th>
                <th>Recogido</th>
                <th class="actions-cell">Ver</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="x in enTraslado" :key="x.envioId">
                <td data-label="Envío">
                  <span class="cell-strong">{{ x.numeroEnvio }}</span>
                </td>
                <td data-label="Lo lleva">{{ x.llevaNombre }}</td>
                <td data-label="Filial">{{ x.filial }}</td>
                <td data-label="Equipos">
                  {{ equipos(totalEquipos(x)) }}
                  <small v-if="x.equiposFaltantes" class="sub espera">{{
                    faltan(x.equiposFaltantes)
                  }}</small>
                </td>
                <td data-label="Recogido">
                  {{ haceCuanto(x.desde) }}
                  <small class="sub">{{ fechaHora(x.desde) }}</small>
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

      <!-- Entregado en Tecnología: sigue siendo de quien entregó hasta que soporte confirme. -->
      <BaseCard
        v-if="porConfirmar.length && ver('porConfirmar')"
        :title="`Por confirmar en Tecnología (${porConfirmar.length})`"
        :padded="false"
      >
        <div class="table-responsive">
          <table class="data-table">
            <thead>
              <tr>
                <th>Envíos</th>
                <th>Entregó</th>
                <th>Equipos</th>
                <th>Entregado</th>
                <th>Código</th>
                <th v-if="puedeRenovar" class="actions-cell">Acción</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="lote in porConfirmar" :key="claveLote(lote)">
                <td data-label="Envíos">
                  <span class="envios-lote">
                    <a
                      v-for="e in lote.envios"
                      :key="e.envioId"
                      href="#"
                      class="cell-strong"
                      @click.prevent="verEnvio(e.envioId)"
                      >{{ e.numeroEnvio }}</a
                    >
                  </span>
                </td>
                <td data-label="Entregó">{{ lote.entregadoPor }}</td>
                <td data-label="Equipos">{{ equipos(equiposLote(lote)) }}</td>
                <td data-label="Entregado">
                  {{ haceCuanto(desdeLote(lote)) }}
                  <small class="sub">{{ fechaHora(desdeLote(lote)) }}</small>
                </td>
                <td data-label="Código">
                  <span class="estado" :class="estadoCodigo(lote).tono">{{
                    estadoCodigo(lote).texto
                  }}</span>
                </td>
                <td v-if="puedeRenovar" class="actions-cell" data-label="Acción">
                  <button
                    class="btn btn-secondary btn-codigo"
                    :disabled="Boolean(renovando)"
                    @click="mostrarCodigo(lote)"
                  >
                    <template v-if="lote.escaneadoPor"><Eye :size="15" /> Ver estado</template>
                    <template v-else>
                      <QrCode :size="15" />
                      {{
                        lote.tieneCodigo && lote.vencido ? "Generar código nuevo" : "Mostrar código"
                      }}
                    </template>
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </BaseCard>
    </template>

    <PanelQrEntregaSede
      :abierto="Boolean(panel)"
      :token="panel?.token ?? ''"
      :codigo="panel?.codigo ?? ''"
      :vence-en="panel?.venceEn ?? ''"
      :numeros-envio="panel?.numerosEnvio ?? []"
      url-base="/tecnologia/recibir-tramite"
      titulo="Entrega en Tecnología"
      instruccion="Muéstrale este código a soporte técnico para que lo escanee con su celular, o díctaselo."
      texto-qr="QR para que soporte técnico confirme la entrega"
      :nota="notaPanel"
      :escaneado-por="panel?.escaneadoPor ?? ''"
      :fecha-escaneo="panel?.fechaEscaneo ?? ''"
      :consultar-estado="estadoDelPanel"
      :puede-liberar="puedeRenovar"
      @liberar="liberarPanel"
      @refrescar="refrescarPanel"
      @confirmado="cargar"
      @cerrar="panel = null"
    />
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

.nota {
  margin: 0 0 14px;
  color: var(--muted);
  font-size: 13px;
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
.envios-lote {
  display: flex;
  flex-wrap: wrap;
  gap: 2px 10px;
}
.envios-lote a {
  color: var(--ink);
  text-decoration: none;
}
.envios-lote a:hover {
  color: var(--primary);
  text-decoration: underline;
}

/* El estado del código, con los mismos verdes y ámbares que el resto del sistema. */
.estado {
  display: inline-block;
  padding: 2px 9px;
  border-radius: 999px;
  background: #eef1f4;
  color: #4a5565;
  font-size: 12px;
  font-weight: 600;
}
.estado.ok {
  background: #e7f6ee;
  color: #1a7f4b;
}
.estado.aviso {
  background: #fff4e5;
  color: #7a4b00;
}
.estado.info {
  background: #eef4f8;
  color: var(--primary);
}
.btn-codigo {
  white-space: nowrap;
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
    text-align: right;
  }
  .data-table td::before {
    margin-right: auto;
  }
  .sub {
    flex-basis: 100%;
    text-align: right;
  }
  .envios-lote {
    justify-content: flex-end;
  }
}
</style>
