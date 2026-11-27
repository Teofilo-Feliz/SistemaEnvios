/**
 * Dónde está físicamente un equipo. La ubicación guardada solo se mueve al completar la recepción
 * en el destino, así que se usa el tramo que trae el backend (EquipoResponse):
 * - en camino: lo tiene el chofer (desde que se le entrega) o el responsable privado;
 * - en Transportación: en su base, de paso;
 * - pendiente de recibir: ya llegó al destino (está ahí), falta la recepción;
 * - si no, está en su ubicación.
 *
 * Lo usan la lista de equipos y la ficha (popup y detalle), para que digan exactamente lo mismo.
 *
 * @returns {{ texto: string, detalle: string, celda: string }} texto para el titular de la ficha;
 *   detalle con quién lo lleva, en qué envío y de dónde salió; celda, versión corta para la tabla.
 */
export function dondeEstaEquipo(equipo, ubicaciones = []) {
  const ubicacion =
    ubicaciones.find((x) => x.ubicacionId === equipo.ubicacionActualId)?.nombre ||
    `Ubicación #${equipo.ubicacionActualId}`;
  const destino = equipo.destinoEnCamino;
  const envio = equipo.envioEnCamino && `Envío ${equipo.envioEnCamino}`;
  const unir = (...partes) => partes.filter(Boolean).join(" · ");

  if (equipo.pendienteDeRecibir && destino)
    return {
      texto: destino,
      detalle: unir("Llegó, pendiente de recibir", envio, `Salió de ${ubicacion}`),
      celda: `${destino} (pendiente de recibir)`,
    };
  if (equipo.enTransportacion)
    return {
      texto: "En Transportación",
      detalle: unir(destino && `Rumbo a ${destino}`, envio, `Salió de ${ubicacion}`),
      celda: destino ? `En Transportación (rumbo a ${destino})` : "En Transportación",
    };
  if (equipo.enCamino) {
    const texto = destino ? `En camino a ${destino}` : "En camino";
    return {
      texto,
      detalle: unir(
        equipo.responsableEnCamino && `Con ${equipo.responsableEnCamino}`,
        envio,
        `Salió de ${ubicacion}`,
      ),
      celda: `${texto} (salió de ${ubicacion})`,
    };
  }
  return { texto: ubicacion, detalle: "", celda: ubicacion };
}
