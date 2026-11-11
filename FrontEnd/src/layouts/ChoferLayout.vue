<script setup>
import { LogOut } from "lucide-vue-next";
import logoIcono from "@/assets/img/rehabilitacion-icono.webp";
import logoTexto from "@/assets/img/rehabilitacion-texto-blanco.png";
import { useAuthStore } from "@/stores/authStore";
import ToastContainer from "@/components/common/ToastContainer.vue";

// Pantalla para la flota del chofer: una columna, botones grandes y sin menú lateral. Todo lo
// que necesita cabe en "Mis envíos" y en la entrega que abre con el QR.
const auth = useAuthStore();
</script>

<template>
  <div class="chofer-layout">
    <header class="chofer-header">
      <router-link to="/chofer" class="chofer-marca" aria-label="Rehabilitación, ir a mis envíos">
        <span class="chofer-marca-icono"><img :src="logoIcono" alt="" /></span>
        <img class="chofer-marca-texto" :src="logoTexto" alt="" />
      </router-link>
      <span class="chofer-nombre">{{ auth.displayName }}</span>
      <button type="button" class="chofer-salir" @click="auth.logout">
        <LogOut :size="18" /><span class="sr-only">Cerrar sesión</span>
      </button>
    </header>
    <main class="chofer-main"><router-view /></main>
    <ToastContainer />
  </div>
</template>

<style>
.chofer-layout {
  min-height: 100vh;
  background: #f7f9fa;
  font-size: 15px;
}
.chofer-header {
  position: sticky;
  top: 0;
  z-index: 10;
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 12px 16px;
  background: var(--topbar);
  color: #fff;
}
.chofer-marca {
  display: inline-flex;
  align-items: center;
  gap: 9px;
  flex: none;
  min-height: 44px;
}
.chofer-marca-icono {
  display: grid;
  place-items: center;
  padding: 2px;
  border-radius: 6px;
  background: #fff;
}
.chofer-marca-icono img {
  display: block;
  width: 40px;
  height: 30px;
  object-fit: contain;
}
.chofer-marca-texto {
  display: block;
  height: 19px;
  width: auto;
  max-width: 130px;
  object-fit: contain;
}
/* En teléfonos muy angostos queda solo el ícono para no cortar el nombre del chofer. */
@media (max-width: 340px) {
  .chofer-marca-texto {
    display: none;
  }
}
.chofer-nombre {
  flex: 1;
  text-align: right;
  font-size: 14px;
  opacity: 0.9;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.chofer-salir {
  border: 0;
  background: transparent;
  color: #fff;
  min-width: 44px;
  min-height: 44px;
}
.chofer-main {
  max-width: 560px;
  margin: 0 auto;
  padding: 16px 12px 40px;
}
/* Piezas compartidas por las pantallas del chofer. */
.chofer-card {
  background: #fff;
  border: 1px solid var(--border);
  border-radius: 10px;
  padding: 14px;
  margin-bottom: 12px;
  box-shadow: var(--shadow);
}
.chofer-card h2 {
  margin: 0 0 10px;
  font-size: 15px;
}
.chofer-boton {
  display: flex;
  width: 100%;
  min-height: 52px;
  align-items: center;
  justify-content: center;
  gap: 8px;
  border: 0;
  border-radius: 10px;
  background: var(--primary);
  color: #fff;
  font-size: 16px;
  font-weight: 600;
}
.chofer-boton:disabled {
  opacity: 0.45;
  cursor: not-allowed;
}
.chofer-boton.secundario {
  background: #fff;
  color: var(--primary);
  border: 1px solid var(--primary);
}
.chofer-boton.peligro {
  background: #fff;
  color: #b42318;
  border: 1px solid #b42318;
}
.chofer-aviso {
  border-radius: 10px;
  padding: 12px 14px;
  margin-bottom: 12px;
  background: #fff4e5;
  border: 1px solid #f5c26b;
  color: #7a4b00;
}
.chofer-aviso.info {
  background: #eef4f8;
  border-color: #c7d9e5;
  color: var(--ink);
}
.chofer-fila {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 10px 0;
  border-top: 1px solid var(--border);
}
.chofer-fila:first-of-type {
  border-top: 0;
}
.chofer-fila .detalle {
  flex: 1;
  min-width: 0;
}
.chofer-fila small {
  display: block;
  color: var(--muted);
}
.chofer-vacio {
  color: var(--muted);
  text-align: center;
  padding: 18px 0;
}
</style>
