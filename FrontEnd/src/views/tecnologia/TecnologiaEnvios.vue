<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { RouterLink, useRoute, useRouter } from "vue-router";
import { Bell, CheckCheck, RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import Pagination from "@/components/common/Pagination.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import BaseTable from "@/components/common/BaseTable.vue";
import { aPagina, filas } from "@/services/paginacion";
import { envioService } from "@/services/envioService";
import { catalogoService } from "@/services/catalogoService";
import { equipoService } from "@/services/equipoService";
import { notificacionService } from "@/services/notificacionService";
import { useUiStore } from "@/stores/uiStore";
import { avisar, confirmAction, escapeHtml, notifyNotificationsChanged } from "@/utils/confirm";
import { recepcionService } from "@/services/recepcionService";
import { useRefrescoAlVolver } from "@/composables/useRefrescoAlVolver";
import { volverAPrimeraPagina } from "@/composables/useFiltroAvanzado";
import { vistaTecnologia } from "@/config/vistasTecnologia";

// Las tres pantallas de envíos comparten componente: cambian los estados que consultan y qué
// hace el botón de confirmar, no el trabajo de cargar, paginar y dibujar. La vista la define
// la ruta, no un parámetro de consulta, para que el menú marque la activa sin ambigüedad.
const route = useRoute();
const router = useRouter();
const ui = useUiStore();

const vista = computed(() => vistaTecnologia(route.meta.vista));

const loading = ref(true);
const shipments = ref([]);
const states = ref([]);
const notificationCount = ref(0);
const page = ref(1);
const pageSize = 10;
const totalItems = ref(0);

const idDe = (codigo) => states.value.find((x) => x.codigo === codigo)?.estadoEnvioId;
const codigoDe = (id) => states.value.find((x) => x.estadoEnvioId === id)?.codigo || "";

const filasEnvios = computed(() =>
  shipments.value.map((x) => {
    const codigo = codigoDe(x.estadoEnvioId);
    // El botón depende del estado de ESTA fila, no solo de la pantalla. Antes bastaba con que la
    // vista tuviera acción para pintarlo en todas, así que la tabla ofrecía una acción cada vez
    // que llegaba un envío que no tocaba: un filtro que no se aplicó, una fila que cambió de
    // estado en otra pestaña, o el propio envío justo después de accionarlo y antes de recargar.
    // El backend lo rechazaba —el guardia de transiciones hace su trabajo—, pero el usuario ya
    // había pulsado. Una tabla no debe prometer lo que el flujo no permite.
    const accionable =
      Boolean(vista.value?.accion) && (vista.value?.estados ?? []).includes(codigo);
    return {
      id: x.envioId,
      number: x.numeroEnvio,
      transport: x.nombreTipoTransporte || "Sin indicar",
      description: x.observaciones || "Sin descripción",
      status: codigo,
      canConfirm: accionable,
      confirmTitle: vista.value?.textoAccion,
    };
  }),
);

async function load() {
  if (!vista.value) return;
  loading.value = true;
  try {
    const [enviosPagina, estados, notificaciones] = await Promise.all([
      // Solo los estados de esta pantalla: así el total y la paginación son los suyos y no los
      // de un montón mezclado.
      envioService.paged({
        page: page.value,
        pageSize,
        estadoCodigos: vista.value.estados,
        // Solo la pantalla "En camino" la declara: EN_TRANSITO también lo usan los envíos
        // institucionales, que van camino de Transportación y no son asunto de este módulo.
        estrategiaTransporte: vista.value.estrategia,
      }),
      catalogoService.allStates(),
      notificacionService.listTechnology({ pageSize: 1 }),
    ]);
    shipments.value = filas(enviosPagina);
    totalItems.value = aPagina(enviosPagina).totalItems;
    states.value = estados;
    notificationCount.value = aPagina(notificaciones).totalItems;
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible cargar Tecnología.", "error");
  } finally {
    loading.value = false;
  }
}

async function recibirEnvio(row) {
  try {
    const associations = filas(await envioService.equipment(row.id, { pageSize: 100 }));
    const equipment = await Promise.all(
      associations.map(async (association) => {
        const { data } = await equipoService.get(association.equipoId);
        return {
          ...data,
          ticket: association.numeroTicket,
          observations: association.observaciones,
        };
      }),
    );
    const details = equipment.length
      ? `<div style="text-align:left;max-height:330px;overflow:auto">${equipment
          .map(
            (item) =>
              `<div style="border:1px solid #e1e6ee;border-radius:6px;padding:10px;margin:8px 0"><strong>${escapeHtml(item.marca)} ${escapeHtml(item.modelo)}</strong><br><small>Serial: ${escapeHtml(item.numeroSerie)} · Activo: ${escapeHtml(item.codigoActivo)} · Ticket: ${escapeHtml(item.ticket)}</small><br><small>${escapeHtml(item.observations)}</small></div>`,
          )
          .join("")}</div>`
      : "<p>Este envío no tiene equipos asociados.</p>";
    const confirmed = await confirmAction({
      title: `Recibir envío ${row.number}`,
      html: `<p>Verifica los equipos antes de confirmar la recepción:</p>${details}`,
      confirmText: "Confirmar recepción",
    });
    if (!confirmed) return;
    const reviewState = states.value.find((state) => state.codigo === "EN_REVISION");
    if (!reviewState) throw new Error("El estado EN_REVISION no está configurado.");
    await envioService.changeState(row.id, {
      estadoDestinoId: reviewState.estadoEnvioId,
      observaciones: "Equipos recibidos y verificados por Tecnología.",
    });
    ui.notify("Recepción confirmada. El envío pasó a revisión.", "success");
    notifyNotificationsChanged();
    await load();
  } catch (error) {
    ui.notify(error.userMessage || error.message || "No fue posible recibir el envío.", "error");
  }
}

// Recibir todos los de esta pantalla de una vez, conformes. Es para el lote que llegó bien: el
// servidor deja fuera los que tienen incidencias reportadas (y cualquiera que no se pueda cerrar)
// y dice por qué, para recibirlos uno a uno en su pantalla.
const recibiendoLote = ref(false);

async function recibirLote() {
  if (!vista.value?.lote || recibiendoLote.value) return;
  recibiendoLote.value = true;
  try {
    // Todos los que esperan, no solo la página que se ve.
    const pendientes = filas(
      await envioService.paged({
        page: 1,
        pageSize: 100,
        estadoCodigos: vista.value.estados,
        estrategiaTransporte: vista.value.estrategia,
      }),
    );
    if (!pendientes.length) {
      ui.notify("No hay envíos en espera de recepción.", "info");
      return;
    }
    const lista = pendientes
      .map((x) => `<li><strong>${escapeHtml(x.numeroEnvio)}</strong></li>`)
      .join("");
    const confirmado = await confirmAction({
      title: "Recibir todos conformes",
      html:
        `<p>Se recibirán <strong>${pendientes.length}</strong> envíos con todos sus equipos <strong>conformes</strong>. ` +
        `Quedarán como <strong>Recibido por Tecnología</strong>, un estado final.</p>` +
        `<p>Los que tengan incidencias reportadas no se recibirán: quedarán en la lista para hacerlo equipo por equipo.</p>` +
        `<ul style="text-align:left;max-height:220px;overflow:auto;margin:8px 0;padding-left:20px">${lista}</ul>`,
      confirmText: `Recibir ${pendientes.length}`,
    });
    if (!confirmado) return;

    const { data } = await recepcionService.receiveBatch(pendientes.map((x) => x.envioId));
    const recibidos = data.recibidos?.length ?? 0;
    const omitidos = data.omitidos ?? [];
    if (omitidos.length) {
      await avisar({
        title: recibidos
          ? `${recibidos} recibidos, ${omitidos.length} pendientes`
          : "No se recibió ninguno",
        html:
          `<p>Estos envíos no se recibieron y siguen en la lista:</p>` +
          `<ul style="text-align:left;max-height:260px;overflow:auto;padding-left:20px">${omitidos
            .map(
              (x) =>
                `<li><strong>${escapeHtml(x.numeroEnvio || `#${x.envioId}`)}</strong>: ${escapeHtml(x.motivo)}</li>`,
            )
            .join("")}</ul>`,
        icon: recibidos ? "info" : "warning",
      });
    } else {
      ui.notify(`${recibidos} envíos recibidos conformes por Tecnología.`, "success");
    }
    notifyNotificationsChanged();
    await volverAPrimeraPagina(page, load);
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible recibir los envíos.", "error");
  } finally {
    recibiendoLote.value = false;
  }
}

function confirmar(row) {
  if (vista.value?.accion === "recibir") return recibirEnvio(row);
  if (vista.value?.accion === "verificar") return router.push(`/tecnologia/recepciones/${row.id}`);
}

onMounted(load);
useRefrescoAlVolver(load);
watch(page, load);
// Al pasar de una pantalla a otra cambia la ruta pero no el componente: sin esto la lista se
// quedaría con los envíos de la pantalla anterior.
watch(
  () => route.meta.vista,
  () => volverAPrimeraPagina(page, load),
);
</script>

<template>
  <div v-if="vista">
    <PageHeader :title="vista.titulo" :subtitle="vista.subtitulo">
      <RouterLink class="btn btn-ghost" to="/notificaciones">
        <Bell :size="15" /> Notificaciones
        <strong v-if="notificationCount">{{ notificationCount }}</strong>
      </RouterLink>
      <button class="btn btn-ghost" :disabled="loading" @click="load">
        <RefreshCw :size="15" /> Actualizar
      </button>
      <button
        v-if="vista.lote"
        class="btn btn-primary"
        :disabled="loading || recibiendoLote || !totalItems"
        title="Recibe conformes todos los envíos en espera; los que tienen incidencias se dejan para recibirlos uno a uno"
        @click="recibirLote"
      >
        <CheckCheck :size="15" /> {{ recibiendoLote ? "Recibiendo…" : "Recibir todos conformes" }}
      </button>
    </PageHeader>

    <BaseCard :title="vista.subtitulo" :padded="false">
      <BaseTable
        :columns="vista.columnas"
        :rows="filasEnvios"
        :loading="loading"
        @confirm="confirmar"
        @view="(row) => router.push(`/envios/${row.id}`)"
      />
    </BaseCard>
    <Pagination
      :page="page"
      :total="totalItems"
      :page-size="pageSize"
      @update:page="page = $event"
    />
  </div>
</template>
