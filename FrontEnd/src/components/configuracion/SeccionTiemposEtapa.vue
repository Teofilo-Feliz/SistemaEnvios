<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { Info, RotateCcw } from "lucide-vue-next";
import { catalogoService } from "@/services/catalogoService";
import { configuracionService } from "@/services/configuracionService";
import { useEstadosStore } from "@/stores/estadosStore";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { statusMap } from "@/utils/status";

/**
 * Tiempo objetivo de cada etapa del envío. Pasado el de Atención el envío lleva la etiqueta
 * "Atención · 5 h"; pasado el de Atrasado, "Atrasado · 2 d", y cuenta en el tablero. Vacío = esa
 * etapa no avisa. Todo empieza vacío, así que nada cambia hasta que el Global ponga un tiempo.
 *
 * Las etapas son los estados no finales en uso: un estado final ya terminó (el servidor no le
 * acepta tiempos), uno retirado no recibe envíos nuevos y uno de paso dura un instante.
 * La lista viene del catálogo completo (trae el id y los tiempos guardados); el nombre, de
 * estadosStore, el mismo que se ve en las etiquetas.
 */
const MAXIMO = 7000; // ≈ 291 días; el mismo tope del servidor (TiemposEtapaService.MaxHoras).
const emit = defineEmits(["cambio"]);
const ui = useUiStore();
const estadosStore = useEstadosStore();
const estados = ref([]);
const cargando = ref(true);
const fallo = ref(false);
// Lo que se está escribiendo en cada fila, por id: "" = vacío (sin aviso).
const borrador = reactive({});
const guardando = ref(null);

// El orden del recorrido (ida y vuelta) es el de statusMap, como en Nombres de los estados.
const ORDEN = Object.keys(statusMap);
const posicion = (codigo) => {
  const i = ORDEN.indexOf(codigo);
  return i === -1 ? ORDEN.length : i;
};
const etapas = computed(() =>
  estados.value
    .filter((x) => !x.esFinal && x.activo && !x.dePaso && borrador[x.estadoEnvioId])
    .sort(
      (a, b) => posicion(a.codigo) - posicion(b.codigo) || a.nombre.localeCompare(b.nombre, "es"),
    ),
);

const aTexto = (valor) => (valor == null ? "" : String(valor));
const guardado = (e) => ({ atencion: aTexto(e.horasAtencion), atrasado: aTexto(e.horasAtrasado) });

function completarBorrador({ todo = false } = {}) {
  for (const e of estados.value)
    if (todo || !borrador[e.estadoEnvioId]) borrador[e.estadoEnvioId] = guardado(e);
}

async function cargar() {
  cargando.value = true;
  // Siempre una consulta nueva al abrir: otro administrador pudo cambiar un tiempo.
  try {
    const [lista] = await Promise.all([
      catalogoService.allStates({ soloActivos: false }),
      estadosStore.cargar(),
    ]);
    estados.value = lista;
    fallo.value = false;
    completarBorrador({ todo: true });
  } catch {
    fallo.value = true;
  } finally {
    cargando.value = false;
  }
}

/** "" → null; un número entero → ese número; lo demás → NaN (inválido). */
function leer(texto) {
  const limpio = String(texto ?? "").trim();
  if (!limpio) return null;
  const n = Number(limpio);
  return Number.isInteger(n) ? n : NaN;
}
const valores = (e) => {
  const b = borrador[e.estadoEnvioId];
  return { atencion: leer(b?.atencion), atrasado: leer(b?.atrasado) };
};
const cambio = (e) => {
  const v = valores(e);
  return v.atencion !== (e.horasAtencion ?? null) || v.atrasado !== (e.horasAtrasado ?? null);
};
const fueraDeRango = (n) => n !== null && (Number.isNaN(n) || n < 1 || n > MAXIMO);
/** El primer problema de la fila, o "" si se puede guardar. */
function problema(e) {
  const { atencion, atrasado } = valores(e);
  if (fueraDeRango(atencion) || fueraDeRango(atrasado))
    return `Escriba horas enteras de 1 a ${MAXIMO}, o déjelo vacío.`;
  if (atencion !== null && atrasado !== null && atrasado <= atencion)
    return "Atrasado debe ser mayor que Atención.";
  return "";
}

/** Para la ayuda y la confirmación: "8 h", "2 d" (desde 24 h, en días completos) o "sin aviso". */
function legible(horas) {
  if (horas === null) return "sin aviso";
  if (horas >= 24 && horas % 24 === 0) return `${horas / 24} d (${horas} h)`;
  return `${horas} h`;
}
function equivalencia(texto) {
  const n = leer(texto);
  return n !== null && !Number.isNaN(n) && n >= 24 && n <= MAXIMO
    ? `≈ ${Math.floor(n / 24)} d${n % 24 ? ` ${n % 24} h` : ""}`
    : "";
}

function deshacer(e) {
  borrador[e.estadoEnvioId] = guardado(e);
}

async function guardar(e) {
  if (!cambio(e) || problema(e)) return;
  const { atencion, atrasado } = valores(e);
  const nombre = estadosStore.nombre(e.codigo);
  if (
    !(await confirmAction({
      title: "¿Guardar los tiempos de la etapa?",
      html:
        `<p><strong>${escapeHtml(nombre)}</strong></p>` +
        `<p>Atención: <strong>${legible(atencion)}</strong>. Atrasado: <strong>${legible(atrasado)}</strong>.</p>` +
        "<p>Las etiquetas y el tablero lo toman en la próxima actualización de cada pantalla.</p>",
      confirmText: "Guardar",
    }))
  )
    return;
  guardando.value = e.estadoEnvioId;
  try {
    await configuracionService.cambiarTiemposEtapa(e.estadoEnvioId, {
      horasAtencion: atencion,
      horasAtrasado: atrasado,
    });
    ui.notify("Tiempos guardados.", "success");
    emit("cambio");
    // La lista de envíos muestra "Solo atrasados" solo si alguna etapa tiene Atrasado: lo lee de
    // estadosStore. En segundo plano; si falla, lo toma la próxima sesión.
    estadosStore.refrescar();
    estados.value = await catalogoService.allStates({ soloActivos: false });
    // Solo esta fila vuelve a lo guardado: lo que se esté escribiendo en otras no se pierde.
    const nuevo = estados.value.find((x) => x.estadoEnvioId === e.estadoEnvioId);
    if (nuevo) deshacer(nuevo);
    completarBorrador();
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible guardar los tiempos.", "error");
  } finally {
    guardando.value = null;
  }
}

onMounted(cargar);
</script>

<template>
  <div class="cfg-block">
    <div v-if="cargando" class="cfg-empty">Cargando…</div>
    <div v-else-if="fallo && !estados.length" class="cfg-empty">
      <strong>No fue posible cargar las etapas.</strong>
      <button type="button" class="btn btn-secondary" @click="cargar">
        <RotateCcw :size="15" /> Reintentar
      </button>
    </div>
    <template v-else>
      <header class="cfg-block-head">
        <div>
          <h3>Etapas del envío</h3>
          <p>
            En el orden del recorrido. Horas desde que el envío entró a la etapa; vacío = no avisa.
          </p>
        </div>
      </header>
      <ul class="cfg-list">
        <li v-for="e in etapas" :key="e.estadoEnvioId" class="etapa-fila">
          <div class="etapa-nombre">
            <strong>{{ estadosStore.nombre(e.codigo) }}</strong>
            <code>{{ e.codigo }}</code>
          </div>
          <div class="tiempos">
            <label class="tiempo">
              <span>Atención</span>
              <span class="caja">
                <input
                  v-model="borrador[e.estadoEnvioId].atencion"
                  class="form-control"
                  type="number"
                  inputmode="numeric"
                  min="1"
                  :max="MAXIMO"
                  step="1"
                  placeholder="Sin aviso"
                  :aria-label="`Horas de atención de ${estadosStore.nombre(e.codigo)}`"
                  @keydown.enter.prevent="guardar(e)"
                />
                <small>h</small>
              </span>
              <small class="equivale">{{ equivalencia(borrador[e.estadoEnvioId].atencion) }}</small>
            </label>
            <label class="tiempo">
              <span>Atrasado</span>
              <span class="caja">
                <input
                  v-model="borrador[e.estadoEnvioId].atrasado"
                  class="form-control"
                  type="number"
                  inputmode="numeric"
                  min="1"
                  :max="MAXIMO"
                  step="1"
                  placeholder="Sin aviso"
                  :aria-label="`Horas de atrasado de ${estadosStore.nombre(e.codigo)}`"
                  @keydown.enter.prevent="guardar(e)"
                />
                <small>h</small>
              </span>
              <small class="equivale">{{ equivalencia(borrador[e.estadoEnvioId].atrasado) }}</small>
            </label>
          </div>
          <div v-if="cambio(e)" class="acciones">
            <small v-if="problema(e)" class="aviso">{{ problema(e) }}</small>
            <button
              type="button"
              class="btn btn-ghost"
              :disabled="guardando === e.estadoEnvioId"
              @click="deshacer(e)"
            >
              Deshacer
            </button>
            <button
              type="button"
              class="btn btn-primary"
              :disabled="!!problema(e) || guardando === e.estadoEnvioId"
              @click="guardar(e)"
            >
              {{ guardando === e.estadoEnvioId ? "Guardando…" : "Guardar" }}
            </button>
          </div>
        </li>
      </ul>
      <p class="nota">
        <Info :size="15" />
        Con Días laborables encendido se cuentan solo las horas laborales. El tiempo empieza de
        nuevo cada vez que el envío vuelve a entrar a la etapa.
      </p>
    </template>
  </div>
</template>

<style scoped>
.etapa-fila {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto;
  align-items: center;
  gap: 8px 16px;
  padding: 12px 18px;
}
.etapa-fila + .etapa-fila {
  border-top: 1px solid var(--border);
}
.etapa-nombre {
  display: grid;
  gap: 3px;
  min-width: 0;
  overflow-wrap: anywhere;
}
.etapa-nombre strong {
  font-size: 14px;
  font-weight: 600;
  color: #22323c;
}
.etapa-nombre code {
  justify-self: start;
  padding: 1px 6px;
  border-radius: 6px;
  background: var(--cfg-soft);
  color: var(--muted);
  font-size: 12px;
  overflow-wrap: anywhere;
}
.tiempos {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
}
.tiempo {
  display: grid;
  gap: 4px;
}
.tiempo > span:first-child {
  color: var(--muted);
  font-size: 12px;
  font-weight: 600;
}
.caja {
  display: flex;
  align-items: center;
  gap: 6px;
}
.caja input {
  width: 108px;
}
.caja small,
.equivale {
  color: var(--muted);
  font-size: 12px;
}
.equivale {
  min-height: 16px;
}
.acciones {
  grid-column: 1 / -1;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: flex-end;
  gap: 8px;
}
.aviso {
  margin-right: auto;
  color: var(--cfg-warn);
  font-size: 13px;
}
.nota {
  display: flex;
  gap: 8px;
  align-items: flex-start;
  margin: 0;
  padding: 12px 18px;
  border-top: 1px solid var(--border);
  background: var(--cfg-soft);
  color: var(--muted);
  font-size: 13px;
}
.nota svg {
  flex: none;
  margin-top: 2px;
}
.cfg-empty .btn {
  margin-top: 10px;
}
@media (max-width: 640px) {
  .etapa-fila {
    grid-template-columns: minmax(0, 1fr);
    padding-inline: 14px;
  }
  .nota {
    padding-inline: 14px;
  }
}
</style>
