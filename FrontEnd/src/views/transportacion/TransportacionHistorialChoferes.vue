<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import {
  Eye,
  ListChecks,
  PackageCheck,
  PackageX,
  RefreshCw,
  Repeat,
  TimerOff,
  Truck,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import ResumenAnimado from "@/components/common/ResumenAnimado.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import EmptyState from "@/components/common/EmptyState.vue";
import Pagination from "@/components/common/Pagination.vue";
import { choferService } from "@/services/choferService";
import { useReglasStore } from "@/stores/reglasStore";
import { diaDeRD, horaRD, hoyRD, partesDelDia } from "@/utils/fechas";

/**
 * Lo que terminó para los choferes (entregado, rechazado, reasignado, QR vencido), de todos o de
 * uno. Para Transportación y el superadministrador, dentro del sistema. El chofer ve el suyo en
 * su teléfono (Mi historial).
 */
const POR_PAGINA = 25;
const ESTADOS = {
  Finalizada: {
    texto: "Entregado",
    tono: "ok",
    icono: PackageCheck,
    uno: "entregado",
    varios: "entregados",
  },
  Rechazada: {
    texto: "Rechazado",
    tono: "error",
    icono: PackageX,
    uno: "rechazado",
    varios: "rechazados",
  },
  Reemplazada: {
    texto: "Reasignado",
    tono: "neutro",
    icono: Repeat,
    uno: "reasignado",
    varios: "reasignados",
  },
  Vencida: {
    texto: "QR vencido",
    tono: "aviso",
    icono: TimerOff,
    uno: "con QR vencido",
    varios: "con QR vencido",
  },
};

const route = useRoute();
const router = useRouter();
const diasPorDefecto = useReglasStore().reglas.diasHistorialPorDefecto;
const desde = ref(hoyRD(diasPorDefecto - 1));
const hasta = ref(hoyRD());
const choferId = ref(route.query.chofer ? Number(route.query.chofer) : "");
const choferes = ref([]);
const cargando = ref(true);
const error = ref("");
const items = ref([]);
const pagina = ref(1);

// Atajos de rango, contando hoy. El activo se resalta.
const atajos = [
  { texto: "Hoy", dias: 1 },
  { texto: "7 días", dias: 7 },
  { texto: "30 días", dias: 30 },
];
const atajoActivo = computed(() =>
  hasta.value === hoyRD() ? atajos.find((a) => desde.value === hoyRD(a.dias - 1)) : null,
);
function usarAtajo(a) {
  desde.value = hoyRD(a.dias - 1);
  hasta.value = hoyRD();
}

const estado = (r) => ESTADOS[r] || { texto: r, tono: "neutro" };
const resumen = computed(() => {
  const cuenta = {};
  for (const i of items.value) cuenta[i.resultado] = (cuenta[i.resultado] || 0) + 1;
  const total = items.value.length;
  return [
    {
      clave: "total",
      texto: total === 1 ? "entrega" : "entregas",
      cantidad: total,
      tono: "primario",
      icono: ListChecks,
      esTotal: true,
    },
    ...Object.entries(ESTADOS).map(([clave, e]) => ({
      clave,
      texto: cuenta[clave] === 1 ? e.uno : e.varios,
      cantidad: cuenta[clave] || 0,
      tono: e.tono,
      icono: e.icono,
    })),
  ];
});
// El resultado elegido en las tarjetas del resumen ("" = todo). Las tarjetas siguen contando todo el rango.
const tipo = ref("");
const filtrados = computed(() =>
  tipo.value ? items.value.filter((i) => i.resultado === tipo.value) : items.value,
);
const visibles = computed(() =>
  filtrados.value.slice((pagina.value - 1) * POR_PAGINA, pagina.value * POR_PAGINA),
);
watch(tipo, () => (pagina.value = 1));
// Si al recargar ya no hay de lo elegido, se quita el filtro (su tarjeta queda apagada).
watch(items, (lista) => {
  if (tipo.value && !lista.some((i) => i.resultado === tipo.value)) tipo.value = "";
});
const fechaCorta = (valor) => {
  const { fecha } = partesDelDia(diaDeRD(valor));
  return fecha;
};

async function cargarChoferes() {
  try {
    choferes.value = (await choferService.choferesDelHistorial()).data;
  } catch {
    choferes.value = [];
  }
}

let consulta = 0;
async function cargar() {
  const esta = ++consulta;
  error.value = "";
  pagina.value = 1;
  if (desde.value && hasta.value && desde.value > hasta.value) {
    error.value = "La fecha «Desde» no puede ser posterior a «Hasta».";
    items.value = [];
    cargando.value = false;
    return;
  }
  cargando.value = true;
  try {
    const { data } = await choferService.historial(
      desde.value,
      hasta.value,
      choferId.value || null,
      { todos: true },
    );
    if (esta === consulta) items.value = data;
  } catch (e) {
    // El mensaje del servidor tal cual (p. ej. el límite de días del rango).
    if (esta === consulta) {
      error.value = e.userMessage || "No fue posible cargar el historial de los choferes.";
      items.value = [];
    }
  } finally {
    if (esta === consulta) cargando.value = false;
  }
}

watch(choferId, (id) => router.replace({ query: id ? { chofer: id } : {} }));
watch([desde, hasta, choferId], cargar);
onMounted(() => {
  cargarChoferes();
  cargar();
});

const verEnvio = (id) => router.push(`/envios/${id}`);
</script>

<template>
  <div>
    <PageHeader
      title="Historial de los choferes"
      subtitle="Las entregas que ya terminaron: entregadas, rechazadas, reasignadas o con el QR vencido."
    >
      <router-link
        class="btn btn-secondary"
        :to="{ path: '/transportacion/choferes', query: choferId ? { chofer: choferId } : {} }"
      >
        <Truck :size="15" /> Vista del chofer
      </router-link>
      <button class="btn btn-ghost" :disabled="cargando" @click="cargar">
        <RefreshCw :size="15" /> Actualizar
      </button>
    </PageHeader>

    <div class="filtros base-card">
      <div class="atajos" role="group" aria-label="Rango rápido">
        <button
          v-for="a in atajos"
          :key="a.texto"
          type="button"
          class="btn"
          :class="atajoActivo === a ? 'btn-primary' : 'btn-secondary'"
          @click="usarAtajo(a)"
        >
          {{ a.texto }}
        </button>
      </div>
      <label class="campo">
        <span>Desde</span>
        <input v-model="desde" type="date" class="form-control" :max="hasta || undefined" />
      </label>
      <label class="campo">
        <span>Hasta</span>
        <input v-model="hasta" type="date" class="form-control" :min="desde || undefined" />
      </label>
      <label class="campo chofer">
        <span>Chofer</span>
        <select v-model="choferId" class="form-control">
          <option value="">Todos los choferes</option>
          <option v-for="c in choferes" :key="c.choferInternoId" :value="c.choferInternoId">
            {{ c.nombre }}{{ c.activo ? "" : " (inactivo)" }}
          </option>
        </select>
      </label>
    </div>

    <p v-if="error" class="aviso-error">{{ error }}</p>

    <ResumenAnimado
      v-if="!cargando && items.length"
      class="resumen"
      v-model:seleccionado="tipo"
      :items="resumen"
      :total="items.length"
      seleccionable
      etiqueta="Resumen del rango; toca una tarjeta para filtrar"
    />

    <BaseCard :padded="false">
      <div v-if="cargando" class="page-loading">Cargando el historial…</div>
      <EmptyState
        v-else-if="!items.length && !error"
        title="Nada en esas fechas"
        text="Ningún chofer terminó entregas en ese rango. Prueba con otras fechas u otro chofer."
      />
      <template v-else-if="items.length">
        <div class="table-responsive">
          <table class="data-table">
            <thead>
              <tr>
                <th>Fecha</th>
                <th>Envío</th>
                <th>Chofer</th>
                <th>Ruta</th>
                <th>Resultado</th>
                <th class="actions-cell">Ver</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="x in visibles" :key="`${x.envioId}-${x.fecha}`">
                <td data-label="Fecha">
                  <span class="fecha">{{ fechaCorta(x.fecha) }}</span>
                  <small class="sub">{{ horaRD(x.fecha) }}</small>
                </td>
                <td data-label="Envío">
                  <span class="cell-strong">{{ x.numeroEnvio }}</span>
                  <small v-if="x.placaVehiculo" class="sub"
                    >Vehículo: {{ x.placaVehiculo
                    }}<template v-if="x.vehiculo"> · {{ x.vehiculo }}</template></small
                  >
                </td>
                <td data-label="Chofer">{{ x.chofer }}</td>
                <td data-label="Ruta">{{ x.origen }} → {{ x.destino }}</td>
                <td data-label="Resultado">
                  <span class="resultado" :class="estado(x.resultado).tono">{{
                    estado(x.resultado).texto
                  }}</span>
                  <small v-if="x.motivo" class="sub motivo">{{ x.motivo }}</small>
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
        <Pagination
          v-if="filtrados.length > POR_PAGINA"
          :page="pagina"
          :total="filtrados.length"
          :page-size="POR_PAGINA"
          @update:page="pagina = $event"
        />
      </template>
    </BaseCard>
  </div>
</template>

<style scoped>
.resumen {
  margin: 0 0 14px;
}
/* Los filtros en una franja: a lo ancho en la PC; en el teléfono, cada uno a todo el ancho. */
.filtros {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 12px 16px;
  padding: 14px 16px;
  margin-bottom: 14px;
}
.atajos {
  display: flex;
  gap: 6px;
}
.campo {
  display: grid;
  gap: 5px;
  flex: 0 1 170px;
  color: var(--muted);
  font-size: 12px;
  font-weight: 600;
}
.campo.chofer {
  flex: 1 1 240px;
  max-width: 340px;
}

/* El resultado, con los mismos verdes y rojos que el resto del sistema. */
.resultado {
  display: inline-block;
  padding: 2px 9px;
  border-radius: 999px;
  background: #eef1f4;
  color: #4a5565;
  font-size: 12px;
  font-weight: 600;
  white-space: nowrap;
}
.resultado.ok {
  background: #e7f6ee;
  color: #1a7f4b;
}
.resultado.error {
  background: #fdecea;
  color: #b42318;
}

.fecha {
  white-space: nowrap;
}
.sub {
  display: block;
  color: #5b6779;
}
.motivo {
  max-width: 280px;
  margin-top: 3px;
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
  .atajos {
    flex-basis: 100%;
  }
  .atajos .btn {
    flex: 1;
  }
  .campo {
    flex: 1 1 calc(50% - 8px);
  }
  .campo.chofer {
    flex-basis: 100%;
    max-width: none;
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
  .motivo {
    max-width: none;
  }
}
</style>
