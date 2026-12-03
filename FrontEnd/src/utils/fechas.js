/** Fecha y hora como la lee la gente en República Dominicana: 06/11/2026, 3:45 p. m. */
export const fechaHora = (valor) =>
  valor
    ? new Date(valor).toLocaleString("es-DO", {
        day: "2-digit",
        month: "2-digit",
        year: "numeric",
        hour: "2-digit",
        minute: "2-digit",
      })
    : "";

const ZONA_RD = "America/Santo_Domingo";
const diaRD = (fecha) => fecha.toLocaleDateString("en-CA", { timeZone: ZONA_RD });

/**
 * Cuándo, en hora de República Dominicana sin importar la zona del teléfono: "a las 3:45 p. m."
 * si es hoy, o "el 07/11 a las 3:45 p. m." si es otro día. Pensado para "Vence …".
 */
export function cuandoRD(valor) {
  if (!valor) return "";
  const fecha = new Date(valor);
  const hora = fecha.toLocaleTimeString("es-DO", {
    hour: "2-digit",
    minute: "2-digit",
    timeZone: ZONA_RD,
  });
  if (diaRD(fecha) === diaRD(new Date())) return `a las ${hora}`;
  const dia = fecha.toLocaleDateString("es-DO", {
    day: "2-digit",
    month: "2-digit",
    timeZone: ZONA_RD,
  });
  return `el ${dia} a las ${hora}`;
}

/** Cuánto hace, para quien espera: "hace un momento", "hace 25 min", "hace 1 h 20 min", "hace 3 días". */
export function haceCuanto(valor) {
  if (!valor) return "";
  const minutos = Math.max(0, Math.floor((Date.now() - new Date(valor).getTime()) / 60000));
  if (minutos < 1) return "hace un momento";
  if (minutos < 60) return `hace ${minutos} min`;
  const horas = Math.floor(minutos / 60);
  if (horas >= 48) return `hace ${Math.floor(horas / 24)} días`;
  const resto = minutos % 60;
  return resto ? `hace ${horas} h ${resto} min` : `hace ${horas} h`;
}

/** aaaa-mm-dd de hoy (o de hace `dias` días) en hora RD, para los <input type="date">. */
export const hoyRD = (dias = 0) => diaRD(new Date(Date.now() - dias * 86_400_000));

/** El día (aaaa-mm-dd, hora RD) de un instante que llega en UTC. */
export const diaDeRD = (valor) => diaRD(new Date(valor));

/** La hora de un instante en hora RD: "3:45 p. m.". */
export const horaRD = (valor) =>
  new Date(valor).toLocaleTimeString("es-DO", {
    hour: "2-digit",
    minute: "2-digit",
    timeZone: ZONA_RD,
  });

/**
 * Un día aaaa-mm-dd (ya en hora RD) para leer: "Martes" y "3 de diciembre de 2026". Se arma como
 * fecha local para no correrlo de día.
 */
export function partesDelDia(valor) {
  const [a, m, d] = String(valor).split("-").map(Number);
  const fecha = new Date(a, m - 1, d);
  const semana = fecha.toLocaleDateString("es-DO", { weekday: "long" });
  return {
    semana: semana.charAt(0).toUpperCase() + semana.slice(1),
    fecha: fecha.toLocaleDateString("es-DO", { day: "numeric", month: "long", year: "numeric" }),
  };
}
