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
