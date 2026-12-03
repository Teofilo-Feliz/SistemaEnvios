import { planDiaService } from "@/services/planDiaService";
import { useReglasStore } from "@/stores/reglasStore";
import { confirmAction } from "@/utils/confirm";

/**
 * Transportación entregando a un chofer sin plan hoy (con PLAN_DIARIO_REQUERIDO encendido): avisa y
 * deja continuar, nunca bloquea. El envío sale igual, solo que sin vehículo registrado.
 *
 * `choferesHoy` ya trae solo a los que salen hoy con vehículo y no han terminado su ruta. Si la
 * consulta falla, se deja continuar: mejor no avisar que frenar la entrega.
 */
export function useAvisoSinPlan() {
  const reglas = useReglasStore().reglas;

  /** true: seguir con la entrega; false: el usuario la canceló en el aviso. */
  async function confirmarSinPlan(chofer) {
    if (!reglas.planDiarioRequerido || !chofer) return true;
    try {
      const { data } = await planDiaService.choferesHoy();
      if ((data ?? []).some((x) => x.choferInternoId === chofer.choferInternoId)) return true;
    } catch {
      return true;
    }
    // `text` de SweetAlert se pinta como texto, no como HTML: el nombre no necesita escaparse.
    return confirmAction({
      title: "Chofer sin plan para hoy",
      text: `${chofer.nombreCompleto} no tiene plan para hoy: el envío saldrá sin vehículo registrado.`,
      confirmText: "Continuar",
      icon: "warning",
    });
  }

  return { confirmarSinPlan };
}
