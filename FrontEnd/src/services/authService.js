import { UserManager, WebStorageStateStore } from "oidc-client-ts";

const authority = import.meta.env.VITE_AUTH_AUTHORITY || "";
const settings = {
  // sessionStorage y no localStorage: el token muere al cerrar la pestaña y no queda escrito
  // en disco para el siguiente que use la máquina. El SSO de AuthManager vuelve a emitirlo por
  // cookie, así que abrir otra pestaña no obliga a escribir credenciales de nuevo.
  userStore: new WebStorageStateStore({ store: window.sessionStorage }),
  stateStore: new WebStorageStateStore({ store: window.sessionStorage }),
  authority,
  client_id: import.meta.env.VITE_AUTH_CLIENT_ID || "",
  redirect_uri: `${window.location.origin}/callback`,
  post_logout_redirect_uri: `${window.location.origin}/signed-out`,
  response_type: import.meta.env.VITE_AUTH_RESPONSE_TYPE || "code",
  scope: import.meta.env.VITE_AUTH_SCOPES || "openid profile roles",
  loadUserInfo: true,
  automaticSilentRenew: true,
  silent_redirect_uri: `${window.location.origin}/silent-renew`,
  monitorSession: false,
  includeIdTokenInSilentRenew: true,
  // Sin metadata a mano: al declararla, oidc-client-ts omite el discovery, y el bloque que
  // había no incluía issuer ni jwks_uri — sin ellos no se puede validar la firma del id_token.
  // El servidor publica los mismos cuatro endpoints en su .well-known, más esos dos.
};
export const userManager = authority && settings.client_id ? new UserManager(settings) : null;
export const isOidcConfigured = Boolean(userManager);

// Cierre de sesion sin id_token_hint.
//
// oidc-client-ts adjunta el id_token del usuario almacenado como id_token_hint. Si ese token
// no fue emitido para este cliente, OpenIddict rechaza el logout con ID2141 ("The client
// application is not allowed to use the specified identity token hint") y el usuario queda en
// una pagina de error, con la sesion local todavia abierta.
//
// Quitando el usuario antes del redirect no se envia hint, y client_id le da al servidor lo
// que necesita para validar el post_logout_redirect_uri. El orden importa: si el servidor
// rechazara igual, la sesion local ya quedo cerrada en vez de a medias.
async function signoutRedirect() {
  if (!userManager) return;
  await userManager.removeUser().catch(() => {});
  return userManager.signoutRedirect({
    extraQueryParams: { client_id: settings.client_id },
  });
}

export const RUTA_AUTH_NO_DISPONIBLE = "/servicio-no-disponible";

/**
 * Solo rutas internas ("/envios/12"): el valor llega por la URL y, sin esto, cualquiera podría
 * armar un enlace que tras "Reintentar" mande al usuario a otro sitio ("//otro.com").
 */
export function rutaDeVueltaSegura(valor) {
  const ruta = typeof valor === "string" ? valor : "";
  if (!ruta.startsWith("/") || ruta.startsWith("//") || ruta.startsWith("/\\")) return "/";
  return ruta.startsWith(RUTA_AUTH_NO_DISPONIBLE) ? "/" : ruta;
}

/**
 * Redirección al login de AuthManager. Antes de redirigir, oidc-client-ts descarga la
 * configuración del servidor (.well-known); si AuthManager está caído esa descarga falla y la
 * excepción dejaba el navegador en blanco. Todas las vías al login pasan por aquí —el guard, un
 * 401 del API, la pantalla de login, la vuelta del logout—, así que es aquí donde se lleva al
 * usuario a una pantalla que le explica qué pasa en vez de dejarlo sin nada.
 */
async function signinRedirect(options) {
  if (!userManager) return;
  try {
    await userManager.signinRedirect(options);
  } catch (error) {
    console.error("No fue posible contactar el servicio de inicio de sesión (AuthManager).", error);
    const volver = rutaDeVueltaSegura(
      options?.state?.returnUrl ?? window.location.pathname + window.location.search,
    );
    window.location.replace(`${RUTA_AUTH_NO_DISPONIBLE}?volver=${encodeURIComponent(volver)}`);
    // La página se está reemplazando: que quien llamó no siga como si nada.
    await new Promise(() => {});
  }
}

export const authService = {
  signinRedirect,
  signinCallback: () => userManager?.signinRedirectCallback(),
  signinSilentCallback: () => userManager?.signinSilentCallback(),
  signoutRedirect,
};
