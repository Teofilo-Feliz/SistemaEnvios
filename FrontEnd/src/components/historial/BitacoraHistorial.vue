<script setup>
import { computed } from "vue";
import { horaRD, partesDelDia } from "@/utils/fechas";

/**
 * Lo que pasó, día por día, como una bitácora: la hora a la izquierda y cada movimiento sobre una
 * línea de tiempo. Arriba, cuántos hubo de cada tipo en el rango. La comparten el historial del
 * chofer y el de Trámite y Archivo; cada pantalla traduce sus datos a esta forma.
 */
const props = defineProps({
  /**
   * [{ fecha: "aaaa-mm-dd", movimientos: [{ clave, fecha (UTC), titulo, lineas: [texto],
   *    estado: { texto, tono: "ok" | "error" | "neutro" | "info", uno?, varios? } }] }]
   * `uno` y `varios` son como se lee el estado en el resumen ("1 entregado", "3 entregados").
   */
  dias: { type: Array, default: () => [] },
  cargando: { type: Boolean, default: false },
  error: { type: String, default: "" },
  vacio: { type: String, default: "No hay movimientos en esas fechas." },
});

const total = computed(() => props.dias.reduce((n, d) => n + d.movimientos.length, 0));

// Cuántos de cada estado, en el orden en que aparecen por primera vez.
const resumen = computed(() => {
  const porTexto = new Map();
  for (const d of props.dias)
    for (const m of d.movimientos) {
      const actual = porTexto.get(m.estado.texto);
      if (actual) actual.cantidad++;
      else porTexto.set(m.estado.texto, { ...m.estado, cantidad: 1 });
    }
  return [...porTexto.values()];
});

const cuantos = (n) => (n === 1 ? "1 movimiento" : `${n} movimientos`);
const enResumen = (r) => (r.cantidad === 1 ? r.uno : r.varios) || r.texto;

// "03:30 p. m." → la hora grande ("3:30") y el meridiano debajo, para que quepa en la columna.
function hora(valor) {
  const [hm, ...resto] = horaRD(valor).split(" ");
  return { hm: hm.replace(/^0/, ""), meridiano: resto.join(" ") };
}
</script>

<template>
  <div class="bitacora">
    <div v-if="props.cargando" class="chofer-vacio">Cargando…</div>
    <p v-else-if="props.error" class="chofer-aviso">{{ props.error }}</p>
    <div v-else-if="!total" class="vacio chofer-card">
      <strong>Sin movimientos</strong>
      <p>{{ props.vacio }}</p>
    </div>

    <template v-else>
      <!-- El resumen del rango: un chip por estado, con el mismo color que su punto en la línea. -->
      <ul class="resumen" :aria-label="`${cuantos(total)} en el rango`">
        <li class="total">
          <strong>{{ total }}</strong> {{ total === 1 ? "movimiento" : "movimientos" }}
        </li>
        <li v-for="r in resumen" :key="r.texto" :class="r.tono">
          <strong>{{ r.cantidad }}</strong> {{ enResumen(r) }}
        </li>
      </ul>

      <div class="dias">
        <section v-for="dia in props.dias" :key="dia.fecha" class="dia chofer-card">
          <header>
            <h3>
              {{ partesDelDia(dia.fecha).semana }}
              <span>{{ partesDelDia(dia.fecha).fecha }}</span>
            </h3>
            <small>{{ cuantos(dia.movimientos.length) }}</small>
          </header>

          <ol class="linea">
            <li v-for="mov in dia.movimientos" :key="mov.clave" :class="mov.estado.tono">
              <time :datetime="mov.fecha">
                {{ hora(mov.fecha).hm }}<small>{{ hora(mov.fecha).meridiano }}</small>
              </time>
              <div class="cuerpo">
                <div class="cabeza">
                  <strong class="titulo">{{ mov.titulo }}</strong>
                  <span class="estado">{{ mov.estado.texto }}</span>
                </div>
                <p v-for="(l, i) in mov.lineas" :key="i" class="linea-texto">{{ l }}</p>
              </div>
            </li>
          </ol>
        </section>
      </div>
    </template>
  </div>
</template>

<style scoped>
.bitacora {
  display: grid;
  gap: 12px;
}
.bitacora > .chofer-card,
.bitacora > .chofer-aviso,
.dia {
  margin: 0;
}

.vacio {
  text-align: center;
  padding: 28px 16px;
}
.vacio strong {
  display: block;
  margin-bottom: 4px;
  color: var(--ink);
}
.vacio p {
  margin: 0;
  color: var(--muted);
}

/* ---- Resumen ---- */
.resumen {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin: 0;
  padding: 0;
  list-style: none;
}
.resumen li {
  display: inline-flex;
  align-items: baseline;
  gap: 5px;
  padding: 6px 12px;
  border-radius: 999px;
  background: #eef1f4;
  color: var(--muted);
  font-size: 13px;
}
.resumen strong {
  font-size: 15px;
  font-variant-numeric: tabular-nums;
}
.resumen .total {
  background: var(--primary);
  color: #fff;
}
.resumen .ok {
  background: #e7f6ee;
  color: #1a7f4b;
}
.resumen .error {
  background: #fdecea;
  color: #b42318;
}
.resumen .info {
  background: #eef4f8;
  color: var(--primary);
}

/* ---- Días ---- */
.dias {
  display: grid;
  gap: 12px;
  /* En una columna angosta (el chofer) queda uno debajo del otro; con espacio, en rejilla. */
  grid-template-columns: repeat(auto-fill, minmax(min(100%, 360px), 1fr));
  align-items: start;
}
.dia header {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 10px;
  padding-bottom: 10px;
  margin-bottom: 4px;
  border-bottom: 1px solid var(--border);
}
.dia h3 {
  margin: 0;
  font-size: 16px;
  color: var(--ink);
}
.dia h3 span {
  display: block;
  margin-top: 1px;
  font-size: 13px;
  font-weight: 400;
  color: var(--muted);
}
.dia header small {
  flex: none;
  color: var(--muted);
  font-size: 13px;
  font-variant-numeric: tabular-nums;
}

/* ---- Línea de tiempo: hora | punto sobre la línea | movimiento ---- */
.linea {
  margin: 0;
  padding: 0;
  list-style: none;
}
.linea li {
  --tono: var(--muted);
  --fondo: #eef1f4;
  position: relative;
  display: grid;
  grid-template-columns: 48px 1fr;
  gap: 0 14px;
  padding: 10px 0;
}
.linea li.ok {
  --tono: #1a7f4b;
  --fondo: #e7f6ee;
}
.linea li.error {
  --tono: #b42318;
  --fondo: #fdecea;
}
.linea li.info {
  --tono: var(--primary);
  --fondo: #eef4f8;
}
/* La línea vertical que une los movimientos del día, y el punto de cada uno. */
.linea li::before {
  content: "";
  position: absolute;
  left: 55px;
  top: 0;
  bottom: 0;
  width: 2px;
  background: var(--border);
}
.linea li:first-child::before {
  top: 18px;
}
.linea li:last-child::before {
  bottom: calc(100% - 18px);
}
.linea li:only-child::before {
  display: none;
}
.linea li::after {
  content: "";
  position: absolute;
  left: 51px;
  top: 13px;
  width: 10px;
  height: 10px;
  border-radius: 50%;
  background: var(--tono);
  box-shadow: 0 0 0 3px #fff;
}
.linea time {
  padding-top: 1px;
  color: var(--ink);
  font-size: 14px;
  font-weight: 600;
  line-height: 1.2;
  font-variant-numeric: tabular-nums;
  text-align: right;
  white-space: nowrap;
  /* El hueco entre la hora y el texto lo ocupa el punto. */
  padding-right: 2px;
}
.linea time small {
  display: block;
  color: var(--muted);
  font-size: 11px;
  font-weight: 400;
}
.cuerpo {
  min-width: 0;
  padding-left: 8px;
  overflow-wrap: anywhere;
}
/* Si el número y el estado no caben juntos, el estado baja de línea: el número no se parte. */
.cabeza {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 4px 8px;
}
.titulo {
  color: var(--ink);
  font-size: 15px;
  white-space: nowrap;
}
.estado {
  flex: none;
  padding: 2px 9px;
  border-radius: 999px;
  background: var(--fondo);
  color: var(--tono);
  font-size: 12px;
  font-weight: 600;
  text-align: center;
}
.linea-texto {
  margin: 2px 0 0;
  color: var(--muted);
  font-size: 13px;
}
</style>
