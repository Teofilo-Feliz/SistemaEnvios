import { ref } from "vue";
import { tramiteService } from "@/services/tramiteService";
import { useUiStore } from "@/stores/uiStore";

/**
 * El panel con el QR y el código de una entrega de Trámite en Tecnología: abrirlo, consultar cómo
 * va, volver a mostrar o generar el código de un lote y liberar una toma. Lo usan la pantalla de
 * Trámite (teléfono) y la supervisión del superadministrador (dentro del sistema).
 *
 * @param {() => Promise<void>} recargar la lista de la pantalla, tras cada cambio del lote.
 * @param {import("vue").Ref<boolean>} puedeRenovar si puede mostrar o generar de nuevo el código.
 */
export function usePanelEntregaTramite(recargar, puedeRenovar) {
  const ui = useUiStore();

  // El QR y el código del lote: los escanea (o los escribe) soporte técnico con su propia sesión.
  // La entrega solo cuenta cuando confirma; hasta entonces el lote sigue en "Por confirmar".
  const panel = ref(null);
  function mostrarPanel(
    entrega,
    { entregadoPor = "", envioIds = [], escaneadoPor = "", fechaEscaneo = "" } = {},
  ) {
    // Sin token no hay nada que escanear (respuesta inesperada): el aviso de éxito ya salió. Un
    // lote ya tomado se abre igual, para ver cómo va.
    if (!entrega?.token && !escaneadoPor) return;
    panel.value = {
      token: entrega.token ? String(entrega.token) : "",
      codigo: entrega.codigo ?? "",
      venceEn: entrega.venceEn ?? "",
      numerosEnvio: entrega.numerosEnvio ?? [],
      envioIds,
      escaneadoPor,
      fechaEscaneo,
      entregadoPor,
    };
  }

  // Lo que el panel consulta cada 5 s mientras está abierto: cómo va la entrega de ese lote.
  async function estadoDelPanel(token) {
    const ids = panel.value?.envioIds ?? [];
    if (!ids.length) return null;
    const { data } = await tramiteService.estadoEntrega(ids, token);
    return data;
  }

  // "Generar otro código" con el lote tomado: el código nuevo deja fuera a quien lo escaneó. Sin
  // token (el superadministrador ve los lotes ajenos sin él), por el envío.
  async function liberarPanel() {
    const actual = panel.value;
    if (!actual || (!actual.token && !actual.envioIds.length)) return;
    try {
      const { data } = actual.token
        ? await tramiteService.renovarEntrega(actual.token, { liberar: true })
        : await tramiteService.renovarEntregaPorEnvio(actual.envioIds[0], { liberar: true });
      // Si mientras tanto se cerró, no se vuelve a abrir.
      if (panel.value === actual)
        mostrarPanel(
          { ...data, numerosEnvio: data.numerosEnvio ?? actual.numerosEnvio },
          { entregadoPor: actual.entregadoPor, envioIds: actual.envioIds },
        );
    } catch (e) {
      // 404: ya lo confirmaron. La lista recargada dice la verdad; no se deja el panel a medias.
      if (panel.value === actual) panel.value = null;
      ui.notify(e.userMessage || "No fue posible generar un código nuevo.", "error");
    } finally {
      await recargar();
    }
  }

  // El código del panel ya no es el del lote (otro generó uno nuevo o liberó la toma), o no hay
  // ninguno a la vista. Se pide el vigente sin liberar, por el envío: el token del panel puede ser
  // el viejo, y por envío se llega al lote tal como está ahora.
  async function refrescarPanel() {
    const actual = panel.value;
    if (!actual?.envioIds.length) return;
    try {
      const { data } = await tramiteService.renovarEntregaPorEnvio(actual.envioIds[0]);
      if (panel.value === actual)
        mostrarPanel(
          { ...data, numerosEnvio: data.numerosEnvio ?? actual.numerosEnvio },
          { entregadoPor: actual.entregadoPor, envioIds: actual.envioIds },
        );
    } catch (e) {
      if (panel.value !== actual) return;
      if (e.response?.status === 409) {
        // Ya lo volvieron a tomar: se ve en Escaneado; el sondeo trae la hora.
        const nombre = /Ya lo está recibiendo (.+)\.$/.exec(e.userMessage ?? "")?.[1] ?? "";
        panel.value = { ...actual, token: "", codigo: "", escaneadoPor: nombre, fechaEscaneo: "" };
      } else {
        // 404: ya lo confirmaron (o no se puede): la lista recargada dice la verdad.
        panel.value = null;
        ui.notify(e.userMessage || "No fue posible mostrar el código.", "error");
      }
    } finally {
      await recargar();
    }
  }

  /**
   * Clave estable de un lote: el token, o el envío si se entregó antes de que hubiera QR o si es
   * un lote ajeno que el superadministrador ve sin su código.
   */
  function claveLote(lote) {
    return lote.token ?? `envio-${lote.envios[0]?.envioId}`;
  }

  // Volver a mostrar el código. Si sigue vigente el servidor devuelve el mismo; si venció (o el
  // lote es de antes del QR y no tiene), genera otro. Si hay token se renueva por él; si no (lote
  // de antes del QR, o ajeno: el servidor no le da el código al superadministrador en la lista),
  // por su envío, que renueva el lote entero y deja registrado quién lo vio.
  const renovando = ref(null);
  async function mostrarCodigo(lote) {
    if (renovando.value || !puedeRenovar.value) return;
    const envioIds = lote.envios.map((x) => x.envioId);
    // Ya lo tomaron: renovar respondería 409 (o liberaría sin querer). Se abre en Escaneado y el
    // panel consulta cómo va.
    if (lote.escaneadoPor) {
      mostrarPanel(
        {
          token: lote.token,
          venceEn: lote.venceEn,
          numerosEnvio: lote.envios.map((x) => x.numeroEnvio),
        },
        {
          entregadoPor: lote.entregadoPor ?? "",
          envioIds,
          escaneadoPor: lote.escaneadoPor,
          fechaEscaneo: lote.fechaEscaneo ?? "",
        },
      );
      return;
    }
    renovando.value = claveLote(lote);
    try {
      const { data } = lote.token
        ? await tramiteService.renovarEntrega(lote.token)
        : await tramiteService.renovarEntregaPorEnvio(lote.envios[0].envioId);
      mostrarPanel(data, { entregadoPor: lote.entregadoPor ?? "", envioIds });
    } catch (e) {
      ui.notify(e.userMessage || "No fue posible mostrar el código.", "error");
    } finally {
      renovando.value = null;
      // Un código nuevo cambia el estado del lote; si ya lo confirmaron, desaparece de la lista.
      await recargar();
    }
  }

  return {
    panel,
    mostrarPanel,
    estadoDelPanel,
    liberarPanel,
    refrescarPanel,
    claveLote,
    renovando,
    mostrarCodigo,
  };
}
