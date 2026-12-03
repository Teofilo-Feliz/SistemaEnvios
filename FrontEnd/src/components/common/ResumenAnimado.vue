<script setup>
import { onBeforeUnmount, ref, watch } from "vue";

/**
 * El resumen de una pantalla en tarjetas: ícono, cifra grande y qué cuenta. Las cifras suben
 * desde la anterior al cargar o filtrar (una sola animación corta; sin ella si el sistema pide
 * menos movimiento). Con `total`, cada tarjeta muestra qué parte del total es.
 *
 * Con `seleccionable`, cada tarjeta es un botón que filtra la pantalla: v-model:seleccionado
 * lleva la clave elegida ("" = todo). Tocar la elegida otra vez, o el total, quita el filtro.
 *
 * items: [{ clave, texto, cantidad, tono: "primario" | "ok" | "error" | "aviso" | "neutro",
 *           icono (componente de lucide), esTotal?, inerte?, ayuda? }]
 * `inerte`: esa tarjeta no filtra (solo informa); `ayuda` es su texto al pasar el mouse.
 */
const props = defineProps({
  items: { type: Array, default: () => [] },
  total: { type: Number, default: 0 },
  etiqueta: { type: String, default: "Resumen" },
  seleccionable: { type: Boolean, default: false },
});
const seleccionado = defineModel("seleccionado", { type: String, default: "" });

const activa = (item) => (item.esTotal ? !seleccionado.value : seleccionado.value === item.clave);
function elegir(item) {
  if (!esBoton(item)) return;
  seleccionado.value = item.esTotal || seleccionado.value === item.clave ? "" : item.clave;
}
const esBoton = (item) => props.seleccionable && !item.inerte;
function titulo(item) {
  if (item.ayuda) return item.ayuda;
  if (!esBoton(item)) return undefined;
  if (item.esTotal) return "Ver todo";
  return activa(item) ? "Quitar el filtro" : "Ver solo: " + item.texto;
}

const DURACION = 650;
const mostrado = ref({});
let cuadro = 0;

const sinMovimiento = () =>
  typeof window !== "undefined" && window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;

function animar(destino) {
  cancelAnimationFrame(cuadro);
  const desde = { ...mostrado.value };
  if (sinMovimiento()) {
    mostrado.value = destino;
    return;
  }
  const inicio = performance.now();
  const paso = (ahora) => {
    const t = Math.min(1, (ahora - inicio) / DURACION);
    const suave = 1 - Math.pow(1 - t, 3);
    const siguiente = {};
    for (const [clave, valor] of Object.entries(destino)) {
      const origen = desde[clave] ?? 0;
      siguiente[clave] = Math.round(origen + (valor - origen) * suave);
    }
    mostrado.value = siguiente;
    if (t < 1) cuadro = requestAnimationFrame(paso);
  };
  cuadro = requestAnimationFrame(paso);
}

watch(
  () => props.items.map((i) => [i.clave, i.cantidad]),
  (pares) => animar(Object.fromEntries(pares)),
  { immediate: true },
);
onBeforeUnmount(() => cancelAnimationFrame(cuadro));

const parte = (item) =>
  props.total && !item.esTotal ? Math.round((item.cantidad / props.total) * 100) : null;
</script>

<template>
  <ul class="resumen-animado" :aria-label="etiqueta">
    <li v-for="(item, i) in items" :key="item.clave" :style="{ '--orden': i }">
      <component
        :is="esBoton(item) ? 'button' : 'div'"
        :type="esBoton(item) ? 'button' : undefined"
        class="tarjeta"
        :class="[
          item.tono || 'neutro',
          {
            cero: !item.cantidad,
            total: item.esTotal,
            boton: esBoton(item),
            activa: esBoton(item) && !item.esTotal && activa(item),
            apagada: seleccionable && seleccionado && !item.esTotal && !activa(item),
          },
        ]"
        :aria-pressed="esBoton(item) ? activa(item) : undefined"
        :disabled="esBoton(item) && !item.cantidad && !item.esTotal"
        :title="titulo(item)"
        @click="elegir(item)"
      >
        <span class="icono" aria-hidden="true">
          <component :is="item.icono" v-if="item.icono" :size="20" :stroke-width="2.2" />
        </span>
        <span class="datos">
          <strong class="cifra">{{ mostrado[item.clave] ?? item.cantidad }}</strong>
          <span class="texto">{{ item.texto }}</span>
        </span>
        <span v-if="parte(item) !== null" class="barra" aria-hidden="true">
          <span class="relleno" :style="{ width: `${parte(item)}%` }" />
        </span>
        <span v-if="parte(item) !== null" class="sr-only">{{ parte(item) }} % del total</span>
      </component>
    </li>
  </ul>
</template>

<style scoped>
.resumen-animado {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(170px, 1fr));
  gap: 10px;
  margin: 0;
  padding: 0;
  list-style: none;
}
.resumen-animado > li {
  display: grid;
  min-width: 0;
}

/* Cada tono define su color y su fondo; la tarjeta los usa en el ícono, la cifra y la barra. */
.tarjeta {
  --color: #4a5565;
  --fondo: #eef1f4;
  position: relative;
  display: flex;
  align-items: center;
  gap: 12px;
  min-width: 0;
  padding: 12px 14px 14px;
  overflow: hidden;
  border: 1px solid var(--border);
  border-radius: 12px;
  background: #fff;
  animation: entrar 420ms cubic-bezier(0.2, 0.8, 0.2, 1) both;
  animation-delay: calc(var(--orden) * 60ms);
}
.tarjeta.primario {
  --color: var(--primary);
  --fondo: #eef4f8;
}
.tarjeta.ok {
  --color: #1a7f4b;
  --fondo: #e7f6ee;
}
.tarjeta.error {
  --color: #b42318;
  --fondo: #fdecea;
}
.tarjeta.aviso {
  --color: #9a5b00;
  --fondo: #fff4e5;
}
/* El total abre la fila con el color institucional lleno. */
.tarjeta.total {
  border-color: var(--primary);
  background: var(--primary);
}
.tarjeta.total .icono {
  background: rgba(255, 255, 255, 0.16);
  color: #fff;
}
.tarjeta.total .cifra,
.tarjeta.total .texto {
  color: #fff;
}
.tarjeta.cero:not(.total) {
  --color: #9aa5b1;
  --fondo: #f4f6f8;
}

.icono {
  display: grid;
  flex: none;
  place-items: center;
  width: 40px;
  height: 40px;
  border-radius: 11px;
  background: var(--fondo);
  color: var(--color);
  transition: transform 200ms ease;
}
.tarjeta:hover .icono {
  transform: scale(1.06) rotate(-4deg);
}
.datos {
  display: grid;
  min-width: 0;
}
.cifra {
  color: var(--color);
  font-size: 24px;
  font-weight: 750;
  line-height: 1.1;
  font-variant-numeric: tabular-nums;
}
.texto {
  overflow: hidden;
  color: var(--muted);
  font-size: 12.5px;
  text-overflow: ellipsis;
}

/* Qué parte del total es: una franja fina al pie que se llena al cargar. */
.barra {
  position: absolute;
  right: 0;
  bottom: 0;
  left: 0;
  height: 4px;
  background: var(--fondo);
}
.relleno {
  display: block;
  height: 100%;
  border-radius: 0 4px 4px 0;
  background: var(--color);
  transition: width 650ms cubic-bezier(0.2, 0.8, 0.2, 1);
  animation: llenar 650ms cubic-bezier(0.2, 0.8, 0.2, 1) both;
  animation-delay: calc(var(--orden) * 60ms + 120ms);
}
.sr-only {
  position: absolute;
  width: 1px;
  height: 1px;
  overflow: hidden;
  clip: rect(0 0 0 0);
  white-space: nowrap;
}

/* Como filtro: botón con relieve al pasar, anillo en la elegida y las demás en segundo plano. */
.tarjeta.boton {
  width: 100%;
  font: inherit;
  text-align: left;
  cursor: pointer;
  transition:
    box-shadow 160ms ease,
    transform 160ms ease,
    opacity 160ms ease,
    border-color 160ms ease;
}
.tarjeta.boton:hover:not(:disabled) {
  box-shadow: 0 6px 16px rgba(40, 60, 80, 0.12);
  transform: translateY(-2px);
}
.tarjeta.boton:focus-visible {
  outline: 3px solid var(--color);
  outline-offset: 2px;
}
.tarjeta.boton:disabled {
  cursor: default;
}
.tarjeta.activa {
  border-color: var(--color);
  box-shadow: 0 0 0 2px var(--color);
}
.tarjeta.activa:hover:not(:disabled) {
  box-shadow:
    0 0 0 2px var(--color),
    0 6px 16px rgba(40, 60, 80, 0.12);
}
.tarjeta.apagada {
  opacity: 0.55;
}
.tarjeta.apagada:hover {
  opacity: 1;
}
/* Con un filtro puesto el total deja de verse elegido: blanco con el número en azul. */
.resumen-animado:has(.activa) .tarjeta.total {
  border-color: var(--border);
  background: #fff;
}
.resumen-animado:has(.activa) .tarjeta.total .icono {
  background: #eef4f8;
  color: var(--primary);
}
.resumen-animado:has(.activa) .tarjeta.total .cifra {
  color: var(--primary);
}
.resumen-animado:has(.activa) .tarjeta.total .texto {
  color: var(--muted);
}

@keyframes entrar {
  from {
    opacity: 0;
    transform: translateY(6px) scale(0.98);
  }
}
@keyframes llenar {
  from {
    width: 0;
  }
}
@media (prefers-reduced-motion: reduce) {
  .tarjeta,
  .relleno {
    animation: none;
    transition: none;
  }
  .tarjeta:hover .icono,
  .tarjeta.boton:hover:not(:disabled) {
    transform: none;
  }
}

/* Teléfono: dos por fila, más compactas. */
@media (max-width: 720px) {
  .resumen-animado {
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 8px;
  }
  .tarjeta {
    gap: 10px;
    padding: 10px 11px 12px;
  }
  .icono {
    width: 34px;
    height: 34px;
    border-radius: 9px;
  }
  .cifra {
    font-size: 20px;
  }
  .texto {
    white-space: normal;
  }
}
</style>
