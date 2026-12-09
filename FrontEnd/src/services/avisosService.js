import api from "./api";

/**
 * Avisos uno por uno (sección Notificaciones de Configuración): si cada tipo se crea, qué áreas lo
 * reciben y si suena. Leer y cambiar es solo del perfil Global (lo verifica el backend). Qué tipos
 * suenan lo leen todos en las reglas (configuracionService.reglas).
 *
 * Las áreas van como códigos de rol: TECNOLOGIA, TRANSPORTACION, TRAMITE y FILIAL. GLOBAL nunca se
 * manda: el Global ve todos los avisos sin ser columna.
 */
export const avisosService = {
  listar: () => api.get("/configuracion/avisos"),
  guardar: (codigo, { activo, suena, areas }) =>
    api.put(`/configuracion/avisos/${encodeURIComponent(codigo)}`, { activo, suena, areas }),
};
