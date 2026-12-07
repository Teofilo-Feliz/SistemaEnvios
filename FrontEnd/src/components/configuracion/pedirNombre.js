import Swal from "sweetalert2";

/**
 * Pide un nombre nuevo (renombrar un tipo). Devuelve el nombre recortado, o null si se canceló o
 * no cambió. La validación de fondo (repetidos, largo) la hace el backend.
 */
export async function pedirNombre({ title, actual, ayuda, maximo = 100 }) {
  const { isConfirmed, value } = await Swal.fire({
    title,
    text: ayuda,
    input: "text",
    inputValue: actual,
    inputAttributes: { maxlength: String(maximo) },
    showCancelButton: true,
    confirmButtonText: "Guardar",
    cancelButtonText: "Cancelar",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#5f6e78",
    inputValidator: (v) => (!v || !v.trim() ? "Escriba el nombre." : undefined),
  });
  const nombre = value?.trim();
  return isConfirmed && nombre && nombre !== actual ? nombre : null;
}
