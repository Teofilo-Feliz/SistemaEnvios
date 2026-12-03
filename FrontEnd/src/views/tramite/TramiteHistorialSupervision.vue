<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import {
  Archive,
  ListChecks,
  PackageCheck,
  PackageOpen,
  RefreshCw,
  UserRoundCheck,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import ResumenAnimado from "@/components/common/ResumenAnimado.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import EmptyState from "@/components/common/EmptyState.vue";
import Pagination from "@/components/common/Pagination.vue";
import { tramiteService } from "@/services/tramiteService";
import { useAuthStore } from "@/stores/authStore";
import { useReglasStore } from "@/stores/reglasStore";
import { horaRD, hoyRD, partesDelDia } from "@/utils/fechas";

/**
 * Lo que recogió y entregó la gente de Trámite y Archivo, de todos o de uno. Para el
 * superadministrador, dentro del sistema. Quien traslada ve el suyo en su teléfono (Mi historial).
 */
const POR_PAGINA = 25;
const ESTADOS = {
  RECOGIDO: {
    texto: "Recogido",
    tono: "info",
    icono: PackageOpen,
    uno: "recogido",
    varios: "recogidos",
  },
  ENTREGADO: {
    texto: "Entregado",
    tono: "ok",
    icono: PackageCheck,
    uno: "entregado",
    varios: "entregados",
  },
  ENTREGADO_EN_NOMBRE: {
    texto: "Entregado en nombre de otro",
    tono: "ok",
    icono: UserRoundCheck,
    uno: "entregado en nombre de otro",
    varios: "entregados en nombre de otro",
  },
};

const route = useRoute();
const router = useRouter();
// Solo el superadministrador ve lo de todos (el servidor le da a cualquier otro solo lo suyo):
// quien traslada tiene su historial en el teléfono.
if (!useAuthStore().esGlobal) router.replace("/tramite/historial");

const diasPorDefecto = useReglasStore().reglas.diasHistorialPorDefecto;
const desde = ref(hoyRD(diasPorDefecto - 1));
const hasta = ref(hoyRD());
const usuarioId = ref(route.query.usuario || "");
const usuarios = ref([]);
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

const estado = (accion) => ESTADOS[accion] || { texto: accion, tono: "neutro" };
const equipos = (n) => (n === 1 ? "1 equipo" : `${n} equipos`);
const resumen = computed(() => {
  const cuenta = {};
  for (const i of items.value) cuenta[i.accion] = (cuenta[i.accion] || 0) + 1;
  const total = items.value.length;
  return [
    {
      clave: "total",
      texto: total === 1 ? "movimiento" : "movimientos",
      cantidad: total,
      tono: "primario",
      icono: ListChecks,
      esTotal: true,
    },
    ...Object.entries(ESTADOS).map(([clave, e]) => ({
      clave,
      texto: cuenta[clave] === 1 ? e.uno : e.varios,
      cantidad: cuenta[clave] || 0,
      tono: e.tono === "info" ? "primario" : e.tono,
      icono: e.icono,
    })),
  ];
});
// El movimiento elegido en las tarjetas del resumen ("" = todo). Las tarjetas siguen contando todo el rango.
const tipo = ref("");
const filtrados = computed(() =>
  tipo.value ? items.value.filter((i) => i.accion === tipo.value) : items.value,
);
const visibles = computed(() =>
  filtrados.value.slice((pagina.value - 1) * POR_PAGINA, pagina.value * POR_PAGINA),
);
watch(tipo, () => (pagina.value = 1));
// Si al recargar ya no hay de lo elegido, se quita el filtro (su tarjeta queda apagada).
watch(items, (lista) => {
  if (tipo.value && !lista.some((i) => i.accion === tipo.value)) tipo.value = "";
});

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
  pagina.value = 1;
  if (desde.value && hasta.value && desde.value > hasta.value) {
    error.value = "La fecha «Desde» no puede ser posterior a «Hasta».";
    items.value = [];
    cargando.value = false;
    return;
  }
  cargando.value = true;
  try {
    const { data } = await tramiteService.obtenerHistorial(
      desde.value,
      hasta.value,
      usuarioId.value || null,
    );
    // El servidor agrupa por día RD (lo más reciente primero); aquí va en una sola tabla, con el
    // día en cada fila.
    if (esta === consulta)
      items.value = (data.dias ?? []).flatMap((dia) =>
        dia.movimientos.map((mov, i) => ({
          ...mov,
          dia: dia.fecha,
          clave: `${mov.numeroEnvio}-${mov.accion}-${mov.fecha}-${i}`,
        })),
      );
  } catch (e) {
    // El mensaje del servidor tal cual (p. ej. el límite de días del rango).
    if (esta === consulta) {
      error.value = e.userMessage || "No fue posible cargar el historial de Trámite y Archivo.";
      items.value = [];
    }
  } finally {
    if (esta === consulta) cargando.value = false;
  }
}

watch(usuarioId, (id) => router.replace({ query: id ? { usuario: id } : {} }));
watch([desde, hasta, usuarioId], cargar);
onMounted(() => {
  cargarUsuarios();
  cargar();
});
</script>

<template>
  <div>
    <PageHeader
      title="Historial de Trámite y Archivo"
      subtitle="Lo que la gente de Trámite y Archivo recogió en Transportación y entregó en Tecnología."
    >
      <router-link class="btn btn-secondary" to="/tramite">
        <Archive :size="15" /> Por recoger y en traslado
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
      <label class="campo persona">
        <span>Usuario</span>
        <select v-model="usuarioId" class="form-control">
          <option value="">Todos los usuarios</option>
          <option v-for="u in usuarios" :key="u.usuarioId" :value="u.usuarioId">
            {{ u.nombre }}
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
        text="Nadie de Trámite y Archivo recogió ni entregó en ese rango. Prueba con otras fechas u otro usuario."
      />
      <template v-else-if="items.length">
        <div class="table-responsive">
          <table class="data-table">
            <thead>
              <tr>
                <th>Fecha</th>
                <th>Envío</th>
                <th>Usuario</th>
                <th>Filial</th>
                <th>Equipos</th>
                <th>Movimiento</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="x in visibles" :key="x.clave">
                <td data-label="Fecha">
                  <span class="fecha">{{ partesDelDia(x.dia).fecha }}</span>
                  <small class="sub">{{ horaRD(x.fecha) }}</small>
                </td>
                <td data-label="Envío">
                  <span class="cell-strong">{{ x.numeroEnvio }}</span>
                </td>
                <td data-label="Usuario">{{ x.usuario }}</td>
                <td data-label="Filial">{{ x.filial }}</td>
                <td data-label="Equipos">{{ equipos(x.equipos) }}</td>
                <td data-label="Movimiento">
                  <span class="resultado" :class="estado(x.accion).tono">{{
                    estado(x.accion).texto
                  }}</span>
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
.campo.persona {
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
.resultado.info {
  background: #eef4f8;
  color: var(--primary);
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
  .campo.persona {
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
}
</style>
