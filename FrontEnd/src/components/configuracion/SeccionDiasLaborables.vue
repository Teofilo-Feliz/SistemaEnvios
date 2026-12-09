<script setup>
import { computed, onMounted, ref } from "vue";
import { Info, Pencil, Plus, Trash2 } from "lucide-vue-next";
import Interruptor from "./Interruptor.vue";
import { calendarioService } from "@/services/calendarioService";
import { useUiStore } from "@/stores/uiStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";
import { hoyRD, partesDelDia } from "@/utils/fechas";
import { pedirNombre } from "./pedirNombre";

/**
 * Días laborables de las alertas en horas (recepción en filial, recogida y traslado de Trámite).
 * Un día laborable cuenta completo, las 24 horas; los demás días y los feriados no cuentan. Las
 * alertas en minutos siguen con tiempo de reloj. Lo que se muestra es lo guardado en la base: sin
 * el script no hay valores que mostrar y se dice así.
 */
const emit = defineEmits(["cambio"]);
const ui = useUiStore();

// En el orden de la máscara: bit 0 = lunes … bit 6 = domingo.
const DIAS = ["Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo"];

const calendario = ref(null);
const cargado = ref(false);
const sinScript = ref(false);
const marcados = ref([]);
const guardandoDias = ref(false);
const cambiandoModo = ref(false);
const nuevaFecha = ref("");
const nuevoNombre = ref("");
const guardandoFeriado = ref(false);

const activo = computed(() => calendario.value?.soloTiempoLaboral === true);
const mascara = computed(() => marcados.value.reduce((m, sel, i) => (sel ? m | (1 << i) : m), 0));
const diasCambiados = computed(
  () => calendario.value && mascara.value !== calendario.value.diasLaborables,
);
const ningunDia = computed(() => mascara.value === 0);
const hoy = hoyRD();

function aplicar(datos) {
  calendario.value = datos;
  marcados.value = DIAS.map((_, i) => (datos.diasLaborables & (1 << i)) !== 0);
}

async function cargar() {
  try {
    aplicar((await calendarioService.obtener()).data);
    sinScript.value = false;
  } catch (e) {
    if (e.response?.status === 409) sinScript.value = true;
    else ui.notify(e.userMessage || "No fue posible consultar los días laborables.", "error");
  } finally {
    cargado.value = true;
  }
}

/** "Lunes a sábado" si van seguidos (tres o más); si no, la lista ("Lunes, miércoles y viernes"). */
function describir(m) {
  const dias = DIAS.map((d, i) => ((m & (1 << i)) !== 0 ? i : -1)).filter((i) => i >= 0);
  if (!dias.length) return "ningún día";
  if (dias.length >= 3 && dias.at(-1) - dias[0] === dias.length - 1)
    return `${DIAS[dias[0]]} a ${DIAS[dias.at(-1)].toLowerCase()}`;
  const nombres = dias.map((i, n) => (n === 0 ? DIAS[i] : DIAS[i].toLowerCase()));
  return nombres.length === 1
    ? nombres[0]
    : `${nombres.slice(0, -1).join(", ")} y ${nombres.at(-1)}`;
}

function leerFecha(fecha) {
  const p = partesDelDia(fecha);
  return `${p.semana} ${p.fecha}`;
}

async function alternarModo() {
  const encender = !activo.value;
  if (
    !(await confirmAction({
      title: encender ? "¿Contar solo los días laborables?" : "¿Contar todas las horas del reloj?",
      html: encender
        ? "<p>Las alertas en horas dejarán de contar los días no laborables y los feriados. Las que hoy saldrían en uno de esos días saldrán más tarde.</p>"
        : "<p>Las alertas en horas volverán a contar todas las horas, también los domingos y los feriados.</p>",
      icon: "question",
      confirmText: encender ? "Encender" : "Apagar",
    }))
  )
    return;
  cambiandoModo.value = true;
  try {
    await calendarioService.cambiarModo(encender);
    ui.notify(
      encender
        ? "Las alertas cuentan solo los días laborables."
        : "Las alertas cuentan todas las horas.",
      "success",
    );
    emit("cambio");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el interruptor.", "error");
  } finally {
    cambiandoModo.value = false;
  }
}

async function guardarDias() {
  if (ningunDia.value || !diasCambiados.value) return;
  if (
    !(await confirmAction({
      title: "¿Cambiar los días laborables?",
      html: `<p>Pasan de <strong>${escapeHtml(describir(calendario.value.diasLaborables))}</strong> a <strong>${escapeHtml(describir(mascara.value))}</strong>.</p><p>Vale desde la próxima revisión de las alertas.</p>`,
      confirmText: "Guardar",
    }))
  )
    return;
  guardandoDias.value = true;
  try {
    await calendarioService.cambiarDias(mascara.value);
    ui.notify("Días laborables guardados.", "success");
    emit("cambio");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible guardar los días laborables.", "error");
  } finally {
    guardandoDias.value = false;
  }
}

function deshacerDias() {
  aplicar(calendario.value);
}

async function agregarFeriado() {
  const nombre = nuevoNombre.value.trim();
  if (!nuevaFecha.value || !nombre) return;
  guardandoFeriado.value = true;
  try {
    await calendarioService.agregarFeriado(nuevaFecha.value, nombre);
    ui.notify(`Feriado del ${leerFecha(nuevaFecha.value).toLowerCase()} agregado.`, "success");
    nuevaFecha.value = "";
    nuevoNombre.value = "";
    emit("cambio");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible agregar el feriado.", "error");
  } finally {
    guardandoFeriado.value = false;
  }
}

async function renombrar(f) {
  const nombre = await pedirNombre({
    title: "Cambiar nombre del feriado",
    actual: f.nombre,
    ayuda: leerFecha(f.fecha),
  });
  if (!nombre) return;
  try {
    await calendarioService.actualizarFeriado(f.diaFeriadoId, f.fecha, nombre);
    ui.notify("Nombre cambiado.", "success");
    emit("cambio");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cambiar el nombre.", "error");
  }
}

async function quitar(f) {
  if (
    !(await confirmAction({
      title: `¿Quitar «${f.nombre}»?`,
      text: `El ${leerFecha(f.fecha).toLowerCase()} volverá a contar para las alertas si es un día laborable. Queda la constancia en el historial.`,
      icon: "warning",
      confirmText: "Quitar",
    }))
  )
    return;
  try {
    await calendarioService.quitarFeriado(f.diaFeriadoId);
    ui.notify("Feriado quitado.", "success");
    emit("cambio");
    await cargar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible quitar el feriado.", "error");
  }
}

onMounted(cargar);
</script>

<template>
  <div v-if="!cargado" class="cfg-block"><div class="cfg-empty">Cargando…</div></div>
  <div v-else-if="sinScript" class="cfg-block">
    <div class="cfg-empty">
      <strong>No está configurado el calendario laboral</strong>
      Falta ejecutar el script del calendario laboral en la base. Mientras tanto las alertas cuentan
      todas las horas.
    </div>
  </div>
  <template v-else-if="calendario">
    <div class="cfg-block">
      <div class="cfg-hero" :class="{ 'is-off': !activo }">
        <div>
          <h3 v-if="activo">Las alertas en horas cuentan solo los días laborables</h3>
          <h3 v-else>Las alertas en horas cuentan todas las horas del reloj</h3>
          <p v-if="activo">
            Los días no laborables y los feriados no suman: una alerta que vencería en uno de esos
            días sale más tarde.
          </p>
          <p v-else>
            Los días y feriados de abajo se guardan, pero no se usan mientras esté apagado.
          </p>
        </div>
        <div class="cfg-hero-state">
          <span>{{ activo ? "Encendido" : "Apagado" }}</span>
          <Interruptor
            :activo="activo"
            :disabled="cambiandoModo"
            etiqueta="Las alertas cuentan solo días laborables"
            @alternar="alternarModo"
          />
        </div>
      </div>
    </div>

    <div class="cfg-block">
      <div class="cfg-block-head">
        <div>
          <h3>Días de la semana</h3>
          <p>Un día laborable cuenta completo, las 24 horas.</p>
        </div>
      </div>
      <div class="cfg-block-body">
        <fieldset class="dias">
          <legend class="sr-only">Días laborables</legend>
          <label v-for="(d, i) in DIAS" :key="d" class="dia" :class="{ 'is-on': marcados[i] }">
            <input v-model="marcados[i]" type="checkbox" :disabled="guardandoDias" />
            <span>{{ d }}</span>
          </label>
        </fieldset>
        <p v-if="ningunDia" class="aviso" role="alert">Marque al menos un día laborable.</p>
        <div v-if="diasCambiados" class="acciones">
          <button
            type="button"
            class="btn btn-secondary"
            :disabled="guardandoDias"
            @click="deshacerDias"
          >
            Deshacer
          </button>
          <button
            type="button"
            class="btn btn-primary"
            :disabled="guardandoDias || ningunDia"
            @click="guardarDias"
          >
            Guardar días
          </button>
        </div>
      </div>
    </div>

    <div class="cfg-block">
      <form class="cfg-add" @submit.prevent="agregarFeriado">
        <input
          v-model="nuevaFecha"
          type="date"
          class="form-control fecha"
          aria-label="Fecha del feriado nuevo"
          required
        />
        <input
          v-model="nuevoNombre"
          class="form-control"
          maxlength="100"
          placeholder="Nombre, por ejemplo Día de la Independencia"
          aria-label="Nombre del feriado nuevo"
          required
        />
        <button
          class="btn btn-primary"
          :disabled="guardandoFeriado || !nuevaFecha || !nuevoNombre.trim()"
        >
          <Plus :size="15" /> Agregar feriado
        </button>
      </form>

      <div class="cfg-block-head">
        <div>
          <h3>Días feriados</h3>
          <p>Valen para esa fecha y ese año. Los que se mueven cada año se agregan de nuevo.</p>
        </div>
      </div>

      <div v-if="!calendario.feriados.length" class="cfg-empty">Todavía no hay feriados.</div>
      <ul v-else class="cfg-list">
        <li
          v-for="f in calendario.feriados"
          :key="f.diaFeriadoId"
          class="cfg-item"
          :class="{ 'is-inactive': f.fecha < hoy }"
        >
          <div class="cfg-item-main">
            <span class="cfg-item-name">{{ f.nombre }}</span>
            <span class="cfg-item-sub">
              {{ leerFecha(f.fecha) }}<template v-if="f.fecha < hoy"> · ya pasó</template>
            </span>
          </div>
          <button
            type="button"
            class="cfg-icon-btn"
            :title="`Cambiar nombre de ${f.nombre}`"
            :aria-label="`Cambiar nombre de ${f.nombre}`"
            @click="renombrar(f)"
          >
            <Pencil :size="15" />
          </button>
          <button
            type="button"
            class="cfg-icon-btn"
            :title="`Quitar ${f.nombre}`"
            :aria-label="`Quitar ${f.nombre}`"
            @click="quitar(f)"
          >
            <Trash2 :size="15" />
          </button>
        </li>
      </ul>
    </div>

    <div class="cfg-note informativa">
      <Info :size="16" />
      <span>
        Cuenta para las alertas en horas: recepción en la filial, recogida y traslado de Trámite.
        Las de minutos (escaneo, confirmaciones y vencimiento de códigos) siguen con el reloj. Los
        días se cuentan en hora de República Dominicana.
      </span>
    </div>
  </template>
</template>

<style scoped>
.dias {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin: 0;
  padding: 0;
  border: 0;
}
.dia {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  min-width: 118px;
  padding: 9px 12px;
  border: 1px solid var(--border);
  border-radius: 10px;
  font-size: 14px;
  color: var(--ink);
  cursor: pointer;
}
.dia.is-on {
  border-color: var(--cfg-on);
  background: var(--cfg-on-bg);
  color: var(--cfg-on);
  font-weight: 600;
}
.dia input {
  accent-color: var(--cfg-on);
}
.dia:focus-within {
  outline: 3px solid #8fadbb;
  outline-offset: 1px;
}
.aviso {
  margin: 10px 0 0;
  color: var(--cfg-warn);
  font-size: 13px;
}
.acciones {
  display: flex;
  flex-wrap: wrap;
  justify-content: flex-end;
  gap: 8px;
  margin-top: 14px;
}
.cfg-add .fecha {
  flex: 0 1 180px;
}
.informativa {
  border-color: #cfdde5;
  background: #f1f6f9;
  color: #3d5f70;
}
@media (max-width: 640px) {
  .dia {
    flex: 1 1 calc(50% - 8px);
    min-width: 0;
  }
  .acciones .btn {
    flex: 1 1 auto;
  }
}
</style>
