/**
 * El manual de usuario vive en public/manual: es una página aparte, no una pantalla de Vue, para
 * que se pueda abrir en otra pestaña sin perder lo que el usuario estaba haciendo.
 *
 * Cada puesto ve solo su parte: el manual lee ?perfil= y filtra módulos, viajes y preguntas.
 * Global no manda perfil y lo ve completo. No es seguridad (el manual no tiene datos): lo que
 * cada uno puede hacer lo siguen decidiendo el guardián de rutas y el backend.
 */

/**
 * Súbala cuando cambie el contenido del manual, junto con la de manual.js en
 * public/manual/index.html. Hace dos cosas: evita que el navegador muestre la versión guardada,
 * y vuelve a llamar la atención sobre el librito ("El manual se actualizó").
 */
export const MANUAL_VERSION = "2026-12-04.2";

/** Perfil del sistema (auth.perfilNombre) → puesto dentro del manual. Global no está: ve todo. */
const PUESTO_DEL_PERFIL = {
  Filial: "filial",
  Chofer: "chofer",
  Transportacion: "transportacion",
  TramiteArchivo: "tramite",
  Tecnologia: "tecnologia",
};

export function urlDelManual(perfil) {
  const params = new URLSearchParams();
  const puesto = PUESTO_DEL_PERFIL[perfil];
  if (puesto) params.set("perfil", puesto);
  params.set("v", MANUAL_VERSION);
  // index.html explícito: el servidor de desarrollo no resuelve la carpeta y abriría el SPA.
  return `${import.meta.env.BASE_URL}manual/index.html?${params}`;
}
