import { computed, onBeforeUnmount, reactive, ref } from "vue";
import { useReglasStore } from "@/stores/reglasStore";

/**
 * Avisar —con un tono y un movimiento breve— cuando llega una notificación nueva.
 *
 * La campana del sistema (AppTopbar) y la de Trámite y Archivo (TramiteLayout) consultan cada 30
 * segundos; cada una le pasa aquí la lista que recibió y este módulo decide si llegó algo nuevo.
 * Así la regla de qué cuenta como nuevo y cuándo suena está en un solo lugar.
 *
 * - Nunca en la primera carga (ni al recargar la página ni al cambiar de layout): lo que ya estaba
 *   no es nuevo. Solo cuenta lo que aparece en una consulta posterior.
 * - Una vez por lote: si llegan tres a la vez, suena una vez (urgente si alguna lo es).
 * - El navegador no deja sonar antes de que el usuario toque la página (autoplay): el audio se
 *   arma con el primer clic o tecla; antes de eso un aviso nuevo se anima pero no suena.
 * - Suena solo si el interruptor general (Configuración, superadministrador) y el personal de este
 *   dispositivo (Preferencias) están encendidos, y solo por los avisos cuyo tipo suena (la tabla
 *   de avisos de Configuración: las reglas traen tiposQueNoSuenan, los que el Global calló; null
 *   o vacía = suenan todos, y un tipo que no está en la lista suena).
 */

/**
 * Las alertas que piden actuar ya: suenan con otro tono. Única lista; quien necesite saber si un
 * aviso es urgente la importa de aquí.
 */
export const TIPOS_URGENTES = Object.freeze([
  "CUSTODIA_ESCANEO_SIN_CONFIRMAR",
  "CUSTODIA_INCIDENCIA_EN_RUTA",
  "CUSTODIA_QR_VENCIDO",
  "CUSTODIA_FALTANTE_EN_CAMBIO",
  "SEDE_SIN_CONFIRMAR",
  "SEDE_PROBLEMA_EN_RECEPCION",
  "FILIAL_PROBLEMA_EN_RECEPCION",
  "TECNOLOGIA_SIN_CONFIRMAR",
  "TRAMITE_SIN_RECOGER",
  "TRAMITE_TRASLADO_DEMORADO",
  "TRAMITE_FALTANTE_EN_RECOGIDA",
  "TRAMITE_PROBLEMA_EN_TECNOLOGIA",
]);
export const esUrgente = (tipo) => TIPOS_URGENTES.includes(String(tipo));

// Cuánto queda resaltada una notificación nueva una vez a la vista, y cuánto dura el movimiento
// de la campana (debe cubrir la animación de avisos-animados.css).
const MS_RESALTADA = 6000;
const MS_CAMPANA = 1200;
// Lo que tarda el resaltado en desvanecerse al quitarse (la transición de avisos-animados.css).
const MS_APAGADO = 800;

// ---------------------------------------------------------------------------------------------
// Preferencia personal: por dispositivo, en localStorage. No hay backend de preferencias; si se
// quiere por cuenta, se mueve luego. Encendido por omisión.
// ---------------------------------------------------------------------------------------------
const CLAVE_PREFERENCIA = "notificaciones_sonido";

function leerPreferencia() {
  try {
    return localStorage.getItem(CLAVE_PREFERENCIA) !== "off";
  } catch {
    return true;
  }
}
const sonidoPersonal = ref(leerPreferencia());

/** El interruptor de Preferencias y lo que dice el general, para mostrarlos juntos. */
export function usePreferenciaSonido() {
  const reglas = useReglasStore();
  const general = computed(() => reglas.reglas.sonidoNotificacionesActivo);
  function cambiar(activo) {
    sonidoPersonal.value = activo;
    try {
      localStorage.setItem(CLAVE_PREFERENCIA, activo ? "on" : "off");
    } catch {
      // Sin almacenamiento (modo privado estricto) vale para esta sesión.
    }
  }
  return {
    personal: computed(() => sonidoPersonal.value),
    general,
    suena: computed(() => general.value && sonidoPersonal.value),
    cambiar,
    probar: probarTono,
  };
}

// ---------------------------------------------------------------------------------------------
// Audio: un tono corto generado con Web Audio, sin archivos.
// ---------------------------------------------------------------------------------------------
let contexto = null;
let escuchandoGesto = false;

const audioListo = () => contexto?.state === "running";

/**
 * Crea el contexto de audio o lo reanuda. Solo desde un gesto del usuario (un toque, una tecla, el
 * botón "Probar"): fuera de un gesto el navegador lo deja suspendido, y en iOS ni siquiera suena
 * después.
 */
function armarAudio() {
  const Ctx = window.AudioContext || window.webkitAudioContext;
  if (!Ctx) return;
  try {
    if (!contexto) {
      contexto = new Ctx();
      // iOS lo suspende (o lo "interrumpe") al bloquear la pantalla o con una llamada: entonces se
      // vuelve a escuchar el próximo gesto para reanudarlo.
      contexto.onstatechange = () => (audioListo() ? dejarDeEscuchar() : esperarGesto());
    }
    // resume() dentro del gesto: es lo único que iOS acepta para despertarlo.
    if (!audioListo()) contexto.resume()?.catch?.(() => {});
  } catch {
    contexto = null;
  }
}

function alGesto() {
  armarAudio();
  // resume() es asíncrono: si todavía no corre, se sigue escuchando y lo cierra onstatechange.
  if (audioListo()) dejarDeEscuchar();
}

// Se escucha mientras el audio no esté corriendo: el primer gesto lo habilita y, si el sistema lo
// suspende después, el siguiente lo reanuda.
function esperarGesto() {
  if (escuchandoGesto || audioListo()) return;
  escuchandoGesto = true;
  window.addEventListener("pointerdown", alGesto, true);
  window.addEventListener("keydown", alGesto, true);
}

function dejarDeEscuchar() {
  if (!escuchandoGesto) return;
  window.removeEventListener("pointerdown", alGesto, true);
  window.removeEventListener("keydown", alGesto, true);
  escuchandoGesto = false;
}

/** El botón "Probar" de Preferencias: es un clic, así que puede crear o despertar el audio. */
async function probarTono() {
  armarAudio();
  if (contexto && !audioListo()) {
    try {
      await contexto.resume();
    } catch {
      // Sin permiso para sonar: tocarTono devuelve false.
    }
  }
  return tocarTono(false);
}

/**
 * Dos notas suaves y ascendentes; el urgente, tres notas un poco más agudas y algo más presentes,
 * para distinguirlo sin sobresaltar. No crea ni reanuda el audio (eso solo dentro de un gesto):
 * si no está corriendo, devuelve false y se espera el próximo toque.
 */
function tocarTono(urgente) {
  if (!audioListo()) {
    esperarGesto();
    return false;
  }
  const notas = urgente ? [784, 988, 784] : [660, 880];
  const volumen = urgente ? 0.12 : 0.08;
  const paso = urgente ? 0.14 : 0.16;
  const inicio = contexto.currentTime + 0.01;
  notas.forEach((frecuencia, i) => {
    const osc = contexto.createOscillator();
    const gan = contexto.createGain();
    osc.type = urgente ? "triangle" : "sine";
    osc.frequency.value = frecuencia;
    const t = inicio + i * paso;
    // Entrada y salida con rampa: sin el "clic" de cortar la onda en seco.
    gan.gain.setValueAtTime(0.0001, t);
    gan.gain.exponentialRampToValueAtTime(volumen, t + 0.02);
    gan.gain.exponentialRampToValueAtTime(0.0001, t + paso + 0.12);
    osc.connect(gan).connect(contexto.destination);
    osc.start(t);
    osc.stop(t + paso + 0.15);
  });
  return true;
}

// Solo en desarrollo: deja ver desde la consola o una prueba en el navegador qué se detectó y si
// sonó, sin depender de oír nada.
function registrarParaPruebas(evento) {
  if (!import.meta.env.DEV) return;
  window.__avisoDeNuevas ??= [];
  window.__avisoDeNuevas.push(evento);
}

// ---------------------------------------------------------------------------------------------
// Detección de nuevas.
// ---------------------------------------------------------------------------------------------

/**
 * @param {{ visible?: () => boolean,
 *   alLlegar?: (llegadas: object[], cantidad: number) => void }} [opciones]
 *   `visible` dice si la lista está a la vista (desplegable o panel abierto): el resaltado empieza
 *   a contar desde que se ve. `alLlegar` recibe lo que llegó cuando la lista NO está a la vista
 *   (quien la tiene abierta ya lo ve llegar): ahí se muestra el toast. `cantidad` es cuántas
 *   llegaron, aunque no todas quepan en la página pedida.
 */
export function useAvisoDeNuevas({ visible = () => false, alLlegar = null } = {}) {
  const reglas = useReglasStore();
  // Ids ya vistos en esta pantalla. null = aún no hubo una consulta buena (la primera no avisa).
  let conocidos = null;
  let mayorId = -Infinity;
  /** Ids de las notificaciones nuevas que aún se resaltan. */
  const nuevas = reactive(new Set());
  /**
   * Ids que acaban de dejar de ser nuevos: mientras se desvanece el resaltado llevan su propia
   * clase, que es la que tiene la transición lenta. Así el resto del tiempo la fila no la tiene.
   */
  const apagando = reactive(new Set());
  let temporizadorApagado = null;
  /** Verdadero unos instantes cuando llega algo: la campana se mueve y el contador late. */
  const campanaAnimada = ref(false);
  let temporizadorCampana = null;
  let temporizadorResaltado = null;

  esperarGesto();

  function animarCampana() {
    clearTimeout(temporizadorCampana);
    // Si ya se estaba moviendo, se reinicia: quitar la clase un cuadro y volver a ponerla.
    campanaAnimada.value = false;
    requestAnimationFrame(() => {
      campanaAnimada.value = true;
      temporizadorCampana = setTimeout(() => (campanaAnimada.value = false), MS_CAMPANA);
    });
  }

  /** Llamarla al abrir el desplegable o el panel: desde ahí corre el tiempo del resaltado. */
  function marcarVistas() {
    if (!nuevas.size) return;
    clearTimeout(temporizadorResaltado);
    temporizadorResaltado = setTimeout(() => {
      nuevas.forEach((id) => apagando.add(id));
      nuevas.clear();
      clearTimeout(temporizadorApagado);
      temporizadorApagado = setTimeout(() => apagando.clear(), MS_APAGADO);
    }, MS_RESALTADA);
  }

  // El total de pendientes de la consulta anterior (totalItems del servidor), para contar bien
  // cuando llegan más de las que caben en la página que se pide.
  let totalAnterior = null;

  /**
   * Pasarle la lista después de cada consulta que respondió bien (no tras un error: una lista
   * vacía por falla haría que todo pareciera nuevo en la siguiente).
   *
   * @param {object[]} items La página pedida (las más recientes).
   * @param {number|null} [total] Cuántas pendientes hay en total, según el servidor.
   */
  function registrar(items, total = null) {
    const lista = Array.isArray(items) ? items : [];
    const ids = lista.map((n) => n.notificacionId);
    const subio =
      Number.isFinite(total) && Number.isFinite(totalAnterior) ? total - totalAnterior : 0;
    if (Number.isFinite(total)) totalAnterior = total;
    if (conocidos === null) {
      conocidos = new Set(ids);
      mayorId = Math.max(mayorId, ...ids.filter(Number.isFinite));
      return;
    }
    // Nueva = no vista antes y creada después que las vistas. Lo segundo evita que una
    // notificación vieja que entra a la página de 10 (porque otra se atendió) se tome por nueva.
    const llegadas = lista.filter(
      (n) =>
        !conocidos.has(n.notificacionId) &&
        (!Number.isFinite(n.notificacionId) || n.notificacionId > mayorId),
    );
    ids.forEach((id) => conocidos.add(id));
    mayorId = Math.max(mayorId, ...ids.filter(Number.isFinite));
    if (!llegadas.length) return;

    llegadas.forEach((n) => nuevas.add(n.notificacionId));
    animarCampana();
    if (visible()) marcarVistas();
    else {
      // Si toda la página es nueva, pudieron llegar más de las que caben: se cuentan por lo que
      // subió el total. Si no, la página ya las trae todas (el total puede bajar por las atendidas).
      const cantidad =
        llegadas.length === lista.length && subio > llegadas.length ? subio : llegadas.length;
      alLlegar?.(llegadas, cantidad);
    }

    // Solo cuentan para el tono las llegadas cuyo tipo suena (Configuración, aviso por aviso): las
    // demás se animan y salen en el toast, pero callan. El urgente se decide entre las que suenan,
    // para que un aviso callado no cambie el tono de otro.
    const tiposQueNoSuenan = reglas.reglas.tiposQueNoSuenan;
    const conSonido = llegadas.filter(
      (n) => !Array.isArray(tiposQueNoSuenan) || !tiposQueNoSuenan.includes(String(n.tipo)),
    );
    const urgente = conSonido.some((n) => esUrgente(n.tipo));
    const permitido =
      reglas.reglas.sonidoNotificacionesActivo && sonidoPersonal.value && conSonido.length > 0;
    const sono = permitido ? tocarTono(urgente) : false;
    registrarParaPruebas({
      ids: llegadas.map((n) => n.notificacionId),
      tipos: llegadas.map((n) => n.tipo),
      urgente,
      permitido,
      sono,
    });
  }

  onBeforeUnmount(() => {
    clearTimeout(temporizadorCampana);
    clearTimeout(temporizadorResaltado);
    clearTimeout(temporizadorApagado);
  });

  return { registrar, nuevas, apagando, campanaAnimada, marcarVistas };
}
