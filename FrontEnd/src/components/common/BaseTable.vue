<script setup>
import { ArrowDownUp, CheckCircle2, Eye, Pencil } from "lucide-vue-next";
import StatusBadge from "./StatusBadge.vue";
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
              ><span
                v-if="row.sinEquiposParaRecoger"
                class="sin-equipos"
                title="Trámite y Archivo no encontró ninguno de sus equipos en Transportación"
                >Sin equipos para recoger</span
              ></template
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
  color: #b25e09;
  font-size: 12px;
  font-weight: 600;
  white-space: nowrap;
}
/* Trámite lo reportó con todos sus equipos "Falta": la misma etiqueta que en su pantalla. */
.sin-equipos {
  display: inline-block;
  margin-left: 6px;
  padding: 2px 8px;
  border: 1px solid var(--border);
  border-radius: 6px;
  background: #f7f9fa;
  color: var(--muted);
  font-size: 12px;
  font-weight: 600;
  white-space: nowrap;
}
/* Teléfono (la tabla se vuelve tarjetas en main.css): un valor largo (serial, nombre) se parte
   en vez de empujar la tarjeta, y el estado con su etiqueta extra baja a otra línea alineado a
   la derecha. */
@media (max-width: 720px) {
  .data-table td > span:not(.status-badge, .devuelto-chofer, .sin-equipos) {
    min-width: 0;
    overflow-wrap: anywhere;
  }
  .data-table td:has(.devuelto-chofer, .sin-equipos) {
    flex-wrap: wrap;
    justify-content: flex-end;
    gap: 4px 0;
  }
  .data-table td:has(.devuelto-chofer, .sin-equipos)::before {
    margin-right: auto;
  }
}
</style>
