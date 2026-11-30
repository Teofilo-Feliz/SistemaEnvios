/**
 * ¿Está el equipo físicamente en Tecnología y quieto? Es la condición para asignarlo, quitarlo
 * de la filial o descartarlo: la misma regla del backend (soloEnTecnologia). Lo usan la lista
 * de equipos y la ficha, para que ofrezcan exactamente lo mismo. Si algo cambió entre tanto, el
 * backend lo rechaza y su mensaje se muestra tal cual.
 *
 * La API manda el tipo de ubicación como texto (JsonStringEnumConverter); se acepta también el
 * número (2 = Tecnología).
 */
export function esUbicacionTecnologia(ubicacion) {
  return ubicacion?.tipo === 2 || ubicacion?.tipo === "Tecnologia";
}

export function equipoEnTecnologia(equipo, ubicaciones = []) {
  if (!equipo) return false;
  if (equipo.enCamino || equipo.enTransportacion || equipo.pendienteDeRecibir) return false;
  const ubicacion = ubicaciones.find((u) => u.ubicacionId === equipo.ubicacionActualId);
  return esUbicacionTecnologia(ubicacion);
}
