<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { Plus, RefreshCw, Search } from "lucide-vue-next";
import BaseCard from "@/components/common/BaseCard.vue";
import PageHeader from "@/components/common/PageHeader.vue";
import Pagination from "@/components/common/Pagination.vue";
import FilialFormulario from "@/components/catalogos/FilialFormulario.vue";
import { catalogoService } from "@/services/catalogoService";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { TIPO_FILIAL, tipoCentro } from "@/utils/centros";

// En la base la tabla se llama Ubicaciones y aquí se les dice filiales: son lo mismo. La
// pantalla lista todos los centros, incluido Tecnología, que es el otro extremo de cada envío.
// Son pocos: se traen todos una vez y la búsqueda, los filtros y las páginas se resuelven aquí.
// Se deshabilitan, nunca se borran.
const ui = useUiStore();
const pageSize = 12; // Cabe completo en 3, 2 y 1 columnas.
const centros = ref([]);
const page = ref(1);
const busqueda = ref("");
const filtro = ref("todos");
const cargando = ref(true);
const formularioAbierto = ref(false);
const enEdicion = ref(null);

// Una filial sin id de AuthManager deja a sus usuarios sin acceso: se marca para corregirla.
const sinId = (c) => tipoCentro(c.tipo).valor === TIPO_FILIAL && !c.filialExternaId;

const CRITERIOS = {
  todos: () => true,
  activos: (c) => c.activo,
  inactivos: (c) => !c.activo,
  sinId,
};

const filtros = computed(() => {
  const lista = [
    { clave: "todos", texto: "Todos" },
    { clave: "activos", texto: "Activos" },
    { clave: "inactivos", texto: "Deshabilitados" },
    { clave: "sinId", texto: "Sin id de AuthManager", alerta: true },
  ].map((f) => ({ ...f, conteo: centros.value.filter(CRITERIOS[f.clave]).length }));
  // El aviso solo aparece si hay algo que corregir (o si es el filtro que se está mirando).
  return lista.filter((f) => !f.alerta || f.conteo > 0 || filtro.value === f.clave);
});

const visibles = computed(() => {
  const termino = busqueda.value.trim().toLowerCase();
  return centros.value
    .filter(CRITERIOS[filtro.value])
    .filter(
      (c) =>
        !termino ||
        c.nombre.toLowerCase().includes(termino) ||
        c.codigoCentro.toLowerCase().includes(termino) ||
        String(c.filialExternaId ?? "").includes(termino),
    );
});
const enPagina = computed(() =>
  visibles.value.slice((page.value - 1) * pageSize, page.value * pageSize),
);

// Cambiar de filtro o de búsqueda vuelve a la primera página.
watch([busqueda, filtro], () => (page.value = 1));
// Deshabilitar el último de la página con un filtro activo la deja vacía: se va a la última.
watch(visibles, (lista) => {
  const ultima = Math.max(1, Math.ceil(lista.length / pageSize));
  if (page.value > ultima) page.value = ultima;
});

async function cargar() {
  cargando.value = true;
  try {
    // soloActivos en false: deshabilitar un centro no puede hacerlo desaparecer de la pantalla
    // donde se vuelve a habilitar.
    centros.value = await catalogoService.allLocations({ soloActivos: false });
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los centros.", "error");
  } finally {
    cargando.value = false;
  }
}
onMounted(cargar);

function abrirFormulario(centro = null) {
  enEdicion.value = centro;
  formularioAbierto.value = true;
}
function cerrarFormulario() {
  formularioAbierto.value = false;
  enEdicion.value = null;
}
async function alGuardar(editado) {
  cerrarFormulario();
  ui.notify(editado ? "Centro actualizado." : "Centro creado.", "success");
  await cargar();
}

async function cambiarActivo(c) {
  const deshabilitando = c.activo;
  const confirmado = await confirmAction({
    title: `${deshabilitando ? "Deshabilitar" : "Habilitar"} ${escapeHtml(c.nombre)}`,
    html: deshabilitando
      ? "<p>Dejará de ofrecerse como origen o destino en envíos nuevos. Los envíos que ya lo usan no se tocan.</p>"
      : "<p>Volverá a estar disponible para envíos nuevos.</p>",
    confirmText: deshabilitando ? "Deshabilitar" : "Habilitar",
  });
  if (!confirmado) return;
  try {
    await catalogoService.toggleLocation(c.ubicacionId, !c.activo);
    ui.notify(deshabilitando ? "Centro deshabilitado." : "Centro habilitado.", "success");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el estado del centro.", "error");
  }
}
</script>

<template>
  <div>
    <PageHeader title="Filiales" subtitle="Centros del sistema: filiales y Tecnología"
      ><button class="btn btn-secondary" :disabled="cargando" @click="cargar()">
        <RefreshCw :size="16" /> Actualizar
      </button></PageHeader
    >
    <BaseCard title="Centros">
      <div class="barra">
        <label class="filter-search buscador">
          <Search :size="16" aria-hidden="true" />
          <span class="sr-only">Buscar centro</span>
          <input
            v-model="busqueda"
            type="search"
            placeholder="Buscar por nombre, código o id de AuthManager…"
          />
        </label>
        <button type="button" class="btn btn-primary" @click="abrirFormulario()">
          <Plus :size="16" /> Agregar centro
        </button>
      </div>
      <div class="chips" role="group" aria-label="Filtrar centros">
        <button
          v-for="f in filtros"
          :key="f.clave"
          type="button"
          class="chip"
          :class="{ activo: filtro === f.clave, alerta: f.alerta }"
          :aria-pressed="filtro === f.clave"
          @click="filtro = f.clave"
        >
          {{ f.texto }} <b>{{ f.conteo }}</b>
        </button>
      </div>

      <div v-if="cargando && !centros.length" class="loading-state">Cargando…</div>
      <div v-else-if="!visibles.length" class="empty-state">
        {{
          busqueda.trim() || filtro !== "todos"
            ? "No hay centros que coincidan con la búsqueda."
            : "Aún no hay centros registrados."
        }}
      </div>
      <div v-else class="tarjetas" :aria-busy="cargando">
        <article
          v-for="c in enPagina"
          :key="c.ubicacionId"
          class="tarjeta"
          :class="[`tono-${tipoCentro(c.tipo).tono}`, { inactivo: !c.activo }]"
        >
          <div class="cabeza">
            <span class="icono" aria-hidden="true">
              <component :is="tipoCentro(c.tipo).icono" :size="20" />
            </span>
            <div>
              <strong class="nombre">{{ c.nombre }}</strong>
              <span class="codigo">Código {{ c.codigoCentro }}</span>
            </div>
          </div>
          <div class="dato">
            <span>{{ tipoCentro(c.tipo).texto }}</span>
            <span v-if="c.filialExternaId">AuthManager {{ c.filialExternaId }}</span>
            <span v-else-if="sinId(c)" class="sin-id" title="Sus usuarios no pueden entrar">
              Sin id de AuthManager
            </span>
            <span v-if="!c.activo" class="status-badge tone-neutral">Deshabilitado</span>
          </div>
          <div class="acciones">
            <button type="button" class="btn btn-secondary" @click="abrirFormulario(c)">
              Editar
            </button>
            <button type="button" class="btn btn-secondary" @click="cambiarActivo(c)">
              {{ c.activo ? "Deshabilitar" : "Habilitar" }}
            </button>
          </div>
        </article>
      </div>
      <Pagination
        v-if="visibles.length > pageSize"
        :page="page"
        :total="visibles.length"
        :page-size="pageSize"
        @update:page="page = $event"
      />

      <FilialFormulario
        v-if="formularioAbierto"
        :centro="enEdicion"
        @guardado="alGuardar"
        @cerrar="cerrarFormulario"
      />
    </BaseCard>
  </div>
</template>

<style scoped>
.barra {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  margin-bottom: 10px;
}
.buscador {
  flex: 1;
  min-width: 180px;
  height: 36px;
  background: #fff;
}
.buscador input {
  height: 34px;
  outline: none;
  background: transparent;
  color: var(--ink);
}
.chips {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-bottom: 12px;
}
.chip {
  border: 1px solid var(--border);
  border-radius: 999px;
  padding: 3px 10px;
  background: #fff;
  color: var(--ink);
  font-size: 12px;
}
.chip b {
  font-weight: 700;
}
.chip:hover:not(.activo) {
  background: #eef2f4;
}
.chip.activo {
  background: var(--primary);
  border-color: var(--primary);
  color: #fff;
}
/* El aviso usa el mismo rojo que ya marcaba las filiales sin id. */
.chip.alerta:not(.activo) {
  border-color: #c7535b;
  color: #bf5057;
}
.chip:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}
.tarjetas {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
}
.tarjeta {
  display: grid;
  align-content: start;
  gap: 8px;
  padding: 12px;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  background: #fff;
}
/* Un color por tipo de centro, de la paleta institucional: azul pizarra del menú para filial,
   el primario (más oscuro) para Tecnología. Deshabilitado pasa a gris. */
.tarjeta {
  --tono: var(--nav);
  --tono-suave: #e6eef2;
  border-left: 4px solid var(--tono);
  background: linear-gradient(135deg, var(--tono-suave) 0, #fff 55%);
}
.tarjeta.tono-tecnologia {
  --tono: var(--primary-hover);
  --tono-suave: #dde6eb;
}
.tarjeta.inactivo {
  --tono: #58677d;
  --tono-suave: #edf1f5;
  opacity: 0.7;
}
.cabeza {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 0;
}
.cabeza > div {
  display: grid;
  min-width: 0;
  overflow-wrap: anywhere;
}
.icono {
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 40px;
  height: 40px;
  border-radius: 50%;
  background: var(--tono);
  color: #fff;
  box-shadow: 0 0 0 4px var(--tono-suave);
}
.nombre {
  font-size: 16px;
  color: var(--ink);
}
.codigo {
  color: var(--muted);
  font-size: 13px;
  letter-spacing: 0.02em;
}
.dato {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px 12px;
  padding-top: 7px;
  border-top: 1px solid color-mix(in srgb, var(--tono) 18%, #fff);
  color: var(--ink);
  font-size: 12px;
}
.sin-id {
  color: #bf5057;
  font-weight: 700;
}
.status-badge {
  white-space: normal;
}
.acciones {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}
.acciones .btn {
  min-height: 30px;
  padding: 0 10px;
  font-size: 12px;
}
.pagination {
  margin-top: 12px;
}
@media (max-width: 1023px) {
  .tarjetas {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
@media (max-width: 599px) {
  .tarjetas {
    grid-template-columns: minmax(0, 1fr);
  }
}
</style>
