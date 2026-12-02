import { ref, watch } from "vue";
import { defineStore } from "pinia";
import Swal from "sweetalert2";

/** Cuántos toasts caben a la vez: el que sobra es el más viejo que se cierra solo. */
const MAXIMO_TOASTS = 3;
/** Lo que dura un toast que no dice otra cosa (la barra de abajo se vacía en ese tiempo). */
const DURACION_TOAST = 4500;

export const useUiStore = defineStore("ui", () => {
  const collapsed = ref(localStorage.getItem("sidebar_collapsed") === "true");
  const mobileOpen = ref(false);
  const toasts = ref([]);
  watch(collapsed, (value) => localStorage.setItem("sidebar_collapsed", String(value)));
  function toggleSidebar() {
    collapsed.value = !collapsed.value;
  }
  /**
   * Avisa al usuario. Error y advertencia van en ventana (piden leerse); el resto, en toast arriba
   * a la derecha, que se cierra solo (ToastItem lleva el tiempo y lo pausa al pasar el mouse).
   *
   * @param {string} message
   * @param {"success"|"info"|"warning"|"error"|"aviso"|"urgente"} [type] "aviso" y "urgente" son
   *   las notificaciones que llegan (campana).
   * @param {{ titulo?: string, accion?: { texto: string, alHacer: () => void },
   *   persistente?: boolean, duracion?: number }} [opciones] `persistente`: no se cierra solo.
   */
  function notify(message, type = "success", opciones = {}) {
    if (type === "warning" || type === "error") {
      Swal.fire({
        icon: type === "warning" ? "warning" : "error",
        title: type === "warning" ? "Advertencia" : "No se pudo completar",
        text: message,
        confirmButtonText: "Entendido",
        confirmButtonColor: "#3d5f70",
      });
      return;
    }
    const id = Date.now() + Math.random();
    // El más nuevo arriba, como cae una notificación.
    toasts.value.unshift({
      id,
      message,
      type,
      titulo: opciones.titulo ?? "",
      accion: opciones.accion ?? null,
      persistente: Boolean(opciones.persistente),
      duracion: opciones.duracion ?? DURACION_TOAST,
    });
    recortar();
  }
  /** Si hay más de la cuenta, sale el más viejo que se cierra solo (un urgente se queda). */
  function recortar() {
    while (toasts.value.length > MAXIMO_TOASTS) {
      const lista = toasts.value;
      let indice = lista.findLastIndex((toast) => !toast.persistente);
      if (indice < 0) indice = lista.length - 1;
      lista.splice(indice, 1);
    }
  }
  function removeToast(id) {
    toasts.value = toasts.value.filter((toast) => toast.id !== id);
  }
  return { collapsed, mobileOpen, toasts, toggleSidebar, notify, showToast: notify, removeToast };
});
