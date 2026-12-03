<script setup>
import { onMounted, reactive, ref, watch } from "vue";
import { Plus, RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import ChoferesInternos from "@/components/transportes/ChoferesInternos.vue";
import { catalogoService } from "@/services/catalogoService";
import { aPagina, filas } from "@/services/paginacion";
import Pagination from "@/components/common/Pagination.vue";
import { useUiStore } from "@/stores/uiStore";
import { isInternalTransport } from "@/utils/transport";
import { confirmAction } from "@/utils/confirm";

const ui = useUiStore();
const loading = ref(true);
const savingType = ref(false);
const types = ref([]);
const pageSize = 10;
const typePage = ref(1);
const typeTotal = ref(0);
const typeForm = reactive({ codigo: "", nombre: "", estrategia: 1 });
const choferes = ref(null);
async function load() {
  loading.value = true;
  try {
    const t = await catalogoService.transportTypes({
      soloActivos: false,
      page: typePage.value,
      pageSize,
    });
    types.value = filas(t);
    typeTotal.value = aPagina(t).totalItems;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los catálogos.", "error");
  } finally {
    loading.value = false;
  }
}
function refresh() {
  load();
  choferes.value?.cargar();
}
async function createType() {
  if (!typeForm.codigo.trim() || !typeForm.nombre.trim())
    return ui.notify("Completa el código y nombre del tipo.", "warning");
  if (
    !(await confirmAction({
      title: "Crear tipo de transporte",
      text: `¿Deseas crear el tipo ${typeForm.nombre}?`,
      confirmText: "Crear tipo",
    }))
  )
    return;
  savingType.value = true;
  try {
    await catalogoService.createTransportType({
      ...typeForm,
      codigo: typeForm.codigo.trim().toUpperCase(),
      nombre: typeForm.nombre.trim(),
      estrategia: Number(typeForm.estrategia),
    });
    Object.assign(typeForm, { codigo: "", nombre: "", estrategia: 1 });
    await load();
    ui.notify("Tipo de transporte creado.");
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible crear el tipo.", "error");
  } finally {
    savingType.value = false;
  }
}
async function toggleType(x) {
  if (
    !(await confirmAction({
      title: `${x.activo ? "Deshabilitar" : "Habilitar"} tipo`,
      text: `¿Deseas cambiar el estado de ${x.nombre}?`,
      confirmText: x.activo ? "Deshabilitar" : "Habilitar",
    }))
  )
    return;
  try {
    await catalogoService.toggleTransportType(x.tipoTransporteId, !x.activo);
    await load();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el estado.", "error");
  }
}
onMounted(load);
watch(typePage, load);
</script>
<template>
  <div>
    <PageHeader
      title="Transportes y choferes"
      subtitle="Catálogos operativos con conservación del historial"
      ><button class="btn btn-secondary" @click="refresh">
        <RefreshCw :size="16" /> Actualizar
      </button></PageHeader
    >
    <BaseCard title="Tipos de transporte"
      ><div v-if="loading && !types.length" class="loading-state">Cargando…</div>
      <template v-else
        ><form class="form-grid" @submit.prevent="createType">
          <label
            >Código *<input v-model="typeForm.codigo" class="form-control" maxlength="30" /></label
          ><label
            >Nombre *<input v-model="typeForm.nombre" class="form-control" maxlength="100" /></label
          ><label
            >Estrategia *<select v-model="typeForm.estrategia" class="form-control">
              <option :value="1">Transportación institucional</option>
              <option :value="2">Entrega directa a Tecnología</option>
            </select></label
          ><button class="btn btn-primary" :disabled="savingType">
            <Plus :size="16" /> Agregar tipo
          </button>
        </form>
        <div class="catalog-list">
          <article v-for="item in types" :key="item.tipoTransporteId">
            <span
              ><strong>{{ item.nombre }}</strong
              ><small
                >{{ item.codigo }} ·
                {{
                  isInternalTransport(item.estrategia) ? "Institucional" : "Directo a Tecnología"
                }}</small
              ></span
            ><!-- El privado es de Configuración: solo el perfil Global lo activa o desactiva. -->
            <small v-if="item.codigo === 'PRIVADO'" class="nota-configuracion"
              >{{ item.activo ? "Activo" : "Inactivo" }} · Se configura en Configuración</small
            ><button v-else class="btn btn-secondary" @click="toggleType(item)">
              {{ item.activo ? "Deshabilitar" : "Habilitar" }}
            </button>
          </article>
        </div>
        <Pagination
          :page="typePage"
          :total="typeTotal"
          :page-size="pageSize"
          @update:page="typePage = $event" /></template
    ></BaseCard>
    <!-- Los choferes van debajo, a todo el ancho: sus tarjetas necesitan hasta tres columnas. -->
    <ChoferesInternos ref="choferes" class="choferes" />
  </div>
</template>
<style scoped>
.nota-configuracion {
  color: var(--muted);
  font-size: 13px;
  white-space: nowrap;
}
.form-grid {
  display: grid;
  gap: 1rem;
  margin-bottom: 1.25rem;
}
.form-grid label {
  display: grid;
  gap: 0.35rem;
}
.form-grid .btn {
  justify-self: start;
}
/* A todo el ancho, el formulario de tipos va en una sola fila. */
@media (min-width: 1024px) {
  .form-grid {
    grid-template-columns: repeat(3, minmax(0, 1fr)) auto;
    align-items: end;
  }
}
.catalog-list {
  display: grid;
  gap: 0.65rem;
}
.catalog-list article {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 1rem;
  padding: 0.8rem;
  border: 1px solid var(--border-color, #dfe5ec);
  border-radius: 0.65rem;
}
.catalog-list span {
  display: grid;
  gap: 0.2rem;
  min-width: 0;
  overflow-wrap: anywhere;
}
.catalog-list small {
  color: var(--text-muted, #64748b);
}
.choferes {
  margin-top: 12px;
}
/* Teléfono: el botón de cada tipo baja debajo del nombre. */
@media (max-width: 480px) {
  .catalog-list article {
    flex-wrap: wrap;
  }
  .nota-configuracion {
    white-space: normal;
  }
}
</style>
