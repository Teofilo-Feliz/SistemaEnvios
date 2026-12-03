import Swal from "sweetalert2";
import { planDiaService } from "@/services/planDiaService";
import { useReglasStore } from "@/stores/reglasStore";
import { useUiStore } from "@/stores/uiStore";
import { horaRD } from "@/utils/fechas";

/** El motivo es corto: lo que Transportación lee en el aviso. Es el largo de la columna. */
export const MAX_CARACTERES_MOTIVO_EMERGENCIA = 200;

/** "Viaje de emergencia solicitado a las 3:45 p. m." para la solicitud abierta de hoy. */
export const textoSolicitudAbierta = (solicitud) =>
  `Viaje de emergencia solicitado a las ${horaRD(solicitud.fechaSolicitud)}`;

/**
 * La filial sin chofer programado hoy le pide a Transportación un viaje de emergencia. Pide el
 * motivo (mínimo de las reglas, máximo 200) y avisa el resultado. Devuelve la solicitud (nueva o
 * la que ya había hoy) o null si se canceló o falló; el error del servidor se muestra tal cual.
 */
export async function pedirViajeEmergencia(ubicacionId) {
  const { reglas } = useReglasStore();
  const ui = useUiStore();
  const minimo = reglas.minCaracteresMotivo;
  const { isConfirmed, value } = await Swal.fire({
    title: "Solicitar viaje de emergencia",
    text: "Transportación recibirá el aviso al momento. Indica el motivo.",
    input: "textarea",
    inputPlaceholder: "Ej.: equipo de caja dañado, se necesita hoy en Tecnología",
    inputAttributes: { maxlength: String(MAX_CARACTERES_MOTIVO_EMERGENCIA) },
    showCancelButton: true,
    confirmButtonText: "Solicitar viaje de emergencia",
    cancelButtonText: "Cancelar",
    reverseButtons: true,
    confirmButtonColor: "#3d5f70",
    cancelButtonColor: "#6b7c87",
    inputValidator: (v) => {
      const largo = (v ?? "").trim().length;
      if (largo < minimo) return `Escribe el motivo (mínimo ${minimo} caracteres).`;
      if (largo > MAX_CARACTERES_MOTIVO_EMERGENCIA)
        return `El motivo admite hasta ${MAX_CARACTERES_MOTIVO_EMERGENCIA} caracteres.`;
      return undefined;
    },
  });
  if (!isConfirmed) return null;
  try {
    const { data } = await planDiaService.solicitarEmergencia({
      ubicacionId: Number(ubicacionId),
      motivo: value.trim(),
    });
    ui.notify(
      data.yaExistia
        ? `Ya pediste un viaje de emergencia hoy a las ${horaRD(data.fechaSolicitud)}.`
        : "Transportación recibió tu solicitud de viaje de emergencia.",
      data.yaExistia ? "warning" : "success",
    );
    return data;
  } catch (error) {
    ui.notify(error.userMessage || "No fue posible solicitar el viaje de emergencia.", "error");
    return null;
  }
}
