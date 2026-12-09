import { reactive, ref } from "vue";
import { defineStore } from "pinia";
import { configuracionService } from "@/services/configuracionService";

/**
 * Las reglas de la operación que el superadministrador puede cambiar (mínimo de un motivo, topes
 * por salida y por asignación, días del historial, sonido, plan del día obligatorio, intervalo de
 * actualización de las pantallas, qué tipos de aviso suenan). Se piden al
 * entrar: las pantallas solo las usan para avisar antes de enviar, y el servidor valida siempre con
 * el valor vigente. Si la consulta falla, quedan los valores de siempre, que son también los que usa el servidor cuando
 * falta un parámetro: mejor avisar con esos que bloquear la pantalla.
 */
export const REGLAS_POR_OMISION = Object.freeze({
  minCaracteresMotivo: 3,
  maxEnviosPorSalida: 15,
  maxEquiposPorAsignacion: 50,
  sonidoNotificacionesActivo: true,
  diasHistorialPorDefecto: 7,
  planDiarioRequerido: false,
  // Cada cuántos segundos se actualizan solas las pantallas abiertas (useConsultaPeriodica).
  segActualizacionPantallas: 30,
  // Los tipos de aviso que el Global calló (sección Notificaciones, aviso por aviso). null o [] =
  // suenan todos; un tipo que no está en la lista suena, también uno nuevo que no se sembró en la
  // tabla. Siempre debajo del interruptor general.
  tiposQueNoSuenan: null,
});

/** El máximo de motivos y comentarios no es configurable: es el largo de la columna. */
export const MAX_CARACTERES_MOTIVO = 500;

// Un número entero positivo del servidor, o el de siempre si llega otra cosa.
const entero = (valor, porOmision) => (Number.isInteger(valor) && valor > 0 ? valor : porOmision);

export const useReglasStore = defineStore("reglas", () => {
  const reglas = reactive({ ...REGLAS_POR_OMISION });
  const cargadas = ref(false);
  // La consulta en curso, para compartirla. Cada una lleva un número y solo la última escribe: una
  // vieja que llega tarde (p. ej. salida antes de que el superadministrador guardara) no pisa lo
  // que trajo la nueva.
  let enCurso = null;
  let ultima = 0;
  // Ya se intentó una vez (con o sin éxito): desde entonces la navegación no espera.
  let intentada = false;

  async function consultar(numero) {
    try {
      const { data } = await configuracionService.reglas();
      if (numero !== ultima) return;
      reglas.minCaracteresMotivo = entero(
        data?.minCaracteresMotivo,
        REGLAS_POR_OMISION.minCaracteresMotivo,
      );
      reglas.maxEnviosPorSalida = entero(
        data?.maxEnviosPorSalida,
        REGLAS_POR_OMISION.maxEnviosPorSalida,
      );
      reglas.maxEquiposPorAsignacion = entero(
        data?.maxEquiposPorAsignacion,
        REGLAS_POR_OMISION.maxEquiposPorAsignacion,
      );
      reglas.diasHistorialPorDefecto = entero(
        data?.diasHistorialPorDefecto,
        REGLAS_POR_OMISION.diasHistorialPorDefecto,
      );
      // Si no llega (servidor viejo o sin el script), apagado: la filial ve a todos los choferes.
      reglas.planDiarioRequerido = data?.planDiarioRequerido === true;
      reglas.sonidoNotificacionesActivo =
        typeof data?.sonidoNotificacionesActivo === "boolean"
          ? data.sonidoNotificacionesActivo
          : REGLAS_POR_OMISION.sonidoNotificacionesActivo;
      reglas.segActualizacionPantallas = entero(
        data?.segActualizacionPantallas,
        REGLAS_POR_OMISION.segActualizacionPantallas,
      );
      // Si no llega una lista (servidor viejo, o no pudo leer la tabla de avisos), suenan todos:
      // mejor un tono de más que callar un aviso que lleva a actuar.
      reglas.tiposQueNoSuenan = Array.isArray(data?.tiposQueNoSuenan)
        ? data.tiposQueNoSuenan.map(String)
        : null;
      cargadas.value = true;
    } catch {
      // Se conservan los valores que hubiera (los de siempre si es la primera vez) y se vuelve a
      // intentar en la próxima navegación, ya en segundo plano.
    }
  }

  /** Una consulta nueva, que queda como la que está en curso. Nunca falla. */
  function pedir() {
    const numero = ++ultima;
    const promesa = consultar(numero).finally(() => {
      intentada = true;
      if (enCurso === promesa) enCurso = null;
    });
    enCurso = promesa;
    return promesa;
  }

  /**
   * Al navegar. La primera vez se espera, para que la pantalla que se abre ya use el valor
   * vigente; después se actualizan en segundo plano, sin frenar la navegación, por si el
   * superadministrador cambió algo. Varias llamadas a la vez comparten la misma consulta.
   */
  function cargar() {
    if (!intentada) return enCurso ?? pedir();
    if (!enCurso) pedir();
    return Promise.resolve();
  }

  /**
   * Las vuelve a pedir: Configuración lo llama después de que el superadministrador guarda. Siempre
   * una consulta nueva: la que estuviera en curso pudo salir antes de guardar y traer lo de antes.
   */
  function refrescar() {
    return pedir();
  }

  return { reglas, cargadas, cargar, refrescar };
});
