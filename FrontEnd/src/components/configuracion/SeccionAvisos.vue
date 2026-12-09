<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { Info, Lock, RefreshCw } from "lucide-vue-next";
import Interruptor from "./Interruptor.vue";
import { avisosService } from "@/services/avisosService";
import { useUiStore } from "@/stores/uiStore";
import { useReglasStore } from "@/stores/reglasStore";
import { confirmAction, escapeHtml } from "@/utils/confirm";

/**
 * Los avisos uno por uno: una fila por tipo con si se crea, qué áreas lo reciben y si suena.
 * "Filial" es la filial del envío (origen o destino), nunca todas; en los avisos que no son de un
 * envío la casilla va deshabilitada. El Global no es columna: ve todos los avisos que se crean.
 * Los avisos bloqueados (los que llevan a quien debe actuar) no se apagan ni pierden el área que
 * actúa, pero sí se les pueden agregar áreas. El servidor valida igual y su mensaje es el que se
 * muestra. Un cambio vale para los avisos que se creen después; los de la campana quedan igual.
 */
const emit = defineEmits(["cambio"]);

// Las columnas de área, en el orden de la pantalla. GLOBAL nunca se muestra ni se manda.
const AREAS = [
  { rol: "TECNOLOGIA", texto: "Tecnología" },
  { rol: "TRANSPORTACION", texto: "Transportación" },
  { rol: "TRAMITE", texto: "Trámite" },
  { rol: "FILIAL", texto: "Filial" },
];
const TEXTO_AREA = Object.fromEntries(AREAS.map((a) => [a.rol, a.texto]));

const MOTIVO_BLOQUEADO = "No se puede apagar: lleva a quien debe actuar.";
const MOTIVO_AREA_QUE_ACTUA =
  "Es el área que actúa: no se puede quitar. Sí se pueden agregar otras.";
const MOTIVO_SIN_FILIAL = "No es de un envío: no hay filial a quien avisar.";

const ui = useUiStore();
const reglas = useReglasStore();
const avisos = ref([]);
const cargado = ref(false);
const fallo = ref("");
const cargando = ref(false);
// Códigos que se están guardando: su fila queda quieta hasta que responde el servidor.
const guardando = reactive(new Set());

const sonidoGeneral = computed(() => reglas.reglas.sonidoNotificacionesActivo);

async function cargar() {
  cargando.value = true;
  try {
    avisos.value = (await avisosService.listar()).data ?? [];
    fallo.value = "";
  } catch (e) {
    fallo.value = e.userMessage || "No fue posible consultar los avisos.";
  } finally {
    cargando.value = false;
    cargado.value = true;
  }
}

const area = (aviso, rol) => aviso.areas?.find((a) => a.rol === rol);
const recibe = (aviso, rol) => area(aviso, rol)?.activo === true;
const areasActivas = (aviso) => AREAS.filter((a) => recibe(aviso, a.rol)).map((a) => a.rol);

/** Por qué no se puede tocar la casilla de un área, o null si se puede. */
function motivoArea(aviso, rol) {
  if (rol === "FILIAL" && !aviso.admiteFilial) return MOTIVO_SIN_FILIAL;
  const a = area(aviso, rol);
  if (aviso.bloqueado && a?.deOrigen && a.activo) return MOTIVO_AREA_QUE_ACTUA;
  return null;
}

/**
 * Guarda la fila con un cambio. Pide confirmación (como todo en Configuración), manda la fila
 * completa y, si el servidor acepta, la deja como quedó y refresca las reglas para que el sonido
 * de este navegador siga el cambio sin recargar.
 */
async function guardar(aviso, cambio, { title, html, icon = "question", confirmText, exito }) {
  if (guardando.has(aviso.codigo)) return;
  if (!(await confirmAction({ title, html, icon, confirmText }))) return;
  const datos = {
    activo: aviso.activo,
    suena: aviso.suena,
    areas: areasActivas(aviso),
    ...cambio,
  };
  guardando.add(aviso.codigo);
  try {
    await avisosService.guardar(aviso.codigo, datos);
    aviso.activo = datos.activo;
    aviso.suena = datos.suena;
    for (const a of AREAS) {
      const existente = area(aviso, a.rol);
      const encendida = datos.areas.includes(a.rol);
      if (existente) existente.activo = encendida;
      else if (encendida) (aviso.areas ??= []).push({ rol: a.rol, activo: true, deOrigen: false });
    }
    ui.notify(exito, "success");
    emit("cambio");
    reglas.refrescar();
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible guardar el aviso.", "error");
    // Lo guardado pudo cambiar (otro administrador): se vuelve a leer para mostrar lo vigente.
    await cargar();
  } finally {
    guardando.delete(aviso.codigo);
  }
}

const nombreHtml = (aviso) => `<strong>${escapeHtml(aviso.nombre)}</strong>`;

function alternarActivo(aviso) {
  if (aviso.bloqueado && aviso.activo) return;
  const encender = !aviso.activo;
  guardar(
    aviso,
    { activo: encender },
    {
      title: encender ? "¿Encender el aviso?" : "¿Apagar el aviso?",
      html: encender
        ? `<p>${nombreHtml(aviso)} se volverá a crear para las áreas marcadas.</p>`
        : `<p>${nombreHtml(aviso)} dejará de crearse para todos, también para el Global. Los que ya están en la campana quedan igual.</p>`,
      icon: encender ? "question" : "warning",
      confirmText: encender ? "Encender" : "Apagar",
      exito: encender ? `«${aviso.nombre}» encendido.` : `«${aviso.nombre}» apagado.`,
    },
  );
}

function alternarSuena(aviso) {
  const encender = !aviso.suena;
  guardar(
    aviso,
    { suena: encender },
    {
      title: encender ? "¿Hacer sonar este aviso?" : "¿Silenciar este aviso?",
      html: encender
        ? `<p>${nombreHtml(aviso)} volverá a sonar al llegar, para quien tenga el sonido encendido.</p>`
        : `<p>${nombreHtml(aviso)} llegará a la campana sin sonido.</p>`,
      confirmText: encender ? "Hacer sonar" : "Silenciar",
      exito: encender ? `«${aviso.nombre}» suena.` : `«${aviso.nombre}» ya no suena.`,
    },
  );
}

function alternarArea(aviso, rol, evento) {
  // La casilla no cambia sola: queda como está guardado y cambia cuando el servidor acepta.
  if (evento?.target) evento.target.checked = recibe(aviso, rol);
  if (motivoArea(aviso, rol)) return;
  const agregar = !recibe(aviso, rol);
  const areas = agregar
    ? [...areasActivas(aviso), rol]
    : areasActivas(aviso).filter((r) => r !== rol);
  const texto = TEXTO_AREA[rol];
  const quien = rol === "FILIAL" ? "la filial del envío" : texto;
  guardar(
    aviso,
    { areas },
    {
      title: agregar ? `¿Avisar también a ${texto}?` : `¿Dejar de avisar a ${texto}?`,
      html: agregar
        ? `<p>Los próximos avisos de ${nombreHtml(aviso)} llegarán también a ${escapeHtml(quien)}.</p>`
        : `<p>Los próximos avisos de ${nombreHtml(aviso)} ya no llegarán a ${escapeHtml(quien)}.${
            areas.length ? "" : " Ningún área lo recibirá: solo lo verá el Global."
          }</p>`,
      icon: agregar ? "question" : "warning",
      confirmText: agregar ? "Agregar" : "Quitar",
      exito: agregar
        ? `${texto} recibirá «${aviso.nombre}».`
        : `${texto} ya no recibirá «${aviso.nombre}».`,
    },
  );
}

onMounted(cargar);
</script>

<template>
  <div class="cfg-block">
    <div class="cfg-block-head">
      <div>
        <h3>Avisos, uno por uno</h3>
        <p>
          Cuáles se crean, qué áreas los reciben y cuáles suenan. El Global ve todos los que se
          crean. Un cambio vale para los avisos nuevos.
        </p>
      </div>
      <button
        type="button"
        class="cfg-icon-btn"
        title="Actualizar"
        aria-label="Actualizar los avisos"
        :disabled="cargando"
        @click="cargar"
      >
        <RefreshCw :size="15" />
      </button>
    </div>

    <div v-if="!cargado" class="cfg-empty">Cargando…</div>
    <div v-else-if="fallo" class="cfg-empty">
      <strong>No se pudieron cargar los avisos</strong>
      {{ fallo }} Si falta ejecutar el script de los avisos en la base, mientras tanto todos se
      crean y suenan como siempre.
    </div>
    <div v-else-if="!avisos.length" class="cfg-empty">
      <strong>No hay avisos configurados</strong>
      Falta sembrar la tabla de avisos. Mientras tanto todos se crean y suenan como siempre.
    </div>
    <template v-else>
      <div v-if="!sonidoGeneral" class="cfg-note silencio">
        <Info :size="16" />
        <span>
          El sonido general está apagado: ningún aviso suena, aunque aquí diga que suena.
        </span>
      </div>
      <table class="avisos" :class="{ 'is-loading': cargando }">
        <thead>
          <tr>
            <th scope="col" class="col-aviso">Aviso</th>
            <th scope="col">Activo</th>
            <th v-for="a in AREAS" :key="a.rol" scope="col">{{ a.texto }}</th>
            <th scope="col">Suena</th>
          </tr>
        </thead>
        <tbody>
          <tr
            v-for="aviso in avisos"
            :key="aviso.codigo"
            :class="{ 'is-inactive': !aviso.activo, 'is-busy': guardando.has(aviso.codigo) }"
            :aria-busy="guardando.has(aviso.codigo)"
          >
            <th scope="row" class="col-aviso">
              <span class="nombre">
                {{ aviso.nombre }}
                <span
                  v-if="aviso.bloqueado"
                  class="candado"
                  role="img"
                  :title="MOTIVO_BLOQUEADO"
                  :aria-label="MOTIVO_BLOQUEADO"
                >
                  <Lock :size="13" />
                </span>
              </span>
              <span v-if="aviso.descripcion" class="descripcion">{{ aviso.descripcion }}</span>
              <span v-if="aviso.bloqueado" class="bloqueado">{{ MOTIVO_BLOQUEADO }}</span>
              <span class="codigo">{{ aviso.codigo }}</span>
              <span v-if="aviso.activo && !areasActivas(aviso).length" class="solo-global">
                Ningún área lo recibe: solo lo ve el Global.
              </span>
            </th>
            <td data-etiqueta="Activo">
              <span
                class="control"
                :title="
                  aviso.bloqueado ? MOTIVO_BLOQUEADO : aviso.activo ? 'Se crea' : 'No se crea'
                "
              >
                <Interruptor
                  :activo="aviso.activo"
                  :disabled="(aviso.bloqueado && aviso.activo) || guardando.has(aviso.codigo)"
                  :etiqueta="`Activo: ${aviso.nombre}`"
                  pequeno
                  @alternar="alternarActivo(aviso)"
                />
              </span>
            </td>
            <td v-for="a in AREAS" :key="a.rol" :data-etiqueta="a.texto">
              <label class="casilla" :title="motivoArea(aviso, a.rol) || ''">
                <input
                  type="checkbox"
                  :checked="recibe(aviso, a.rol)"
                  :disabled="!!motivoArea(aviso, a.rol) || guardando.has(aviso.codigo)"
                  :aria-label="`${a.texto} recibe: ${aviso.nombre}`"
                  @change="alternarArea(aviso, a.rol, $event)"
                />
              </label>
            </td>
            <td data-etiqueta="Suena">
              <span class="control" :title="aviso.suena ? 'Suena al llegar' : 'Llega sin sonido'">
                <Interruptor
                  :activo="aviso.suena"
                  :disabled="guardando.has(aviso.codigo)"
                  :etiqueta="`Suena: ${aviso.nombre}`"
                  pequeno
                  @alternar="alternarSuena(aviso)"
                />
              </span>
            </td>
          </tr>
        </tbody>
      </table>
    </template>
  </div>
</template>

<style scoped>
.silencio {
  margin: 14px 18px 0;
}
.avisos {
  width: 100%;
  border-collapse: collapse;
  font-size: 14px;
}
.avisos.is-loading {
  opacity: 0.55;
  transition: opacity 0.15s;
}
.avisos thead th {
  padding: 10px 8px;
  border-bottom: 1px solid var(--border);
  background: var(--cfg-soft);
  color: var(--muted);
  font-size: 12px;
  font-weight: 600;
  text-align: center;
  white-space: nowrap;
}
.avisos th.col-aviso {
  padding-left: 18px;
  text-align: left;
}
.avisos tbody tr + tr > * {
  border-top: 1px solid var(--border);
}
.avisos tbody th,
.avisos tbody td {
  padding: 12px 8px;
  vertical-align: middle;
}
.avisos tbody td {
  text-align: center;
}
.avisos tbody th {
  min-width: 220px;
  font-weight: normal;
  overflow-wrap: anywhere;
}
.avisos tbody td:last-child,
.avisos thead th:last-child {
  padding-right: 18px;
}
.nombre {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-weight: 600;
  color: #22323c;
}
.candado {
  display: inline-flex;
  flex: none;
  color: var(--muted);
}
.descripcion,
.bloqueado,
.codigo,
.solo-global {
  display: block;
  margin-top: 2px;
  font-size: 13px;
  line-height: 1.45;
}
.descripcion {
  color: var(--muted);
}
.bloqueado {
  color: #4c5d68;
  font-size: 12px;
}
.codigo {
  color: #7d8a94;
  font-family: ui-monospace, SFMono-Regular, Consolas, monospace;
  font-size: 11px;
}
.solo-global {
  color: var(--cfg-warn);
}
tr.is-inactive .nombre,
tr.is-inactive .descripcion {
  color: var(--muted);
}
tr.is-busy {
  opacity: 0.6;
}
.control {
  display: inline-flex;
}
.casilla {
  display: inline-grid;
  place-items: center;
  width: 32px;
  height: 32px;
  margin: 0;
  border-radius: 8px;
  cursor: pointer;
}
.casilla:hover {
  background: var(--cfg-soft);
}
.casilla input {
  width: 18px;
  height: 18px;
  margin: 0;
  accent-color: var(--cfg-on);
  cursor: inherit;
}
.casilla:has(input:disabled) {
  cursor: not-allowed;
}
.casilla input:disabled {
  opacity: 0.5;
}
.casilla input:focus-visible {
  outline: 3px solid #8fadbb;
  outline-offset: 2px;
}

/* En pantallas angostas cada aviso es una tarjeta: el nombre arriba y cada control con su
   etiqueta, en dos columnas. */
@media (max-width: 760px) {
  .avisos,
  .avisos tbody {
    display: block;
  }
  .avisos thead {
    position: absolute;
    width: 1px;
    height: 1px;
    overflow: hidden;
    clip: rect(0 0 0 0);
  }
  .avisos tbody tr {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 4px 12px;
    padding: 14px;
  }
  .avisos tbody tr + tr {
    border-top: 1px solid var(--border);
  }
  .avisos tbody tr + tr > * {
    border-top: 0;
  }
  .avisos tbody th {
    grid-column: 1 / -1;
    min-width: 0;
    padding: 0 0 6px;
  }
  .avisos tbody td,
  .avisos tbody td:last-child {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    padding: 4px 0;
    text-align: left;
  }
  .avisos tbody td::before {
    content: attr(data-etiqueta);
    color: #4c5d68;
    font-size: 13px;
  }
  .silencio {
    margin-inline: 14px;
  }
}
</style>
