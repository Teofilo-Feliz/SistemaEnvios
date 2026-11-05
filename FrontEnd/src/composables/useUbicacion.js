/**
 * La ubicación del teléfono, si el chofer da permiso. Es evidencia de dónde ocurrió cada
 * entrega, nunca un requisito: si la niega, no hay GPS o tarda más de cinco segundos, la
 * operación sigue sin ella.
 *
 * @returns {Promise<{ latitud: number, longitud: number } | null>}
 */
export function obtenerUbicacion({ espera = 5000 } = {}) {
  if (!("geolocation" in navigator)) return Promise.resolve(null);
  return new Promise((resolve) => {
    const corte = setTimeout(() => resolve(null), espera + 500);
    navigator.geolocation.getCurrentPosition(
      (posicion) => {
        clearTimeout(corte);
        resolve({
          // Seis decimales: lo que guarda la base (decimal(9,6)), unos 10 cm.
          latitud: Number(posicion.coords.latitude.toFixed(6)),
          longitud: Number(posicion.coords.longitude.toFixed(6)),
        });
      },
      () => {
        clearTimeout(corte);
        resolve(null);
      },
      { enableHighAccuracy: true, timeout: espera, maximumAge: 60000 },
    );
  });
}
