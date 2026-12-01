<script setup>
import { onMounted, reactive, ref, watch } from "vue";
import { Plus, RefreshCw } from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import BaseCard from "@/components/common/BaseCard.vue";
import { catalogoService } from "@/services/catalogoService";
import { aPagina, filas } from "@/services/paginacion";
import Pagination from "@/components/common/Pagination.vue";
import { useUiStore } from "@/stores/uiStore";
import { isInternalTransport } from "@/utils/transport";
import { avisar, confirmAction, escapeHtml } from "@/utils/confirm";
import Swal from "sweetalert2";

const ui = useUiStore();
const loading = ref(true);
const savingType = ref(false);
const savingDriver = ref(false);
const types = ref([]);
const drivers = ref([]);
const pageSize = 10;
const typePage = ref(1);
const typeTotal = ref(0);
const driverPage = ref(1);
const driverTotal = ref(0);
const typeForm = reactive({ codigo: "", nombre: "", estrategia: 1 });
const driverForm = reactive({ nombreCompleto: "", numeroEmpleado: "" });
async function load() {
  loading.value = true;
  try {
    const [t, d] = await Promise.all([
      catalogoService.transportTypes({ soloActivos: false, page: typePage.value, pageSize }),
      catalogoService.internalDrivers({ soloActivos: false, page: driverPage.value, pageSize }),
    ]);
    types.value = filas(t);
    typeTotal.value = aPagina(t).totalItems;
    drivers.value = filas(d);
    driverTotal.value = aPagina(d).totalItems;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar los catálogos.", "error");
  } finally {
    loading.value = false;
  }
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
async function createDriver() {
  if (!driverForm.nombreCompleto.trim() || !driverForm.numeroEmpleado.trim())
    return ui.notify("Completa el nombre y el código de empleado.", "warning");
  if (
    !(await confirmAction({
      title: "Crear chofer interno",
      text: `¿Deseas registrar a ${driverForm.nombreCompleto}?`,
      confirmText: "Crear chofer",
    }))
  )
    return;
  savingDriver.value = true;
  try {
    await catalogoService.createInternalDriver({
      nombreCompleto: driverForm.nombreCompleto.trim(),
      numeroEmpleado: driverForm.numeroEmpleado.trim(),
    });
    Object.assign(driverForm, { nombreCompleto: "", numeroEmpleado: "" });
    await load();
    ui.notify("Chofer interno creado.");
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible crear el chofer.", "error");
  } finally {
    savingDriver.value = false;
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
async function toggleDriver(x) {
  if (
    !(await confirmAction({
      title: `${x.activo ? "Deshabilitar" : "Habilitar"} chofer`,
      text: `¿Deseas cambiar el estado de ${x.nombreCompleto}?`,
      confirmText: x.activo ? "Deshabilitar" : "Habilitar",
    }))
  )
    return;
  try {
    await catalogoService.toggleInternalDriver(x.choferInternoId, !x.activo);
    await load();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el estado.", "error");
  }
}
// Solo se vincula a quien ya entró con el rol de chofer: se elige de una lista, nadie copia
// identificadores a mano. Sin usuario, el chofer no puede confirmar entregas desde su flota.
async function linkUser(x) {
  let disponibles = [];
  try {
    ({ data: disponibles } = await catalogoService.availableDriverUsers());
  } catch (e) {
    return ui.notify(e.userMessage || "No fue posible cargar los usuarios.", "error");
  }
  const opciones = Object.fromEntries(
    // SweetAlert pinta las opciones como HTML, y estos nombres llegan del token de AuthManager.
    disponibles.map((u) => [
      u.usuarioId,
      u.correo
        ? `${escapeHtml(u.nombreCompleto)} (${escapeHtml(u.correo)})`
        : escapeHtml(u.nombreCompleto),
    ]),
  );
  if (x.usuarioId) opciones[SIN_USUARIO] = "— Desvincular usuario —";
  if (!Object.keys(opciones).length)
    return avisar({
      title: "No hay usuarios para vincular",
      text: "El chofer debe entrar una vez a LogiTrack con su usuario y el rol de chofer. Después aparecerá aquí.",
    });
  const { isConfirmed, value } = await Swal.fire({
    titleText: `Usuario de ${x.nombreCompleto}`,
    input: "select",
    inputOptions: opciones,
    inputPlaceholder: "Selecciona el usuario",
    showCancelButton: true,
    confirmButtonText: "Guardar",
    cancelButtonText: "Cancelar",
    confirmButtonColor: "#3d5f70",
    inputValidator: (v) => (v ? undefined : "Selecciona una opción."),
  });
  if (!isConfirmed) return;
  try {
    await catalogoService.linkDriverUser(x.choferInternoId, value === SIN_USUARIO ? null : value);
    ui.notify(value === SIN_USUARIO ? "Usuario desvinculado." : "Usuario vinculado.");
    await load();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible vincular el usuario.", "error");
  }
}
const SIN_USUARIO = "sin-usuario";
onMounted(load);
watch([typePage, driverPage], load);
</script>
<template>
  <div>
    <PageHeader
      title="Transportes y choferes"
      subtitle="Catálogos operativos con conservación del historial"
      ><button class="btn btn-secondary" @click="load">
        <RefreshCw :size="16" /> Actualizar
      </button></PageHeader
    >
    <div v-if="loading" class="loading-state">Cargando…</div>
    <div v-else class="detail-grid">
      <BaseCard title="Tipos de transporte"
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
          @update:page="typePage = $event" /></BaseCard
      ><BaseCard title="Choferes internos"
        ><form class="form-grid" @submit.prevent="createDriver">
          <label
            >Nombre completo *<input
              v-model="driverForm.nombreCompleto"
              class="form-control"
              maxlength="150" /></label
          ><label
            >Código de empleado *<input
              v-model="driverForm.numeroEmpleado"
              class="form-control"
              maxlength="30" /></label
          ><button class="btn btn-primary" :disabled="savingDriver">
            <Plus :size="16" /> Agregar chofer
          </button>
        </form>
        <div class="catalog-list">
          <article v-for="item in drivers" :key="item.choferInternoId">
            <span
              ><strong>{{ item.nombreCompleto }}</strong
              ><small>{{ item.numeroEmpleado }} · {{ item.activo ? "Activo" : "Inactivo" }}</small
              ><small>{{
                item.usuarioId
                  ? `Usuario: ${item.nombreUsuario || item.usuarioId}`
                  : "Sin usuario: no puede confirmar desde su flota"
              }}</small></span
            ><span class="driver-actions"
              ><button class="btn btn-secondary" @click="linkUser(item)">
                {{ item.usuarioId ? "Cambiar usuario" : "Vincular usuario" }}</button
              ><button class="btn btn-secondary" @click="toggleDriver(item)">
                {{ item.activo ? "Deshabilitar" : "Habilitar" }}
              </button></span
            >
          </article>
        </div>
        <Pagination
          :page="driverPage"
          :total="driverTotal"
          :page-size="pageSize"
          @update:page="driverPage = $event"
      /></BaseCard>
    </div>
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
.catalog-list .driver-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  justify-content: flex-end;
}
/* Por debajo de 1024 px las dos tarjetas no caben lado a lado (la de choferes quedaba en una
   columna de ~200 px y su paginación y botones desbordaban): una debajo de la otra. */
@media (max-width: 1023px) {
  .detail-grid {
    grid-template-columns: minmax(0, 1fr);
  }
}
/* Teléfono: los botones de cada elemento bajan debajo del nombre. */
@media (max-width: 480px) {
  .catalog-list article {
    flex-wrap: wrap;
  }
  .catalog-list .driver-actions {
    justify-content: flex-start;
  }
  .nota-configuracion {
    white-space: normal;
  }
}
</style>
