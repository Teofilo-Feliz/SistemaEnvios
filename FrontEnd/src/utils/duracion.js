/**
 * Duraciones guardadas en minutos (vencimiento de los códigos QR), escritas como las lee una
 * persona: "30 min", "2 h", "1 día", "1 día 6 h". Mismo formato que VigenciaCodigo.Texto en el
 * servidor, para que la pantalla y los avisos digan lo mismo.
 */
const MIN_POR_HORA = 60;
const MIN_POR_DIA = 1440;

export function textoMinutos(minutos) {
  const total = Number(minutos);
  if (!Number.isFinite(total) || total < 0) return "";
  if (total === 0) return "0 min";
  const dias = Math.floor(total / MIN_POR_DIA);
  const horas = Math.floor((total % MIN_POR_DIA) / MIN_POR_HORA);
  const min = total % MIN_POR_HORA;
  const partes = [];
  if (dias) partes.push(dias === 1 ? "1 día" : `${dias} días`);
  if (horas) partes.push(`${horas} h`);
  if (min) partes.push(`${min} min`);
  return partes.join(" ");
}

/** Las unidades que se ofrecen al elegir un tiempo; el valor se guarda siempre en minutos. */
export const UNIDADES_DURACION = [
  { clave: "min", texto: "minutos", factor: 1 },
  { clave: "h", texto: "horas", factor: MIN_POR_HORA },
  { clave: "d", texto: "días", factor: MIN_POR_DIA },
];

/** La unidad más grande que expresa el valor exacto: 1440 → 1 día, 120 → 2 h, 90 → 90 min. */
export function enUnidad(minutos) {
  const total = Number(minutos);
  const unidad =
    [...UNIDADES_DURACION].reverse().find((u) => total > 0 && total % u.factor === 0) ??
    UNIDADES_DURACION[0];
  return { cantidad: total / unidad.factor, unidad: unidad.clave };
}

/** "1440 minutos" (como lo guarda el historial) → "1 día". Si no es ese formato, tal cual. */
export function textoValorEnMinutos(valor) {
  const m = /^\s*(\d+)\s*minutos?\s*$/i.exec(String(valor ?? ""));
  return m ? textoMinutos(Number(m[1])) : valor;
}
