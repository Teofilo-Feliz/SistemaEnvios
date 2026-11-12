<script setup>
import { computed, ref } from "vue";
import { useRoute } from "vue-router";
import { Headset, RefreshCw, ServerCrash } from "lucide-vue-next";
import { rutaDeVueltaSegura } from "@/services/authService";
import logo from "@/assets/img/logitrack.webp";
import "@/assets/styles/login.css";

// A esta pantalla se llega cuando AuthManager no responde (caído, 502 de su proxy, sin red).
// Sin ella, el error de la redirección al login dejaba el navegador en blanco y parecía que la
// aplicación estaba rota. El inicio de sesión depende de AuthManager: aquí no hay nada que el
// usuario pueda arreglar, así que se le dice a quién acudir y se le deja reintentar.
const route = useRoute();
const reintentando = ref(false);
const volver = computed(() => rutaDeVueltaSegura(route.query.volver));
// La hora ayuda a Tecnología a ubicar la caída en sus registros.
const hora = new Date().toLocaleString("es-DO", { dateStyle: "short", timeStyle: "short" });

function reintentar() {
  reintentando.value = true;
  // Recarga completa: vuelve a pasar por el guard, que intenta otra vez llegar a AuthManager.
  window.location.assign(volver.value);
}
</script>

<template>
  <main class="login-page">
    <div class="login-backdrop" aria-hidden="true"></div>
    <section class="login-card aviso-card" role="alert" aria-labelledby="aviso-titulo">
      <div class="aviso-marca">
        <img :src="logo" alt="LogiTrack" />
      </div>

      <div class="aviso-icono" aria-hidden="true">
        <ServerCrash :size="30" />
      </div>

      <h1 id="aviso-titulo" class="aviso-titulo">No pudimos iniciar sesión</h1>
      <p class="aviso-texto">
        El servicio de inicio de sesión de la institución no está respondiendo en este momento.
      </p>

      <div class="aviso-contacto">
        <Headset :size="18" aria-hidden="true" />
        <span><strong>Comuníquese con Tecnología</strong> para informar la situación.</span>
      </div>

      <button class="login-submit aviso-boton" type="button" :disabled="reintentando" @click="reintentar">
        <RefreshCw :size="16" :class="{ girando: reintentando }" />
        {{ reintentando ? "Reintentando…" : "Reintentar" }}
      </button>

      <p class="login-footer">Cuando el servicio se restablezca podrá entrar normalmente · {{ hora }}</p>
    </section>
  </main>
</template>

<style scoped>
.aviso-card {
  width: min(430px, calc(100% - 32px));
  padding: 30px 32px 22px;
  text-align: center;
}
.aviso-marca {
  display: grid;
  place-items: center;
  width: 72px;
  height: 52px;
  margin: 0 auto;
  padding: 5px;
  border-radius: 10px;
  background: #fff;
  box-shadow: 0 2px 10px rgba(13, 23, 40, 0.18);
}
.aviso-marca img {
  width: 100%;
  height: 100%;
  object-fit: contain;
}
.aviso-icono {
  display: grid;
  place-items: center;
  width: 64px;
  height: 64px;
  margin: 22px auto 14px;
  border: 1px solid rgba(245, 138, 19, 0.45);
  border-radius: 50%;
  background: rgba(245, 138, 19, 0.16);
  color: #f58a13;
}
.aviso-titulo {
  margin: 0;
  font-size: 23px;
  line-height: 1.25;
  font-weight: 750;
  letter-spacing: -0.3px;
}
.aviso-texto {
  margin: 10px 0 18px;
  color: rgba(255, 255, 255, 0.84);
  font-size: 14px;
  line-height: 1.55;
}
.aviso-contacto {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 9px;
  padding: 11px 14px;
  border: 1px solid rgba(255, 255, 255, 0.22);
  border-radius: 10px;
  background: rgba(255, 255, 255, 0.1);
  color: rgba(255, 255, 255, 0.92);
  font-size: 13.5px;
  text-align: center;
}
.aviso-contacto svg {
  flex: none;
  color: #f58a13;
}
.aviso-boton {
  width: 100%;
  margin-top: 18px;
}
.girando {
  animation: login-spin 0.8s linear infinite;
}
@media (max-width: 600px) {
  .aviso-card {
    padding: 26px 22px 20px;
  }
}
</style>
