<script setup>
import { onMounted } from "vue";
import { useRouter } from "vue-router";
import { useAuthStore } from "@/stores/authStore";
defineOptions({ name: "CallbackPage" });
const router = useRouter();
const authStore = useAuthStore();
onMounted(async () => {
  try {
    const callbackUser = await authStore.handleRedirectCallback();
    const state = callbackUser?.state;
    await router.replace(state?.returnUrl || "/");
  } catch {
    // La marca evita que el guard reenvíe a AuthManager: si el retorno falla siempre, sería un
    // bucle de redirecciones. Aquí el usuario ve la pantalla y reintenta con el botón.
    await router.replace({ path: "/login", query: { error: "callback" } });
  }
});
</script>
<template><div class="page-loading">Validando sesión…</div></template>
