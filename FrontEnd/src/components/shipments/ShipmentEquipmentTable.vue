<script setup>
import { Pencil, Trash2 } from "lucide-vue-next";
defineProps({ equipments: { type: Array, default: () => [] } });
const emit = defineEmits(["remove", "edit"]);
</script>
<template>
  <div v-if="equipments.length" class="table-responsive equipment-preview">
    <table class="data-table shipment-equipment-table">
      <thead>
        <tr>
          <th>Tipo</th>
          <th>Marca</th>
          <th>Modelo</th>
          <th>Serial</th>
          <th>Código activo</th>
          <th>Ticket</th>
          <th>Acciones</th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="equipment in equipments" :key="equipment.id">
          <td data-label="Tipo">{{ equipment.typeName }}</td>
          <td data-label="Marca">{{ equipment.brand }}</td>
          <td data-label="Modelo">{{ equipment.model }}</td>
          <td data-label="Serial">{{ equipment.serial }}</td>
          <td data-label="Código activo">{{ equipment.assetCode || "—" }}</td>
          <td data-label="Ticket">{{ equipment.ticket }}</td>
          <td data-label="Acciones">
            <button
              class="table-action"
              type="button"
              title="Editar equipo"
              @click="emit('edit', equipment)"
            >
              <Pencil :size="14" /></button
            ><button
              class="table-action"
              type="button"
              title="Eliminar equipo"
              @click="emit('remove', equipment.id)"
            >
              <Trash2 :size="14" />
            </button>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
  <div v-else class="equipment-empty">
    Aún no agregas equipos. Completa los datos y pulsa “Agregar”.
  </div>
</template>

<style scoped>
@media (max-width: 720px) {
  /* En móvil la tabla pasa a tarjetas (main.css); el min-width de 720px de shipment-create.css
     dejaba esas tarjetas más anchas que la pantalla. */
  .shipment-equipment-table {
    min-width: 0;
  }
  .shipment-equipment-table td {
    padding: 5px 0;
    overflow-wrap: anywhere;
  }
  /* Los dos botones van juntos a la derecha, no repartidos por la fila. */
  .shipment-equipment-table td:last-child::before {
    margin-right: auto;
  }
}
</style>
