<script setup>
import { ArrowDownUp, CheckCircle2, Eye, Pencil } from "lucide-vue-next";
import StatusBadge from "./StatusBadge.vue";
import EtiquetaSemaforo from "./EtiquetaSemaforo.vue";
import EmptyState from "./EmptyState.vue";
import LoadingSpinner from "./LoadingSpinner.vue";
defineProps({
  columns: Array,
  rows: Array,
  loading: Boolean,
  rowKey: { type: String, default: "id" },
  editable: Boolean,
});
defineEmits(["view", "edit", "sort", "confirm"]);
</script>
<template>
  <div class="table-responsive">
    <LoadingSpinner v-if="loading" /><EmptyState v-else-if="!rows.length" />
    <table v-else class="data-table">
      <thead>
        <tr>
          <th v-for="column in columns" :key="column.key">
            <button v-if="column.sortable" @click="$emit('sort', column.key)">
              {{ column.label }} <ArrowDownUp :size="13" /></button
            ><span v-else>{{ column.label }}</span>
          </th>
          <th class="actions-cell">Acciones</th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="row in rows" :key="row[rowKey]">
          <td v-for="column in columns" :key="column.key" :data-label="column.label">
            <template v-if="column.key === 'status'"
              ><StatusBadge :status="row[column.key]" /><span
                v-if="row.devueltoPorChofer"
                class="devuelto-chofer"
                title="El chofer rechazó la entrega y el envío volvió a quien lo entregó"
                >Devuelto por chofer</span
              ><span v-if="row.notaEstado" class="nota-estado">{{ row.notaEstado }}</span
              ><EtiquetaSemaforo
                v-if="row.semaforo"
                :semaforo="row.semaforo"
                :horas="row.horasEnEtapa" /></template
            ><span v-else :class="{ 'cell-strong': column.key === 'number' }">{{
              row[column.key] ?? "—"
            }}</span>
          </td>
          <td class="actions-cell" data-label="Acciones">
            <button
              v-if="row.canConfirm"
              class="table-action table-action-confirm"
              :title="row.confirmTitle || 'Confirmar envío'"
              @click="$emit('confirm', row)"
            >
              <CheckCircle2 :size="16" /></button
            ><button class="table-action" title="Ver detalle" @click="$emit('view', row)">
              <Eye :size="16" /></button
            ><button
              v-if="editable && row.canEdit !== false"
              class="table-action"
              title="Editar"
              @click="$emit('edit', row)"
            >
              <Pencil :size="16" />
            </button>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
</template>

<style scoped>
/* El chofer rechazó la entrega: se distingue de un envío recién creado en el mismo estado. */
.devuelto-chofer {
  display: inline-block;
  margin-left: 6px;
  padding: 2px 8px;
  border-radius: 999px;
  background: #fff1e0;
  color: #a75808;
  font-size: 12px;
  font-weight: 600;
  white-space: nowrap;
}
/* Una nota corta junto al estado (p. ej. "Lo está recibiendo {nombre}"), con los tonos de los
   avisos informativos que ya usa la aplicación. */
.nota-estado {
  display: inline-block;
  margin-left: 6px;
  padding: 2px 8px;
  border: 1px solid #c7d9e5;
  border-radius: 999px;
  background: #eef4f8;
  color: var(--ink);
  font-size: 12px;
  font-weight: 600;
  max-width: 100%;
  overflow-wrap: anywhere;
}
/* Tiempo en la etapa (Configuración > Tiempos por etapa): solo en las filas que traen semaforo. */
.etiqueta-semaforo {
  margin-left: 6px;
}
/* Teléfono (la tabla se vuelve tarjetas en main.css): un valor largo (serial, nombre) se parte
   en vez de empujar la tarjeta, y el estado con su etiqueta extra baja a otra línea alineado a
   la derecha. */
@media (max-width: 720px) {
  .data-table td > span:not(.status-badge, .devuelto-chofer, .nota-estado, .etiqueta-semaforo) {
    min-width: 0;
    overflow-wrap: anywhere;
  }
  .data-table td:has(.devuelto-chofer),
  .data-table td:has(.nota-estado),
  .data-table td:has(.etiqueta-semaforo) {
    flex-wrap: wrap;
    justify-content: flex-end;
    gap: 4px 0;
  }
  .data-table td:has(.devuelto-chofer)::before,
  .data-table td:has(.nota-estado)::before,
  .data-table td:has(.etiqueta-semaforo)::before {
    margin-right: auto;
  }
}
</style>
