const ICONO = "data:image/webp;base64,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", TEXTO = "data:image/png;base64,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";

/* Íconos (trazos de la misma familia que usa el sistema: lucide). */
const I = {
  filial:'<path d="M6 22V4a2 2 0 0 1 2-2h8a2 2 0 0 1 2 2v18Z"/><path d="M6 12H4a2 2 0 0 0-2 2v6a2 2 0 0 0 2 2h2"/><path d="M18 9h2a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2h-2"/><path d="M10 6h4"/><path d="M10 10h4"/><path d="M10 14h4"/><path d="M10 18h4"/>',
  chofer:'<path d="M14 18V6a2 2 0 0 0-2-2H4a2 2 0 0 0-2 2v11a1 1 0 0 0 1 1h2"/><path d="M15 18H9"/><path d="M19 18h2a1 1 0 0 0 1-1v-3.65a1 1 0 0 0-.22-.624l-3.48-4.35A1 1 0 0 0 17.52 8H14"/><circle cx="17" cy="18" r="2"/><circle cx="7" cy="18" r="2"/>',
  transportacion:'<path d="M22 8.35V20a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V8.35A2 2 0 0 1 3.26 6.5l8-3.2a2 2 0 0 1 1.48 0l8 3.2A2 2 0 0 1 22 8.35Z"/><path d="M6 18h12"/><path d="M6 14h12"/><rect width="12" height="12" x="6" y="10"/>',
  tramite:'<rect width="20" height="5" x="2" y="3" rx="1"/><path d="M4 8v11a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8"/><path d="M10 12h4"/>',
  tecnologia:'<rect width="20" height="14" x="2" y="3" rx="2"/><line x1="8" x2="16" y1="21" y2="21"/><line x1="12" x2="12" y1="17" y2="21"/>',
  admin:'<path d="M20 13c0 5-3.5 7.5-7.66 8.95a1 1 0 0 1-.67-.01C7.5 20.5 4 18 4 13V6a1 1 0 0 1 1-1c2 0 4.5-1.2 6.24-2.72a1.17 1.17 0 0 1 1.52 0C14.51 3.81 17 5 19 5a1 1 0 0 1 1 1z"/><path d="m9 12 2 2 4-4"/>',
  privado:'<path d="M19 17h2c.6 0 1-.4 1-1v-3c0-.9-.7-1.7-1.5-1.9C18.7 10.6 16 10 16 10s-1.3-1.4-2.2-2.3c-.5-.4-1.1-.7-1.8-.7H5c-.6 0-1.1.4-1.4.9l-1.4 2.9A3.7 3.7 0 0 0 2 12v4c0 .6.4 1 1 1h2"/><circle cx="7" cy="17" r="2"/><path d="M9 17h6"/><circle cx="17" cy="17" r="2"/>',
  envios:'<path d="M2.97 12.92A2 2 0 0 0 2 14.63v3.24a2 2 0 0 0 .97 1.71l3 1.8a2 2 0 0 0 2.06 0L12 19v-5.5l-5-3-4.03 2.42Z"/><path d="m7 16.5-4.74-2.85"/><path d="m7 16.5 5-3"/><path d="M7 16.5v5.17"/><path d="M12 13.5V19l3.97 2.38a2 2 0 0 0 2.06 0l3-1.8a2 2 0 0 0 .97-1.71v-3.24a2 2 0 0 0-.97-1.71L17 10.5l-5 3Z"/><path d="m17 16.5-5-3"/><path d="m17 16.5 4.74-2.85"/><path d="M17 16.5v5.17"/><path d="M7.97 4.42A2 2 0 0 0 7 6.13v4.37l5 3 5-3V6.13a2 2 0 0 0-.97-1.71l-3-1.8a2 2 0 0 0-2.06 0l-3 1.8Z"/><path d="M12 8 7.26 5.15"/><path d="m12 8 4.74-2.85"/><path d="M12 13.5V8"/>',
  equipos:'<rect width="14" height="8" x="5" y="2" rx="2"/><rect width="20" height="8" x="2" y="14" rx="2"/><path d="M6 18h2"/><path d="M12 18h6"/>',
  custodia:'<path d="M20 13c0 5-3.5 7.5-7.66 8.95a1 1 0 0 1-.67-.01C7.5 20.5 4 18 4 13V6a1 1 0 0 1 1-1c2 0 4.5-1.2 6.24-2.72a1.17 1.17 0 0 1 1.52 0C14.51 3.81 17 5 19 5a1 1 0 0 1 1 1z"/>',
  dashboard:'<rect width="7" height="9" x="3" y="3" rx="1"/><rect width="7" height="5" x="14" y="3" rx="1"/><rect width="7" height="9" x="14" y="12" rx="1"/><rect width="7" height="5" x="3" y="16" rx="1"/>',
  catalogos:'<path d="M4 19.5v-15A2.5 2.5 0 0 1 6.5 2H19a1 1 0 0 1 1 1v18a1 1 0 0 1-1 1H6.5a1 1 0 0 1 0-5H20"/>',
  config:'<path d="M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2z"/><circle cx="12" cy="12" r="3"/>',
  entrar:'<path d="M15 3h4a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-4"/><polyline points="10 17 15 12 10 7"/><line x1="15" x2="3" y1="12" y2="12"/>',
  campana:'<path d="M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9"/><path d="M10.3 21a1.94 1.94 0 0 0 3.4 0"/>',
  qr:'<rect width="5" height="5" x="3" y="3" rx="1"/><rect width="5" height="5" x="16" y="3" rx="1"/><rect width="5" height="5" x="3" y="16" rx="1"/><path d="M21 16h-3a2 2 0 0 0-2 2v3"/><path d="M21 21v.01"/><path d="M12 7v3a2 2 0 0 1-2 2H7"/><path d="M3 12h.01"/><path d="M12 3h.01"/><path d="M12 16v.01"/><path d="M16 12h1"/><path d="M21 12v.01"/><path d="M12 21v-1"/>',
  menu:'<line x1="4" x2="20" y1="12" y2="12"/><line x1="4" x2="20" y1="6" y2="6"/><line x1="4" x2="20" y1="18" y2="18"/>',
  mano:'<path d="M18 11V6a2 2 0 0 0-2-2a2 2 0 0 0-2 2"/><path d="M14 10V4a2 2 0 0 0-2-2a2 2 0 0 0-2 2v2"/><path d="M10 10.5V6a2 2 0 0 0-2-2a2 2 0 0 0-2 2v8"/><path d="M18 8a2 2 0 1 1 4 0v6a8 8 0 0 1-8 8h-2c-2.8 0-4.5-.86-5.99-2.34l-3.6-3.6a2 2 0 0 1 2.83-2.82L7 15"/>',
  reloj:'<circle cx="12" cy="12" r="10"/><polyline points="12 6 12 12 16 14"/>',
  flecha:'<path d="m6 9 6 6 6-6"/>'
};
const svg = (k, s = 26) => `<svg width="${s}" height="${s}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${I[k]}</svg>`;

/* ---------- Estados del sistema (mismas etiquetas y tonos que utils/status.js) ---------- */
const ESTADOS = {
  EN_FILIAL:{t:"En filial",c:"neutral",d:"El envío está creado y los equipos siguen en la filial.",q:"la filial."},
  ENTREGADO_CHOFER:{t:"Entregado a chofer",c:"warning",d:"Se mostró el QR al chofer y falta que lo escanee y confirme los equipos.",q:"quien entregó, hasta que el chofer confirme."},
  RECIBIDO_CHOFER:{t:"Recibido por chofer",c:"info",d:"El chofer confirmó que tiene los equipos. Pasa enseguida a En tránsito.",q:"el chofer."},
  DESPACHADO_TRANSPORTE_PRIVADO:{t:"Despachado por transporte privado",c:"info",d:"La filial lo entregó a una persona autorizada. Pasa enseguida a En tránsito.",q:"la persona que lo lleva."},
  EN_TRANSITO:{t:"En tránsito",c:"primary",d:"Los equipos van en camino con el chofer o con el transporte privado.",q:"el chofer o la persona que lo lleva."},
  INCIDENCIA_TRANSPORTACION:{t:"En camino con incidencia",c:"danger",d:"Hubo un problema en el camino (avería, accidente, faltante…). Transportación decide si sigue el mismo chofer o lo cambia.",q:"el chofer, hasta que Transportación decida."},
  PENDIENTE_RECEPCION_TRANSPORTACION:{t:"Por confirmar en Transportación",c:"warning",d:"El chofer dejó los equipos en la sede y muestra su código. Transportación debe revisarlos y confirmar.",q:"el chofer, hasta que Transportación confirme."},
  RECIBIDO_TRANSPORTACION:{t:"Recibido por transportación",c:"success",d:"Transportación confirmó que lo recibió. Trámite y Archivo recibe el aviso para recogerlo.",q:"Transportación."},
  RECIBIDO_TRAMITE_ARCHIVO:{t:"Recibido por Trámite y Archivo",c:"info",d:"Trámite y Archivo lo recogió en Transportación y lo lleva a Tecnología.",q:"la persona de Trámite y Archivo que lo recogió."},
  ENTREGADO_TECNOLOGIA:{t:"Entregado a Tecnología, por confirmar",c:"warning",d:"Trámite y Archivo lo dejó en Tecnología y muestra su código. Tecnología debe revisarlo y confirmar.",q:"Trámite y Archivo, hasta que Tecnología confirme."},
  ESPERA_TECNOLOGIA:{t:"En espera de tecnología",c:"warning",d:"Llegó a la sede sin chofer a cargo y está listo para que Tecnología lo retire.",q:"Transportación."},
  EN_REVISION:{t:"En proceso de revisión",c:"primary",d:"Tecnología lo retiró y lo está verificando equipo por equipo.",q:"Tecnología."},
  RECIBIDO_TECNOLOGIA:{t:"Recibido por tecnología",c:"success",d:"Tecnología recibió todos los equipos bien. Es un estado final.",q:"Tecnología."},
  RECIBIDO_TECNOLOGIA_INCIDENCIA:{t:"Recibido por Tecnología con incidencia",c:"danger",d:"Tecnología lo recibió, pero algún equipo llegó incompleto, dañado o faltó. El envío se cierra; el caso del equipo sigue abierto.",q:"Tecnología."},
  PREPARACION_TECNOLOGIA:{t:"En preparación de tecnología",c:"neutral",d:"Tecnología armó un envío de vuelta a una filial y aún no lo entrega a Transportación.",q:"Tecnología."},
  DESPACHADO_TECNOLOGIA:{t:"Entregado a transportación",c:"info",d:"Tecnología entregó el envío de vuelta a Transportación. Pasa enseguida a Espera asignación de chofer.",q:"Transportación."},
  EN_TRANSPORTACION:{t:"Espera asignación de chofer",c:"warning",d:"Transportación tiene el envío y debe asignarle un chofer.",q:"Transportación."},
  PENDIENTE_RECEPCION_FILIAL:{t:"Entregado en filial, por verificar",c:"warning",d:"El chofer lo dejó en la filial y muestra su código. La filial debe revisar los equipos y confirmar.",q:"el chofer, hasta que la filial confirme."},
  RECIBIDO_FILIAL:{t:"Recibido en filial",c:"success",d:"La filial recibió todos los equipos bien. Fin del viaje.",q:"la filial."},
  RECIBIDO_FILIAL_INCIDENCIA:{t:"Recibido en filial con incidencia",c:"danger",d:"La filial lo recibió, pero algún equipo llegó incompleto, dañado o faltó. Necesita seguimiento.",q:"la filial."},
  CERRADO:{t:"Cerrado",c:"success",d:"El envío terminó y no admite cambios.",q:"nadie: está cerrado."}
};
const chip = (k) => `<span class="chip tone-${ESTADOS[k].c}"><i></i>${ESTADOS[k].t}</span>`;
const mkchip = (k) => `<span class="mk-chip tone-${ESTADOS[k].c}">${ESTADOS[k].t}</span>`;
/* Tiempo en la etapa (Configuración > Tiempos por etapa): "Atención · 5 h" en ámbar, "Atrasado · 2 d" en rojo. */
const semaforo = (t, atrasado, p) => `<span class="mk-chip tone-${atrasado?"danger":"warning"}"${p?` data-p="${p}"`:""}>${t}</span>`;

/* ---------- Ayudantes de las pantallas de ejemplo ---------- */
function qr(seed){
  let s = seed, out = "";
  const rnd = () => (s = (s*9301+49297)%233280)/233280;
  const finder = (x,y)=>{ for(const [fx,fy] of [[0,0],[14,0],[0,14]]){ const dx=x-fx, dy=y-fy; if(dx>=0&&dx<7&&dy>=0&&dy<7){ return (dx===0||dx===6||dy===0||dy===6||(dx>=2&&dx<=4&&dy>=2&&dy<=4)); } if(dx>=-1&&dx<8&&dy>=-1&&dy<8) return false;} return null; };
  for(let y=0;y<21;y++) for(let x=0;x<21;x++){ const f=finder(x,y); const on = f===null ? rnd()>.52 : f; out += `<i${on?"":' class="b"'}></i>`; }
  return `<div class="mk-qr">${out}</div>`;
}
/* El menú lateral que ve cada puesto (config/menu.js). */
const MENU = {
  filial:[["Dashboard"],["Filial",1],["Crear envío"],["Mis envíos"],["Recibir envíos"],["Mis equipos"]],
  transportacion:[["Dashboard"],["Transportación",1],["Recepción del chofer"],["Envíos en ruta"],["Asignar chofer a envíos"],["Transporte"],["Choferes"],["Plan del día"],["Vista del chofer"],["Historial de los choferes"],["Custodia",1],["Monitor de custodia"]],
  tecnologia:[["Equipos",1],["Tecnología",1],["Notificaciones"],["Nuevo envío a filial"],["Por recibir"],["En revisión"],["Revisados"],["Equipos en Tecnología"],["Incidencias"],["Custodia",1]],
  equipos:[["Dashboard"],["Envíos",1],["Equipos",1],["Todos los equipos"],["Registrar equipo"],["Descarte de equipos"],["Tecnología",1],["Custodia",1]],
  envios:[["Dashboard"],["Envíos",1],["Todos los envíos"],["Crear envío"],["Equipos",1],["Transportación",1],["Tecnología",1]],
  admin:[["Dashboard"],["Envíos",1],["Equipos",1],["Transportación",1],["Tecnología",1],["Custodia",1],["Monitor de custodia"],["Trámite y Archivo",1],["Catálogos",1],["Filiales"],["Administración",1],["Configuración"]]
};
function web(menu, activo, cuerpo){
  const items = MENU[menu].map(([t,g]) => `<span class="${g?"grupo":""}${t===activo?" on":""}">${t}</span>`).join("");
  return `<div class="mock mock-web" aria-hidden="true"><div class="mk-side"><div class="mk-logo"><img src="${ICONO}" alt=""></div><span class="mk-buscar-menu">⌕ Buscar en el menú…</span>${items}</div><div class="mk-main">${cuerpo}</div></div>`;
}
function tel(cuerpo, nombre="Ramón M."){
  return `<div class="mock mock-tel" aria-hidden="true"><div class="mk-tel-barra"><span class="mk-logo"><img src="${ICONO}" alt=""></span><img class="txt" src="${TEXTO}" alt=""><span>${nombre}</span></div><div class="mk-tel-cuerpo">${cuerpo}</div></div>`;
}
const campo = (l, v, p) => `<div class="mk-campo"${p?` data-p="${p}"`:""}>${l}<div>${v}</div></div>`;
const btn = (t, p, cls="") => `<span class="mk-btn ${cls}"${p?` data-p="${p}"`:""}>${t}</span>`;
const equipo = (si, tipo, det, p) => `<div class="mk-equipo${si?" si":""}"${p?` data-p="${p}"`:""}><span class="ic">${si?"✓":""}</span><div><b>${tipo}</b><small>${det}</small></div></div>`;
const kpi = (t, n, p) => `<div class="mk-kpi"${p?` data-p="${p}"`:""}><small>${t}</small><b>${n}</b></div>`;
const seg = (sel, p) => `<div class="mk-seg"${p?` data-p="${p}"`:""}>${["Recibido","Incompleto","Dañado","Falta"].map(o=>`<span class="${o===sel?(o==="Recibido"?"on":"mal"):""}">${o}</span>`).join("")}</div>`;
const fila = (cols, celdas, p) => `<div${p?` data-p="${p}"`:""}>${celdas.join("")}</div>`;
/* Tarjetas como en la app. tono = [color, fondo suave, color del texto del círculo]. */
const TONO = { azul:null, oscuro:["#324f5d","#dde6eb"], rojo:["#cf4c55","#fdecea"], ambar:["#9a5b00","#fff3dc"], gris:["#58677d","#edf1f5"],
  blanco:["#dfe4e8","#f7f8f9","var(--ink)"], azulv:["#2e6db4","#e2ecf6"], rojov:["#c0392b","#f8e5e3"] };
const tarjeta = (tono, circ, titulo, sub, cuerpo, p) => `<div class="mk-tarjeta"${tono?` style="--t:${tono[0]};--ts:${tono[1]}${tono[2]?`;--tt:${tono[2]}`:""}"`:""}${p?` data-p="${p}"`:""}><div class="mk-cab"><span class="mk-circ">${circ}</span><span><b>${titulo}</b><small>${sub}</small></span></div>${cuerpo}</div>`;
const fichas = (lista) => `<div class="mk-fichas">${lista.map(([t,em])=>`<span class="mk-ficha${em?" em":""}">${em?"⚠ ":""}${t}</span>`).join("")}</div>`;
const filtros = (lista, p) => `<div class="mk-filtros"${p?` data-p="${p}"`:""}>${lista.map(([t,cls])=>`<span class="${cls||""}">${t}</span>`).join("")}</div>`;
const buscador = (t) => `<span class="mk-buscar">${t}</span>`;
const tabla = (cols, cab, filas, p) => `<div class="mk-tabla" style="--cols:${cols}"${p?` data-p="${p}"`:""}><div>${cab.map(c=>`<span>${c}</span>`).join("")}</div>${filas.join("")}</div>`;
const panelCodigo = (titulo, seed, codigo, p1, p2) => `<div class="mk-card" style="align-items:center;text-align:center"><b>${titulo}</b><div${p1?` data-p="${p1}"`:""}>${qr(seed)}</div><div class="mk-codigo"${p2?` data-p="${p2}"`:""}>${codigo}</div><small style="color:var(--muted)">Vence en 30 min</small></div>`;

/* Pantalla de verificación equipo por equipo (Transportación, filial y Tecnología la comparten). */
function verificacion(menu, activo, titulo, quien, p){
  return web(menu, activo, `<div class="mk-h">${titulo}</div>
    <div class="mk-fila">${campo(quien,"Alexander Matos")}${campo("Cómo se recibe","QR del chofer")}</div>
    <div class="mk-aviso info">Todo empieza como Recibido. Cambia solo lo que no llegó bien.</div>
    <div class="mk-card"><b>ENV-2026-12-001032 · Santiago</b>
      <div class="mk-fila"><span>Laptop · Serial 7H2K91</span>${seg("Recibido",p[0])}</div>
      <div class="mk-fila"><span>Monitor · Serial CN4421</span>${seg("Incompleto")}</div>
      ${campo("¿Qué le falta?","El cable de corriente",p[1])}</div>
    <div class="mk-fila" style="justify-content:space-between"><span style="color:var(--muted)">2 equipos · 1 con problema</span>${btn("Confirmar recepción (1 envío)",p[2],"accion")}</div>`);
}

/* ---------- 1. Antes de empezar ---------- */
const BASICOS = [
  {i:"entrar", t:"Entrar al sistema", p:"Abre LogiTrack en el navegador. Te lleva al portal de la institución (AuthManager): entra con tu usuario y contraseña de siempre.",
   l:["Al entrar, el sistema te lleva directo a la pantalla de tu puesto.","Si ves <q>Acceso no autorizado</q>, tu usuario no tiene un puesto asignado en LogiTrack: pídeselo a Tecnología.","Para salir, toca tu nombre arriba a la derecha y luego <q>Cerrar sesión</q>."]},
  {i:"menu", t:"El menú y la pantalla", p:"A la izquierda está el menú con los módulos de tu puesto; cada opción tiene su ícono. Arriba, la miga de pan dice en qué módulo y pantalla estás.",
   l:["Toca el nombre de un módulo para abrir o cerrar sus pantallas.","Arriba del menú está <q>Buscar en el menú…</q>: escribe parte del nombre, por ejemplo <q>recepcion</q>, y el menú muestra solo lo que coincide. <q>Enter</q> abre la primera opción.","El botón <q>Volver</q>, arriba junto a la miga de pan, te regresa a la pantalla anterior.","Toca el logo de Rehabilitación, arriba del menú, para volver a la pantalla de inicio de tu puesto.","Los botones <b>verdes</b> son el paso que toca: entregar, recibir, confirmar o guardar el envío. Laten suavemente para que los encuentres.","El botón de tres rayas oculta el menú para ganar espacio.","Chofer y Trámite y Archivo usan una pantalla de teléfono sin menú: todo está en una sola columna."]},
  {i:"campana", t:"Avisos y notificaciones", p:"La campana de arriba cuenta tus avisos pendientes que aún no abriste. Cuando llega uno nuevo, la campana se mueve y aparece un mensaje en la esquina.",
   l:["Toca un aviso para ir directo a la pantalla donde se atiende. Cada uno dice hace cuánto llegó, por ejemplo <q>hace 5 min</q>.","Un aviso que abres sale de tu campana, solo de la tuya: tus compañeros lo siguen viendo hasta que lo abran. Sigue en <q>Ver todas</q>, marcado <q>Leída</q>. Si nadie lo abre, sale solo cuando se resuelve lo que pide.","<q>Marcar todas como leídas</q>, abajo en la campana junto a <q>Ver todas</q>, la deja vacía de un toque. Pide confirmación.","La campana muestra 10 avisos; baja en la lista para que lleguen más, o pulsa <q>Ver más</q>. Arriba dice cuántos llevas vistos de cuántos hay.","<q>Ver todas</q> abre la lista completa en Notificaciones.","Los avisos urgentes salen en rojo, no se cierran solos y suenan con un tono distinto.","Qué avisos llegan a cada área y cuáles suenan lo decide el administrador en Configuración. Si un aviso llega sin tono, es porque ese tipo está configurado sin sonido.","Las pantallas se actualizan solas cada pocos segundos (30 si el administrador no lo cambió): no hace falta recargar la página."]},
  {i:"qr", t:"QR y código corto", p:"Cuando un envío pasa de unas manos a otras, quien entrega muestra un QR en su teléfono y quien recibe lo escanea. Debajo del QR hay un código corto de 6 letras y números.",
   l:["Si la cámara no lo lee, escribe el código corto.","El QR es de un solo uso: el primero que lo escanea toma la entrega.","Los códigos vencen. Si vence, quien entrega genera uno nuevo."]},
  {i:"mano", t:"Quién responde por los equipos", p:"La regla de oro del sistema: <b>quien entrega sigue respondiendo por los equipos hasta que quien recibe confirme en el sistema</b>.",
   l:["No sueltes equipos hasta ver la confirmación en tu pantalla.","Confirma solo lo que de verdad tienes delante: desde ese momento respondes tú.","Si algo no llegó bien, márcalo al recibir. Así queda claro en qué tramo pasó."]},
  {i:"config", t:"Sonido y preferencias", p:"Toca tu nombre arriba a la derecha y entra a <q>Preferencias</q>.",
   l:["<q>Sonido de notificaciones</q> enciende o apaga el tono en este dispositivo.","<q>Probar</q> te deja oír cómo suena.","Si dice que el sonido está desactivado para todo el sistema, lo apagó el administrador."]},
  {i:"reloj", t:"Alertas, días laborables y atrasos", p:"Las alertas que se miden en <b>horas</b> (recepción en la filial, recogida y traslado de Trámite y Archivo) cuentan solo los <b>días laborables</b>: los domingos y los feriados no suman.",
   l:["Por ejemplo, si una alerta sale a las 24 horas y el envío llegó el sábado a las 10 de la mañana, el domingo no cuenta: la alerta sale el lunes a las 10 y no el domingo.","Las alertas en minutos (escaneo, confirmación en la sede o en Tecnología, códigos que vencen) siguen con la hora del reloj.","En algunas listas y tarjetas un envío puede llevar la etiqueta <q>Atención · 5 h</q> (ámbar) o <q>Atrasado · 2 d</q> (rojo): lleva ese tiempo en el mismo paso y conviene moverlo. Si no ves etiqueta, va a tiempo.","Qué días son laborables, los feriados y los tiempos de cada paso los fija el administrador en Configuración."]}
];

/* ---------- 2. Perfiles (config/modulos.js) ---------- */
const PERFILES = [
  {id:"filial", n:"Filial", i:"filial", s:"Encargado o administrador de una filial.",
   d:"Envía a Tecnología los equipos que necesitan revisión y recibe los que vuelven. Solo ve los envíos y equipos de su filial.",
   entra:"Mi filial (su tablero)", disp:"Computadora o teléfono", mods:["filial","envios"]},
  {id:"chofer", n:"Chofer", i:"chofer", s:"Chofer de la flota de Transportación.",
   d:"Usa LogiTrack desde el teléfono. No tiene menú: ve solo los envíos que tiene asignados, los confirma con QR y muestra su código al entregar.",
   entra:"Mis envíos (pantalla de teléfono)", disp:"Teléfono", mods:["chofer"]},
  {id:"transportacion", n:"Transportación", i:"transportacion", s:"Encargado de transportación y su equipo.",
   d:"Recibe en la sede lo que traen los choferes, asigna choferes a los envíos que vuelven a las filiales, planifica el día y atiende los problemas en ruta.",
   entra:"Dashboard de Transportación", disp:"Computadora y teléfono (para escanear)", mods:["transportacion","custodia"]},
  {id:"tramite", n:"Trámite y Archivo", i:"tramite", s:"Personal que lleva los equipos de Transportación a Tecnología.",
   d:"Recoge en Transportación los equipos que van a Tecnología, los verifica y los entrega en Tecnología mostrando su código.",
   entra:"Por recoger y en traslado (pantalla de teléfono)", disp:"Teléfono", mods:["tramite"]},
  {id:"tecnologia", n:"Tecnología", i:"tecnologia", s:"Soporte técnico en la sede.",
   d:"Recibe y revisa los equipos que llegan, prepara los que vuelven a cada filial y administra el inventario de equipos.",
   entra:"Equipos pendientes (Tecnología)", disp:"Computadora y teléfono (para escanear)", mods:["tecnologia","equipos","custodia"]},
  {id:"admin", n:"Administrador", i:"admin", s:"Superadministrador del sistema.",
   d:"Tiene acceso completo: puede ver y hacer lo de cualquier puesto, vigila la custodia, administra las filiales y ajusta la configuración. No tiene el módulo Filial.",
   entra:"Dashboard operativo", disp:"Computadora", mods:["dashboard","envios","equipos","transportacion","tecnologia","custodia","tramite","catalogos","config"]}
];

/* ---------- 3. El viaje del envío ---------- */
const VIAJES = [
  { id:"ida", nombre:"De la filial a Tecnología",
    nota:"Es el viaje más común. Cada vez que los equipos cambian de manos se confirma con un QR o un código, así siempre se sabe en qué tramo pasó algo.",
    paradas:[["filial","Filial","donde está el equipo"],["chofer","Chofer","lo lleva a la sede"],["transportacion","Transportación","lo recibe en la sede"],["tramite","Trámite y Archivo","lo lleva a Tecnología"],["tecnologia","Tecnología","lo revisa"]],
    pasos:[
      [0,"Filial","Crea el envío con sus equipos y elige el chofer de hoy.","Guardar envío","EN_FILIAL"],
      [0,"Filial","Abre el envío y le muestra el QR al chofer.","Entregar a chofer","ENTREGADO_CHOFER"],
      [1,"Chofer","Escanea el QR, toca cada equipo que tiene delante y confirma.","Confirmo que tengo los equipos","EN_TRANSITO"],
      [1,"Chofer","Llega a la sede, marca la entrega y muestra su código a Transportación.","Entregué en la sede","PENDIENTE_RECEPCION_TRANSPORTACION"],
      [2,"Transportación","Escanea el código del chofer, revisa cada equipo y confirma.","Confirmar recepción","RECIBIDO_TRANSPORTACION"],
      [3,"Trámite y Archivo","Recibe el aviso, verifica cada equipo en Transportación y se lo lleva.","Confirmar recogida","RECIBIDO_TRAMITE_ARCHIVO"],
      [3,"Trámite y Archivo","Llega a Tecnología, marca la entrega y muestra su código.","Entregué en Tecnología","ENTREGADO_TECNOLOGIA"],
      [4,"Tecnología","Escanea el código de Trámite, revisa cada equipo y confirma.","Confirmar recepción","RECIBIDO_TECNOLOGIA"]
    ]},
  { id:"privado", nombre:"Por transporte privado",
    nota:"Solo hacia Tecnología, y solo si el administrador tiene activado el transporte privado en Configuración.",
    paradas:[["filial","Filial","donde está el equipo"],["privado","Transporte privado","una persona autorizada"],["tecnologia","Tecnología","lo recibe"]],
    pasos:[
      [0,"Filial","Crea el envío con transporte privado y los datos de quien lo lleva.","Guardar envío","EN_FILIAL"],
      [1,"Filial","Entrega los equipos a esa persona y lo marca en el envío.","Entregado a transporte privado","EN_TRANSITO"],
      [2,"Tecnología","Lo encuentra en Por recibir, verifica cada equipo y termina.","Completar recepción","RECIBIDO_TECNOLOGIA"]
    ]},
  { id:"vuelta", nombre:"De Tecnología a la filial",
    nota:"Tecnología también puede crear este envío desde Equipos con «Asignar a filial».",
    paradas:[["tecnologia","Tecnología","prepara la vuelta"],["transportacion","Transportación","asigna chofer"],["chofer","Chofer","lo lleva"],["filial","Filial","lo recibe"]],
    pasos:[
      [0,"Tecnología","Crea el envío de vuelta con los equipos revisados.","Nuevo envío a filial","PREPARACION_TECNOLOGIA"],
      [0,"Tecnología","Lleva los equipos a Transportación y lo marca en el envío.","Entregado a transportación","EN_TRANSPORTACION"],
      [1,"Transportación","Marca uno o varios envíos, elige el chofer y le muestra el QR.","Asignar a (chofer)","ENTREGADO_CHOFER"],
      [2,"Chofer","Escanea el QR y confirma envío por envío, tocando cada equipo.","Confirmo que tengo los N","EN_TRANSITO"],
      [2,"Chofer","Deja los equipos en la filial, marca la entrega y muestra su código.","Entregué en (filial)","PENDIENTE_RECEPCION_FILIAL"],
      [3,"Filial","Escanea el código del chofer, revisa cada equipo y confirma.","Confirmar recepción","RECIBIDO_FILIAL"]
    ]}
];

/* ---------- 4. Tareas (se reúnen por módulo más abajo) ---------- */
const T = {};

/* Envíos */
T.crearEnvio = { t:"Crear un envío a Tecnología", c:"Cuando la filial tiene equipos que deben ir a revisión.",
  pasos:["En el menú, entra a <q>Crear envío</q>. El origen es tu filial y el destino Tecnología: no se cambian.",
         "En <q>Tipo de transporte</q> elige el institucional y en <q>Chofer interno</q> el chofer que pasará hoy.",
         "En Equipos escribe el número de <q>Ticket</q> de la mesa de ayuda y pulsa <q>Buscar equipo</q>. El sistema trae el equipo del ticket; si no, elígelo en la lista <q>Equipo</q>.",
         "Pulsa <q>Agregar</q>. El equipo pasa a la tabla. Repite con cada equipo del envío.",
         "Pulsa <q>Guardar envío</q>, revisa el resumen y pulsa <q>Crear envío</q>."],
  estado:"EN_FILIAL",
  pantalla:()=>web("filial","Crear envío",`<div class="mk-h">Crear envío</div>
    <div class="mk-card"><b>Información general</b><div class="mk-fila" data-p="1">${campo("Origen *","Filial Santiago")}${campo("Destino *","Tecnología")}</div></div>
    <div class="mk-card"><b>Transportación</b><div class="mk-fila" data-p="2">${campo("Tipo de transporte *","Institucional")}${campo("Chofer interno *","Alexander Matos · 1520")}</div></div>
    <div class="mk-card"><b>Equipos</b><div class="mk-fila">${campo("Ticket *","48213",3)}${btn("Buscar equipo")}</div>
    <div class="mk-fila">${campo("Equipo *","7H2K91 · Dell Latitude 5440 · 48213")}${btn("Agregar",4,"sec")}</div></div>
    <div class="mk-fila" style="justify-content:flex-end">${btn("Guardar envío",5,"accion")}</div>`),
  consejo:"La filial solo puede enviar los equipos que Tecnología le asignó. Si un equipo ya viaja en otro envío, el sistema no lo deja agregar. Si la mesa de ayuda no responde, igual puedes elegir el equipo de la lista."};

T.emergencia = { t:"Pedir un viaje de emergencia", c:"Cuando hoy no hay chofer programado para tu filial y el envío no puede esperar.",
  pasos:["Al crear el envío, si ves <q>Hoy no hay chofer programado para tu filial.</q>, pulsa <q>Solicitar viaje de emergencia</q>.",
         "Escribe el motivo, por ejemplo por qué urge el envío.",
         "Confirma. Verás <q>Transportación recibió tu solicitud de viaje de emergencia.</q>",
         "Guarda el envío igual: queda esperando chofer. Cuando Transportación ponga tu filial en la ruta de un chofer, ya podrás entregárselo."],
  pantalla:()=>web("filial","Crear envío",`<div class="mk-h">Crear envío</div>
    <div class="mk-card"><b>Transportación</b>${campo("Tipo de transporte *","Institucional")}
    <div class="mk-aviso" data-p="1">Hoy no hay chofer programado para tu filial.</div><div class="mk-fila">${btn("Solicitar viaje de emergencia",1,"sec")}</div></div>
    <div class="mk-card" data-p="2"><b>Solicitar viaje de emergencia</b><span style="color:var(--muted)">Transportación recibirá el aviso al momento. Indica el motivo.</span>${campo("Motivo","El servidor de la filial no enciende y hay que repararlo hoy")}</div>
    <div class="mk-aviso ok" data-p="3">Transportación recibió tu solicitud de viaje de emergencia.</div>`),
  consejo:"Solo se puede pedir un viaje de emergencia por día. Si ya lo pediste, verás la hora de la solicitud."};

T.privado = { t:"Enviar por transporte privado", c:"Cuando una persona autorizada lleva los equipos directo a Tecnología.",
  pasos:["En <q>Crear envío</q>, elige el transporte privado en <q>Tipo de transporte</q>.",
         "Llena <q>Nombre del responsable</q>, <q>Parentesco</q>, <q>Tipo de documento</q> con su número y <q>Placa del vehículo</q>. Todos son obligatorios.",
         "Agrega los equipos y guarda el envío.",
         "Cuando la persona se lleve los equipos, abre el envío y pulsa el botón verde <q>Entregado a transporte privado</q>, arriba junto a <q>Actualizar</q>; luego <q>Confirmar entrega</q>."],
  estado:"EN_TRANSITO",
  pantalla:()=>web("filial","Crear envío",`<div class="mk-h">Crear envío</div>
    <div class="mk-card"><b>Transportación</b>${campo("Tipo de transporte *","Privado",1)}
    <div class="mk-fila" data-p="2">${campo("Nombre del responsable *","María Pérez")}${campo("Parentesco *","Madre")}</div>
    <div class="mk-fila">${campo("Tipo de documento *","Cédula")}${campo("Cédula *","00112345678")}${campo("Placa del vehículo *","A123456")}</div></div>
    <div class="mk-fila" style="justify-content:flex-end">${btn("Guardar envío",3,"accion")}${btn("Entregado a transporte privado",4,"accion")}</div>`),
  consejo:"La cédula lleva 11 dígitos; el pasaporte, de 6 a 15 letras o números. Si no ves la opción privada, el administrador la tiene desactivada. La lista de <q>Parentesco</q> la mantiene el administrador en Configuración, dentro de <q>Transporte privado</q>; si falta uno, pídeselo."};

T.entregarChofer = { t:"Entregar los equipos al chofer con el QR", c:"Cuando el chofer llega a la filial a buscar el envío.",
  pasos:["En <q>Mis envíos</q>, abre el envío.",
         "Pulsa el botón verde <q>Entregar a chofer</q>, arriba junto a <q>Actualizar</q>, y luego <q>Mostrar QR</q>. Aparece el panel <q>Entrega al chofer</q> con un QR.",
         "El chofer escanea el QR con su teléfono. El QR desaparece y ves que está revisando los equipos.",
         "Espera el mensaje de que el chofer confirmó los equipos. Recién ahí entrégaselos."],
  estado:"ENTREGADO_CHOFER",
  pantalla:()=>web("filial","Mis envíos",`<div class="mk-fila"><div class="mk-h">Envío ENV-2026-12-001032</div>${mkchip("ENTREGADO_CHOFER")}</div>
    <div class="mk-card" data-p="2"><b>Entrega al chofer</b><div class="mk-fila" style="align-items:flex-start">${qr(7)}<div style="display:flex;flex-direction:column;gap:6px">
    <span>Chofer: Alexander Matos</span><span data-p="3">⏳ Esperando al chofer…</span><div class="mk-aviso" data-p="4">No entregues los equipos hasta ver la confirmación aquí.</div>
    <div class="mk-fila">${btn("Imprimir QR","","sec")}</div></div></div></div>
    <div class="mk-aviso ok">✅ Alexander Matos confirmó 2/2 equipos a las 9:15. Los equipos están a su cargo.</div>`),
  consejo:"Si el chofer de hoy no tiene tu filial en su ruta, el sistema te avisa y te ofrece <b>Cambiar por un chofer de hoy</b>. Si el chofer escaneó pero se fue sin confirmar, pulsa <b>Declarar retiro sin confirmación</b> y escribe el motivo: a él le aparecerá un aviso para reconocerlo."};

T.verEnvio = { t:"Ver dónde está un envío y su historia", c:"Para saber en qué paso va, quién lo tiene y qué pasó.",
  pasos:["Entra a <q>Mis envíos</q> (o <q>Todos los envíos</q>).",
         "Usa el filtro: elige el campo, por ejemplo <q>Número de envío</q> o <q>Estado del envío</q>, escribe el valor y pulsa <q>Buscar</q>.",
         "Abre el envío con el ojo <q>Ver detalle</q>. La etiqueta de color dice el estado; si alguien lo tiene, verás <q>Lo tiene:</q> con su nombre.",
         "En la pestaña <q>Línea de tiempo</q> ves cada paso con fecha, hora, quién lo hizo, el chofer, el vehículo y, si hay, <q>Ver en mapa</q>.",
         "En <q>Incidencias</q> ves los equipos que llegaron con problema. <q>Imprimir</q> saca una copia del envío.",
         "En la lista, junto al estado, un envío puede llevar <q>Atención · 5 h</q> o <q>Atrasado · 2 d</q>: el tiempo que lleva en ese paso. Marca <q>Solo atrasados</q> para ver solo esos."],
  pantalla:()=>web("filial","Mis envíos",`<div class="mk-h">Envíos</div>
    <div class="mk-fila" data-p="2">${campo("Campo","Número de envío")}${campo("Valor","1032")}${btn("Buscar")}<span data-p="6"><span class="mk-casilla"></span> Solo atrasados</span></div>
    ${tabla("1.2fr 1fr 1.3fr auto",["Número","Destino","Estado",""],[fila("",[`<span>ENV-…1032</span>`,`<span>Tecnología</span>`,mkchip("RECIBIDO_TRAMITE_ARCHIVO"),`<span style="color:var(--primary)">👁</span>`],3),fila("",[`<span>ENV-…1029</span>`,`<span>Tecnología</span>`,`<span>${mkchip("PENDIENTE_RECEPCION_TRANSPORTACION")} ${semaforo("Atrasado · 2 d",true)}</span>`,`<span style="color:var(--primary)">👁</span>`],6)])}
    <div class="mk-card" data-p="4"><b>Línea de tiempo</b><span>✓ Entregado a chofer · 9:12 a. m. · Filial Santiago</span><span>✓ Recibido por transportación · 11:40 a. m. · Vehículo: L-458392</span><span>✓ Recogido por Trámite y Archivo · 1:05 p. m.</span></div>`),
  consejo:"La filial ve la custodia de cada envío en la pestaña Resumen. Si el chofer devolvió un envío, verás la etiqueta «Devuelto por chofer» junto al estado."};

T.editarEnvio = { t:"Corregir un envío antes de que salga", c:"Si te equivocaste de equipo, ticket u observación.",
  pasos:["Abre el envío y pulsa <q>Editar envío</q>, o el lápiz <q>Editar</q> en la lista.",
         "Cambia lo que haga falta. En un equipo ya agregado, el lápiz te deja cambiar su ticket y su observación.",
         "Pulsa <q>Guardar envío</q> y luego <q>Guardar cambios</q>."],
  consejo:"Solo se puede editar mientras el envío está «En filial» o «En preparación de tecnología». Cuando ya salió, el sistema dice: «El envío ya salió y no admite cambios.»"};

/* Filial */
T.tablero = { t:"Ver cómo va tu filial", c:"Al empezar el día.",
  pasos:["Entra a <q>Dashboard</q>: se abre <q>Mi filial</q>.",
         "Si hay una franja roja <q>Alertas de custodia</q>, atiéndela primero: toca el número de envío para abrirlo.",
         "Las cuatro tarjetas cuentan tus envíos: <q>Por entregar a Transportación</q>, <q>En camino a Tecnología</q>, <q>En Tecnología</q> y <q>Por recibir en la filial</q>. Toca una para ver la lista.",
         "En <q>Equipos de la filial</q> ves cuántos están en la filial y cuántos fuera. Toca <q>ver equipos</q> para ver los que están fuera y cuántos días llevan."],
  pantalla:()=>web("filial","Dashboard",`<div class="mk-fila"><div class="mk-h">Mi filial</div>${btn("Nuevo envío","","sec")}</div><div class="mk-sub">Operación de Filial Santiago</div>
    <div class="mk-aviso" data-p="2" style="background:#fde7e9;color:var(--danger)">Alertas de custodia (1) · ENV-…1040 — recepción pendiente (hace 5 h)</div>
    <div class="mk-fila" data-p="3">${kpi("Por entregar a Transportación",2)}${kpi("En camino a Tecnología",3)}${kpi("En Tecnología",4)}${kpi("Por recibir en la filial",1)}</div>
    <div class="mk-card" data-p="4"><b>Equipos de la filial</b><div class="mk-fila"><span><b style="font-size:17px">38</b> en la filial</span><span><b style="font-size:17px">7</b> fuera, con caso abierto · <u>ver equipos</u></span></div></div>`),
  consejo:"Un equipo cuenta como fuera desde que sale hasta que vuelve y la filial lo recibe conforme. Mientras tanto conserva su número de ticket. La alerta de recepción pendiente cuenta solo los días laborables: si el chofer dejó los equipos el sábado, el domingo y los feriados no suman horas."};

T.recibirFilial = { t:"Recibir lo que trae el chofer", c:"Cuando un chofer deja equipos en tu filial.",
  pasos:["El chofer marca la entrega y te muestra un QR en su teléfono. Entra a <q>Recibir envíos</q> y pulsa <q>Escanear QR</q> (o escanéalo con la cámara de tu teléfono).",
         "Si la cámara no lo lee, escribe el código que sale debajo del QR en <q>Código del chofer</q> y pulsa <q>Buscar</q>.",
         "Revisa cada equipo. Todo empieza como <q>Recibido</q>: cambia solo lo que no llegó bien a <q>Incompleto</q>, <q>Dañado</q> o <q>Falta</q> y escribe qué pasó.",
         "Si trae varios envíos y uno no llegó, marca <q>No llegó, dejar pendiente</q> en ese envío.",
         "Pulsa <q>Confirmar recepción</q>, revisa el resumen y pulsa <q>Sí, lo recibí</q>."],
  estado:"RECIBIDO_FILIAL",
  pantalla:()=>web("filial","Recibir envíos",`<div class="mk-h">Recibir envíos</div>
    <div class="mk-card"><b>Buscar la entrega</b><div class="mk-fila">${btn("Escanear QR",1)}${campo("Código del chofer","K7M2QX",2)}${btn("Buscar","","sec")}</div></div>
    <div class="mk-card"><b>ENV-2026-12-001040 · Filial Santiago</b>
      <div class="mk-fila"><span>Laptop · Serial 7H2K91</span>${seg("Recibido",3)}</div>
      <div class="mk-fila" data-p="4"><span class="mk-casilla"></span><span>No llegó, dejar pendiente</span></div></div>
    <div class="mk-fila" style="justify-content:space-between"><span style="color:var(--muted)">1 equipo · todos recibidos</span>${btn("Confirmar recepción (1 envío)",5,"accion")}</div>`),
  consejo:"Mientras no confirmes, el chofer sigue respondiendo por los equipos. Si algo llegó mal, quedará reportado a cuenta del chofer. Desde que confirmas, responde la filial."};

T.recibirSinCodigo = { t:"Recibir sin el código del chofer", c:"Si el chofer no puede mostrar su QR ni su código (por ejemplo, teléfono descargado).",
  pasos:["Entra a <q>Recibir envíos</q>.",
         "Busca la entrega en <q>Esperando que la recibas</q> o el envío en <q>En camino hacia la filial</q> y pulsa <q>Recibir sin código</q>.",
         "Escribe por qué lo recibes sin el QR ni el código. Quedará en el historial.",
         "Revisa cada equipo como siempre y pulsa <q>Confirmar recepción</q> y <q>Sí, lo recibí</q>."],
  estado:"RECIBIDO_FILIAL",
  pantalla:()=>web("filial","Recibir envíos",`<div class="mk-h">Recibir envíos</div>
    <div class="mk-card" data-p="2"><b>Esperando que la recibas</b><div class="mk-fila"><span>Alexander Matos · 1 envío · entregó hace 20 min</span>${btn("Recibir sin código","","sec")}</div></div>
    <div class="mk-card" data-p="3"><b>Recibir sin el código del chofer</b>${campo("Motivo","Al chofer se le descargó el teléfono")}</div>
    <div class="mk-fila" style="justify-content:flex-end">${btn("Confirmar recepción (1 envío)",4,"accion")}</div>`),
  consejo:"Usa esta opción solo cuando el chofer de verdad no puede mostrar su código. Lo normal es escanear su QR."};

T.equiposFuera = { t:"Ver tus equipos y los que están fuera", c:"Para saber qué equipos tiene la filial y cuáles no han vuelto.",
  pasos:["Entra a <q>Mis equipos</q>: ves los equipos de la filial, en el local y fuera.",
         "Para ver solo los que están fuera, en <q>Mi filial</q> toca <q>ver equipos</q> en la tarjeta <q>Equipos de la filial</q>.",
         "La columna <q>Va hacia</q> dice si van a Tecnología o vuelven a la filial, y <q>Días fuera</q> cuánto llevan.",
         "Toca el ojo para abrir el envío en el que viaja."],
  pantalla:()=>web("filial","Mis equipos",`<div class="mk-h">Equipos fuera de la filial</div>
    ${tabla("1.1fr 1fr 1.2fr .7fr",["Equipo","Ticket","Va hacia","Días fuera"],[fila("",[`<span>Laptop Dell</span>`,`<span>48213</span>`,`<span>Tecnología</span>`,`<span>3 días</span>`],3),fila("",[`<span>Impresora Epson</span>`,`<span>48102</span>`,`<span>La filial (de vuelta)</span>`,`<span>12 días</span>`])])}`),
  consejo:"Si el equipo más antiguo lleva 15 días o más fuera, el tablero te lo avisa."};

/* Equipos */
T.buscarEquipo = { t:"Buscar un equipo y saber dónde está", c:"Para ubicar un equipo por serial, activo, marca o modelo.",
  pasos:["Entra a <q>Todos los equipos</q>.",
         "Filtra por campo (serial, código de activo, marca…) y pulsa <q>Buscar</q>. Arriba puedes elegir la filial asignada o marcar <q>Solo en Tecnología</q>.",
         "La columna <q>Dónde está</q> dice dónde está ahora: en una filial, <q>En Transportación</q>, <q>En camino a…</q> o pendiente de recibir.",
         "Toca el ojo y luego <q>Abrir ficha completa</q> para ver su historial de asignaciones y de viajes.",
         "En <q>Historial de viajes</q>, toca el número de un envío: se abre una ventana con cómo viajó ese equipo. Trae dónde está hoy el equipo, el ticket (si abrió el caso o lo heredó, si entró sin validar en GLPI y si el caso ya se cerró), la nota con que salió, cómo llegó y quién lo verificó, sus incidencias, si después lo asignaron a otra filial, lo quitaron o lo descartaron, y el recorrido del envío. <q>Abrir el envío</q> lleva a la pantalla completa."],
  pantalla:()=>web("equipos","Todos los equipos",`<div class="mk-h">Equipos</div>
    <div class="mk-fila" data-p="2">${campo("Filial asignada","Todas las filiales asignadas")}<span style="display:flex;gap:5px;align-items:center"><span class="mk-casilla"></span>Solo en Tecnología</span></div>
    ${tabla("1fr 1fr 1.5fr",["Equipo","Serial","Dónde está"],[fila("",[`<span>Laptop Dell</span>`,`<span>7H2K91</span>`,`<span>En camino a Tecnología (salió de Santiago)</span>`],3),fila("",[`<span>Monitor HP</span>`,`<span>CN4421</span>`,`<span>En Transportación (rumbo a Azua)</span>`])])}`)};

T.registrarEquipo = { t:"Registrar un equipo nuevo", c:"Para dar de alta un equipo en el inventario.",
  pasos:["En Equipos, entra a <q>Registrar equipo</q>.",
         "Llena <q>Tipo de equipo</q>, <q>Serial</q> y <q>Ubicación actual</q> (siempre en Tecnología). Si los tienes, <q>Marca</q>, <q>Modelo</q> y <q>Código de activo</q> (8 dígitos).",
         "Pulsa <q>Guardar equipo</q> y luego <q>Confirmar y guardar</q>."],
  pantalla:()=>web("equipos","Registrar equipo",`<div class="mk-h">Registrar equipo</div>
    <div class="mk-card" data-p="2"><b>Identificación del equipo</b><div class="mk-fila">${campo("Tipo de equipo *","Laptop")}${campo("Serial *","7H2K91")}</div><div class="mk-fila">${campo("Marca","Dell")}${campo("Código de activo","00041233")}${campo("Ubicación actual *","Tecnología")}</div></div>
    <div class="mk-fila" style="justify-content:flex-end">${btn("Guardar equipo",3)}</div>`),
  consejo:"El serial y el código de activo no se pueden repetir. Las filiales no registran equipos: Tecnología se los asigna."};

T.asignarEquipos = { t:"Asignar equipos a una filial", c:"Cuando Tecnología entrega equipos a una filial.",
  pasos:["En <q>Todos los equipos</q>, marca las casillas de los equipos. Solo se pueden marcar equipos activos que están en Tecnología.",
         "Pulsa <q>Asignar a filial (N)</q>.",
         "Elige la <q>Filial</q> y escribe el <q>Ticket</q> de cada equipo (cada uno lleva el suyo).",
         "Si un equipo ya era de otra filial, escribe el <q>Motivo de la reasignación</q>.",
         "Pulsa <q>Asignar</q>. El sistema crea solo un envío de Tecnología a esa filial con esos equipos."],
  estado:"PREPARACION_TECNOLOGIA",
  pantalla:()=>web("equipos","Todos los equipos",`<div class="mk-fila"><div class="mk-h">Equipos</div>${btn("Asignar a filial (2)",2)}</div>
    ${tabla("auto 1fr 1fr",["","Equipo","Dónde está"],[fila("",[`<span class="mk-casilla si"></span>`,`<span>Laptop Dell · 7H2K91</span>`,`<span>Tecnología</span>`],1),fila("",[`<span class="mk-casilla si"></span>`,`<span>Monitor HP · CN4421</span>`,`<span>Tecnología</span>`])])}
    <div class="mk-card"><b>Asignar 2 equipos a filial</b>${campo("Filial","Filial Azua",3)}<div class="mk-fila">${campo("Ticket · Laptop","48877")}${campo("Ticket · Monitor","48878")}</div><div class="mk-fila" style="justify-content:flex-end">${btn("Asignar",5)}</div></div>`),
  consejo:"Después, abre el envío creado y sigue el viaje normal: «Entregado a transportación». Una asignación admite hasta 50 equipos (lo fija el administrador)."};

T.descartar = { t:"Quitar un equipo de su filial o descartarlo", c:"Cuando un equipo se queda en Tecnología o sale del inventario.",
  pasos:["Entra a <q>Descarte de equipos</q>. Solo aparecen los equipos que están en Tecnología.",
         "Busca por serial, código de activo, marca o modelo y pulsa <q>Buscar</q>.",
         "Pulsa <q>Quitar de la filial</q> (sigue en el inventario, sin filial) o <q>Descartar</q> (sale del inventario).",
         "Elige el <q>Motivo</q>, escribe el <q>Detalle</q> si hace falta y confirma."],
  pantalla:()=>web("equipos","Descarte de equipos",`<div class="mk-h">Descarte de equipos</div>
    <div class="mk-fila" data-p="2">${campo("Buscar","7H2K91")}${btn("Buscar")}</div>
    ${tabla("1fr 1fr auto",["Equipo","Filial asignada",""],[fila("",[`<span>Laptop Dell</span>`,`<span>Santiago</span>`,`<span style="display:flex;gap:4px">${btn("Quitar de la filial","","sec")}${btn("Descartar","","peligro")}</span>`],3)])}
    <div class="mk-card" data-p="4">${campo("Motivo","Dañado sin reparación")}${campo("Detalle","Placa madre dañada")}</div>`),
  consejo:"El descarte no se puede deshacer: el equipo ya no podrá volver a enviarse. Con el motivo «Otro», el detalle es obligatorio."};

/* Transportación */
T.recibirSede = { t:"Recibir al chofer en la sede", c:"Cuando un chofer llega con equipos que van para Tecnología.",
  pasos:["El chofer marca <q>Entregué en la sede</q> y te muestra un QR en su teléfono. Escanéalo con la cámara de tu teléfono, con tu sesión abierta.",
         "Si no puedes escanear, entra a <q>Recepción del chofer</q>, escribe el código en <q>Código del chofer</q> y pulsa <q>Abrir</q>. También puedes pulsar <q>Recibir</q> en su entrega.",
         "Revisa cada equipo. Todo empieza como <q>Recibido</q>: cambia solo lo que llegó mal a <q>Incompleto</q>, <q>Dañado</q> o <q>Falta</q> y escribe qué pasó.",
         "Pulsa <q>Confirmar recepción</q> y luego <q>Sí, lo recibí</q>. Verás <q>Recibido. Trámite y Archivo fue avisado.</q>"],
  estado:"RECIBIDO_TRANSPORTACION",
  pantalla:()=>verificacion("transportacion","Recepción del chofer","Recibir del chofer","Chofer",[3,3,4]),
  consejo:"El QR es de un solo uso: si otra persona ya lo abrió, verás «Ya lo está recibiendo…». Si un envío de la entrega no llegó, marca «No llegó, dejar pendiente»: sigue a cargo del chofer."};

T.confirmarNombre = { t:"Confirmar en nombre del chofer", c:"Cuando a un chofer se le entregó un envío y no puede confirmarlo desde su teléfono.",
  pasos:["Entra a <q>Recepción del chofer</q>.",
         "En <q>Esperando la confirmación del chofer</q>, busca el envío y pulsa el check <q>Confirmar en nombre del chofer</q>.",
         "Escribe por qué no confirmó él, por ejemplo <q>se le descargó el teléfono</q>.",
         "Pulsa <q>Confirmar recepción</q>. El envío sale a ruta y el chofer responde por los equipos."],
  estado:"EN_TRANSITO",
  pantalla:()=>web("transportacion","Recepción del chofer",`<div class="mk-h">Recepción del chofer</div>
    <div class="mk-card"><b>Por confirmar en la sede (0)</b><span style="color:var(--muted)">Ningún chofer espera que confirmes una entrega en la sede.</span></div>
    <div class="mk-card"><b>Esperando la confirmación del chofer</b>${tabla("1fr 1fr auto",["Envío","Chofer",""],[fila("",[`<span>ENV-…1043</span>`,`<span>J. Rosario · 1520</span>`,btn("✓","","sec")],2)])}</div>
    <div class="mk-card" data-p="3">${campo("Motivo","Se le descargó el teléfono")}</div><div class="mk-fila" style="justify-content:flex-end">${btn("Confirmar recepción",4,"accion")}</div>`),
  consejo:"Úsalo solo si el chofer de verdad no puede confirmar. Queda registrado con tu nombre y el motivo."};

T.asignarChofer = { t:"Asignar chofer a uno o varios envíos", c:"Cuando Tecnología te entrega envíos para las filiales.",
  pasos:["Entra a <q>Asignar chofer a envíos</q>. Los envíos están agrupados por destino.",
         "Marca los envíos que llevará el mismo chofer. Puedes marcar todos los de un destino.",
         "Pulsa <q>Asignar los N a un chofer</q>, busca el chofer por nombre o código y pulsa <q>Asignar a</q> con su nombre.",
         "Muéstrale el QR al chofer. Cuando lo escanea, el QR desaparece y ves cuántos envíos va confirmando.",
         "Cuando termine, pulsa <q>Listo</q>."],
  estado:"ENTREGADO_CHOFER",
  pantalla:()=>web("transportacion","Asignar chofer a envíos",`<div class="mk-h">Asignar chofer</div>
    <div class="mk-card" data-p="2"><b>Azua (2)</b><div class="mk-fila"><span class="mk-casilla si"></span><span>ENV-…1040</span></div><div class="mk-fila"><span class="mk-casilla si"></span><span>ENV-…1041</span></div>
    <b>Baní (1)</b><div class="mk-fila"><span class="mk-casilla si"></span><span>ENV-…1043</span></div></div>
    <div class="mk-card" style="background:var(--ink);color:#fff;border:0"><div class="mk-fila"><span>3 envíos marcados</span>${btn("Asignar los 3 a un chofer",3,"accion")}</div></div>
    <div class="mk-card" data-p="4"><div class="mk-fila" style="align-items:center">${qr(19)}<div><b>Muéstrale este QR al chofer</b><br><span style="color:var(--muted)">1 de 3 confirmados</span></div></div></div>`),
  consejo:"Una salida tiene un tope de envíos (15 si el administrador no lo cambió). Si el chofer no tiene cuenta en el sistema no podrá escanear: confirma en su nombre desde la Recepción del chofer. Si el plan del día es obligatorio y el chofer no tiene plan hoy, el sistema te avisa, pero no te bloquea."};

T.enRuta = { t:"Atender un problema en ruta o cambiar de chofer", c:"Cuando un chofer avisa un problema en el camino.",
  pasos:["Entra a <q>Envíos en ruta</q>. Cada envío es una tarjeta: azul si va normal, roja si tiene un problema y ámbar si espera a un chofer nuevo. Toca el aviso rojo de arriba para ver solo los que tienen problema.",
         "Si el chofer avisó por teléfono, pulsa <q>Registrar problema</q> en su tarjeta: elige <q>Qué pasó</q> y escribe la <q>Descripción</q>.",
         "Si el mismo chofer puede seguir, pulsa <q>Sigue el mismo chofer</q>, escribe cómo se resolvió y pulsa <q>Continuar en tránsito</q>.",
         "Si no, pulsa <q>Cambiar chofer</q> en la tarjeta, o marca la casilla de varios envíos y pulsa <q>Cambiar chofer (N)</q>. Elige el <q>Chofer nuevo</q>, <q>Qué pasó</q> y el <q>Motivo del cambio</q>.",
         "El chofer nuevo debe confirmar en su teléfono. Hasta entonces responde el anterior y la tarjeta queda en ámbar: <q>Esperando a que … confirme</q>.",
         "Si una tarjeta lleva la etiqueta <q>Atención · 5 h</q> o <q>Atrasado · 2 d</q>, el envío lleva ese tiempo en el mismo paso: atiende primero los atrasados."],
  estado:"INCIDENCIA_TRANSPORTACION",
  pantalla:()=>web("transportacion","Envíos en ruta",`<div class="mk-h">Envíos en ruta</div>
    <div class="mk-aviso" data-p="1" style="background:#fdecea;color:#8a1c22">2 envíos con un problema en el camino esperan tu decisión. <u>Ver</u></div>
    <div class="mk-fila">${buscador("Buscar por envío, chofer, origen o destino…")}${btn("Cambiar chofer (1)",4,"accion")}</div>
    ${filtros([["Todos 5"],["En tránsito 2"],["Con problema 2","rojo on"],["Esperando chofer nuevo 1","ambar"]])}
    <div class="mk-tarjetas">
      ${tarjeta(TONO.rojo,"▣","ENV-…1040 <span class=\"mk-casilla si\"></span>","Hacia filial",`<span><b>Sede → Azua</b></span><span>Juan Rosario · <small>Avería del vehículo: se pinchó una goma</small></span><div class="mk-fila">${btn("Sigue el mismo chofer",3,"accion")}${btn("Cambiar chofer","","sec")}</div>`)}
      ${tarjeta(TONO.ambar,"▣","ENV-…1043","Hacia filial",`<span><b>Sede → Baní</b></span><span style="color:#9a5b00;font-weight:700">Esperando a que Alexander Matos confirme.</span>${btn("Ver entrega y QR","","sec")}`,5)}
      ${tarjeta(TONO.azul,"▣","ENV-…1036","Hacia Tecnología",`<span><b>Santiago → Sede</b></span>${semaforo("Atrasado · 2 d",true,6)}<div class="mk-fila">${btn("Registrar problema",2,"sec")}${btn("Recibir en su nombre","","sec")}</div>`)}
    </div>`),
  consejo:"Solo se puede cambiar a choferes activos que ya tienen su usuario vinculado. «Elegir todos» marca solo las tarjetas que se ven con el filtro puesto."};

T.recibirRespaldo = { t:"Recibir cuando el chofer no puede marcar la entrega", c:"El chofer ya dejó los equipos en la sede, pero no puede marcar «Entregué en la sede».",
  pasos:["Entra a <q>Envíos en ruta</q> y busca el envío.",
         "Pulsa <q>Recibir en su nombre</q> en la tarjeta del envío.",
         "Escribe <q>¿Por qué no lo marcó el chofer?</q>.",
         "Revisa cada equipo y pulsa <q>Confirmar recepción</q> y <q>Sí, lo recibí</q>."],
  estado:"RECIBIDO_TRANSPORTACION",
  consejo:"Es una vía de respaldo y queda registrada con tu motivo. Lo normal es que el chofer marque la entrega y tú escanees su código."};

T.planDia = { t:"Hacer el plan del día", c:"Cada mañana, o el día antes, para decidir quién sale y adónde.",
  pasos:["Entra a <q>Plan del día</q> y elige la fecha (hoy o un día futuro). Cada chofer tiene su tarjeta; arriba puedes buscarlo y filtrar por <q>Salen</q>, <q>No salen</q> o <q>Terminaron su ruta</q>.",
         "Para empezar rápido, pulsa <q>Copiar el plan de ayer</q>.",
         "En la tarjeta de cada chofer elige el <q>Vehículo</q> (o <q>No sale hoy</q>). La tarjeta se pinta del color del vehículo.",
         "Pulsa <q>Elegir filiales</q> y marca las que visitará. Las elegidas se ven como fichas en <q>Ruta</q>.",
         "Pulsa <q>Guardar</q> en cada tarjeta que dice <q>Sin guardar</q>.",
         "Cuando un chofer vuelva, pulsa <q>Terminó su ruta</q>: deja de aparecerle a las filiales, su vehículo queda libre y la tarjeta pasa a gris. <q>Reabrir</q> lo vuelve a sacar."],
  pantalla:()=>web("transportacion","Plan del día",`<div class="mk-fila"><div class="mk-h">Plan del día</div>${btn("Copiar el plan de ayer",2,"sec")}</div>
    <div class="mk-fila" data-p="1">${campo("","Miércoles 3/12/2026")}<span class="mk-chip tone-primary">Hoy</span>${buscador("Buscar por chofer, código o placa…")}</div>
    ${filtros([["Todos 3","on"],["Salen 2"],["No salen 1"]])}
    <div class="mk-tarjetas">
      ${tarjeta(TONO.blanco,"AM","Alexander Matos","Código 1520",`<span class="mk-chip tone-primary">Sin guardar</span><div data-p="3">${campo("Vehículo","L-458392 · Toyota Hilux")}</div><small style="color:var(--muted)">Ruta (3 filiales)</small>${fichas([["Baní"],["Azua"],["San Juan"]])}<div data-p="4">${btn("Elegir filiales","","sec")}</div><div class="mk-fila">${btn("Guardar",5)}${btn("Terminó su ruta",6,"sec")}</div>`)}
      ${tarjeta(TONO.gris,"JR","Juan Rosario","Código 1533",`${campo("Vehículo","No sale hoy")}<small style="color:var(--muted)">Elige un vehículo para armar su ruta.</small>`)}
    </div>`),
  consejo:"Un vehículo solo puede ir con un chofer a la vez. Sin vehículo no hay ruta. Los días pasados solo se consultan."};

T.atenderEmergencia = { t:"Atender un viaje de emergencia", c:"Cuando una filial pide un viaje porque hoy no tiene chofer.",
  pasos:["Te llega el aviso <q>Viaje de emergencia solicitado</q>.",
         "En <q>Plan del día</q>, el bloque <q>Solicitudes de viaje de emergencia</q> muestra la filial, el motivo y la hora.",
         "En la tarjeta de un chofer que sale hoy, pulsa <q>Elegir filiales</q>, marca esa filial y pulsa <q>Guardar</q>. El aviso se cierra solo y la ficha de la filial queda en ámbar como <q>Emergencia</q>."],
  pantalla:()=>web("transportacion","Plan del día",`<div class="mk-h">Plan del día</div>
    <div class="mk-card" data-p="2" style="border-color:var(--warn)"><b>Solicitudes de viaje de emergencia</b><span>Filial Azua · El servidor no enciende · 9:40 a. m.</span><small style="color:var(--muted)">Agrega la filial a la ruta de un chofer: el aviso se cierra solo.</small></div>
    <div class="mk-tarjetas">${tarjeta(TONO.rojov,"JR","Juan Rosario","Código 1533",`<span class="mk-chip tone-warning">Emergencia</span><small style="color:var(--muted)">Ruta (2 filiales)</small>${fichas([["Baní"],["Azua",1]])}<div class="mk-fila">${btn("Elegir filiales","","sec")}${btn("Guardar")}</div>`,3)}</div>`)};

T.vehiculos = { t:"Registrar los vehículos", c:"Cuando entra o sale un vehículo de la flota.",
  pasos:["Entra a <q>Transporte</q>.",
         "Pulsa <q>Agregar vehículo</q> y llena <q>Placa</q>, <q>Marca</q>, <q>Modelo</q>, <q>Color</q> y <q>Tipo de vehículo</q>. En <q>Color</q> escribe el nombre (Blanco, Azul marino, Gris plata…) o elige uno de la lista.",
         "Pulsa <q>Crear vehículo</q>. Su tarjeta se pinta del color del vehículo. Para corregir uno, pulsa <q>Editar</q>.",
         "Si un vehículo deja de usarse, pulsa <q>Deshabilitar</q>. No se borra, su tarjeta pasa a gris y se puede volver a habilitar."],
  pantalla:()=>web("transportacion","Transporte",`<div class="mk-fila"><div class="mk-h">Transporte</div>${btn("Agregar vehículo",2)}</div>
    <div class="mk-fila">${buscador("Buscar por placa, marca o modelo…")}</div>
    ${filtros([["Todos 3","on"],["Activos 2"],["Inactivos 1"]])}
    <div class="mk-tarjetas">
      ${tarjeta(TONO.blanco,"🚐","L-458392","Toyota Hilux",`<span>Camioneta · Blanco</span><div class="mk-fila">${btn("Editar",3,"sec")}${btn("Deshabilitar",4,"sec")}</div>`)}
      ${tarjeta(TONO.rojov,"🚚","EL-03322","Isuzu NPR",`<span>Camión · Rojo</span><div class="mk-fila">${btn("Editar","","sec")}${btn("Deshabilitar","","sec")}</div>`)}
    </div>`),
  consejo:"Mientras escribes el color, la muestra a la izquierda del campo enseña cómo se verá la tarjeta. Si queda punteada, ese nombre no se reconoce y la tarjeta queda en el azul del sistema."};

T.choferes = { t:"Agregar un chofer", c:"Cuando entra un chofer nuevo a la flota.",
  pasos:["Entra a <q>Choferes</q> y pulsa <q>Agregar chofer</q>.",
         "Llena <q>Nombre completo</q> y <q>Código de empleado</q>: el mismo código que tiene en AuthManager.",
         "Pulsa <q>Crear chofer</q>.",
         "Cuando el chofer entre a LogiTrack con su usuario, queda vinculado solo y su tarjeta pasa a <q>Vinculado</q>. Si ya había entrado antes, se vincula al guardar."],
  pantalla:()=>web("transportacion","Choferes",`<div class="mk-fila"><div class="mk-h">Choferes</div>${btn("Agregar chofer",1)}</div>
    <div class="mk-seg"><span class="on">Todos</span><span>Vinculados</span><span>Esperando inicio de sesión</span><span>Conflicto</span></div>
    <div class="mk-card" data-p="2"><b>Agregar chofer</b><div class="mk-fila">${campo("Nombre completo *","Juan Rosario")}${campo("Código de empleado *","1520")}</div></div>
    <div class="mk-fila" data-p="4"><div class="mk-card"><b>Alexander Matos</b><span class="mk-chip tone-success">Vinculado</span></div><div class="mk-card"><b>Juan Rosario</b><span class="mk-chip tone-warning">Esperando inicio de sesión</span></div></div>`),
  consejo:"Ya no hay que vincular a mano. Si sale «Conflicto», casi siempre el código no coincide con el de AuthManager: edita el código y guarda. Ojo con los ceros a la izquierda: 00123 no es lo mismo que 123."};

T.vistaChofer = { t:"Ver lo que tiene un chofer y su historial", c:"Para saber qué lleva un chofer ahora o qué entregó antes.",
  pasos:["Entra a <q>Vista del chofer</q> y elige el <q>Chofer</q>.",
         "Verás lo mismo que él ve en su teléfono: <q>Por confirmar</q>, <q>A su cargo</q>, <q>Entregados, esperando que los reciban</q> y <q>Esperando a otro chofer</q>. Es solo consulta.",
         "Para ver entregas terminadas, entra a <q>Historial de los choferes</q>, elige las fechas (<q>Hoy</q>, <q>7 días</q>, <q>30 días</q>) y el chofer.",
         "Toca una tarjeta del resumen (<q>entregados</q>, <q>rechazados</q>…) para ver solo esas."],
  pantalla:()=>web("transportacion","Vista del chofer",`<div class="mk-h">Vista del chofer</div>${campo("Chofer","Alexander Matos",1)}
    <div class="mk-fila" data-p="2">${kpi("por confirmar",0)}${kpi("a su cargo",3)}${kpi("esperando que reciban",1)}</div>
    <div class="mk-card"><b>A su cargo (3)</b>${tabla("1fr 1fr 1.2fr",["Envío","Entregar en","Estado"],[fila("",[`<span>ENV-…1040</span>`,`<span>Azua</span>`,mkchip("EN_TRANSITO")])])}</div>`)};

T.seguimientoTransp = { t:"Seguir la operación del día", c:"Para ver qué está pendiente en cada etapa.",
  pasos:["En <q>Dashboard</q> ves los envíos por etapa: <q>Filial → Tecnología</q> y <q>Tecnología → Filial</q>. Si hay alertas de custodia, salen arriba en rojo.",
         "Toca un mosaico para abrir la pantalla donde se trabajan esos envíos: <q>Recepción del chofer</q>, <q>Envíos en ruta</q> o <q>Asignar chofer a envíos</q>.",
         "Debajo de un mosaico puede salir <q>N atrasados</q> (rojo) y <q>N en atención</q> (ámbar): son los envíos que llevan demasiado tiempo en esa etapa. Toca <q>N atrasados</q> para abrir la lista de Envíos con solo esos."],
  pantalla:()=>web("transportacion","Dashboard",`<div class="mk-h">Dashboard de Transportación</div>
    <div class="mk-card" data-p="1"><b>Filial → Tecnología</b><div class="mk-fila">${kpi("Entregados al chofer, sin confirmar",1)}${kpi("En tránsito a Tecnología",4)}${kpi("Entregados por el chofer, por confirmar",2)}</div><div class="mk-fila" data-p="3">${semaforo("2 atrasados",true)}${semaforo("1 en atención")}</div></div>
    <div class="mk-card"><b>Tecnología → Filial</b><div class="mk-fila">${kpi("Esperan asignación de chofer",3,2)}${kpi("En tránsito a la filial",2)}</div></div>`),
  consejo:"Los tiempos de atención y atrasado de cada etapa los fija el administrador en Configuración. Si una etapa no tiene tiempos, no muestra contadores."};

/* Chofer */
T.choferEntrar = { t:"Entrar por primera vez", c:"El primer día que usas LogiTrack.",
  pasos:["Abre LogiTrack en el teléfono y entra con tu usuario de la institución.",
         "Si ves <q>Tu usuario aún no está vinculado a un chofer</q>, avisa a Transportación: deben registrarte en Choferes con tu código de empleado.",
         "Cuando estés registrado, vuelve a entrar: quedas vinculado solo y verás <q>Mis envíos</q>."],
  pantalla:()=>tel(`<div class="mk-card" data-p="2"><b>Tu usuario aún no está vinculado a un chofer</b><span style="color:var(--muted)">Pide a Transportación que te vincule en el catálogo de choferes. Cuando lo hagan, aquí verás tus envíos.</span></div>`),
  consejo:"Guarda LogiTrack en la pantalla de inicio del teléfono para abrirlo rápido."};

T.choferRecibir = { t:"Recibir un envío", c:"Cuando la filial te muestra un QR.",
  pasos:["En <q>Mis envíos</q>, pulsa <q>Escanear QR</q> y apunta al código. También puedes escanearlo con la cámara del teléfono.",
         "Toca cada equipo que tienes delante. Se pone en verde.",
         "Cuando estén todos, pulsa <q>Confirmo que tengo los equipos</q> y luego <q>Sí, los tengo</q>.",
         "Si falta algo o no lo recibes, pulsa <q>Falta algo / Rechazar</q>, escribe por qué y pulsa <q>Rechazar entrega</q>."],
  estado:"EN_TRANSITO",
  pantalla:()=>tel(`${btn("Escanear QR",1,"sec ancho")}<b>Verifica cada equipo (1/2)</b>
    ${equipo(true,"Laptop · Dell Latitude 5440","Activo 00041233 · Serie 7H2K91",2)}${equipo(false,"Monitor · HP E24","Serie CN4421")}
    <div style="margin-top:auto;display:flex;flex-direction:column;gap:6px">${btn("Confirmo que tengo los equipos",3,"accion ancho")}${btn("Falta algo / Rechazar",4,"peligro ancho")}</div>`),
  consejo:"Desde que confirmas, respondes tú por los equipos. Confirma solo lo que de verdad tienes. Si rechazas, el envío vuelve a quien te lo entregó con tu motivo."};

T.choferSalida = { t:"Recibir varios envíos con un solo QR", c:"Cuando Transportación te asigna una salida con varios destinos.",
  pasos:["Escanea el QR de la salida. Arriba ves un círculo por cada envío.",
         "Mira hacia dónde va el envío y toca cada equipo que tienes.",
         "Pulsa <q>Confirmo que tengo los N</q> y <q>Sí, los tengo</q>. Pasa solo al siguiente envío.",
         "Si un envío no está completo, pulsa <q>Falta algo o no lo recibo</q>, escribe qué pasó y pulsa <q>No lo recibo</q>. Solo ese envío vuelve a Transportación.",
         "Al terminar verás un resumen. Pulsa <q>Ir a mis envíos</q>."],
  estado:"EN_TRANSITO",
  pantalla:()=>tel(`<div class="mk-puntos" data-p="1"><i class="ok">✓</i><i class="act">2</i><i>3</i></div>
    <div data-p="2"><small style="color:var(--muted)">Envío 2 de 3</small><div class="mk-destino">Va para Azua</div><small style="color:var(--muted)">Sale de Tecnología</small></div>
    ${equipo(true,"Laptop","Dell Latitude 5440")}${equipo(false,"Impresora","Epson L3250")}
    <div style="margin-top:auto;display:flex;flex-direction:column;gap:6px">${btn("Confirmo que tengo los 2",3,"accion ancho")}${btn("Falta algo o no lo recibo",4,"peligro ancho")}</div>`),
  consejo:"No hay botón de marcar todos a propósito: tocar cada equipo es decir que lo tienes delante."};

T.choferSede = { t:"Entregar en la sede (Transportación)", c:"Cuando llegas a la sede con lo que va para Tecnología.",
  pasos:["En <q>Mis envíos</q>, en <q>A tu cargo · Entregar en</q> la sede, deja marcados los envíos que entregas.",
         "Pulsa <q>Entregué en la sede (N)</q> y luego <q>Sí, los entregué</q>.",
         "Aparece un QR con un código corto. Muéstraselo a Transportación para que lo escanee. Si no puede, díctale el código.",
         "Espera a ver <q>✅ Recibido por…</q>. Recién ahí dejas de responder por los equipos. Pulsa <q>Listo</q>."],
  estado:"PENDIENTE_RECEPCION_TRANSPORTACION",
  pantalla:()=>tel(`<div class="mk-seccion">A tu cargo · Entregar en la sede (2)</div>
    <div class="mk-card" data-p="1"><div class="mk-fila"><span class="mk-casilla si"></span><span>ENV-…1032 · Santiago</span></div><div class="mk-fila"><span class="mk-casilla si"></span><span>ENV-…1034 · La Vega</span></div></div>
    ${btn("Entregué en la sede (2)",2,"accion ancho")}
    ${panelCodigo("Entrega en la sede",23,"ABC 234",3,3)}
    <div class="mk-aviso ok" data-p="4">✅ Recibido por Ana Peña 10:42.</div>`),
  consejo:"Si el código vence antes de que lo escaneen, pulsa «Generar código nuevo» en Mis envíos. Si alguien lo escaneó pero no termina, «Generar otro código» se lo quita."};

T.choferFilial = { t:"Entregar en una filial", c:"Cuando dejas equipos que vuelven a una filial.",
  pasos:["En <q>Mis envíos</q>, en <q>A tu cargo · Entregar en</q> esa filial, pulsa <q>Entregué en (filial) (N)</q>.",
         "Pulsa <q>Sí, los entregué</q>. Aparece un QR con un código corto.",
         "Muéstrale el código a quien recibe en la filial para que lo escanee o lo escriba.",
         "Sigues respondiendo hasta que la filial confirme. Lo ves en <q>Esperando que la filial confirme</q>."],
  estado:"PENDIENTE_RECEPCION_FILIAL",
  pantalla:()=>tel(`<div class="mk-seccion">A tu cargo · Entregar en Azua (1)</div>
    <div class="mk-card"><span>ENV-…1040 · Desde Tecnología · 2 equipos</span>${mkchip("EN_TRANSITO")}<span style="color:var(--danger);font-weight:600">Reportar problema</span></div>
    ${btn("Entregué en Azua (1)",1,"accion ancho")}
    ${panelCodigo("Entrega en Azua",31,"K7M 2QX",3,3)}
    <div class="mk-aviso" data-p="4">Sigues respondiendo por los equipos hasta que la filial confirme.</div>`)};

T.choferProblema = { t:"Avisar un problema en el camino", c:"Si se daña el vehículo, hay un accidente, o se pierde o se daña un equipo.",
  pasos:["En el envío, pulsa <q>Reportar problema</q>.",
         "En <q>¿Qué pasó?</q> elige el tipo. Si es de equipos, marca cuáles.",
         "En <q>Cuéntalo</q> escribe lo que pasó en pocas palabras.",
         "Pulsa <q>Avisar a Transportación</q>. Transportación te dirá si sigues o si otro chofer recoge el envío."],
  estado:"INCIDENCIA_TRANSPORTACION",
  pantalla:()=>tel(`<b>Reportar un problema · ENV-…1040</b><span style="color:var(--muted);font-size:11px">Transportación recibe el aviso y te dirá si sigues o si otro chofer recoge el envío.</span>
    <b>¿Qué pasó?</b><div class="mk-fila" data-p="2">${btn("Avería del vehículo","","sec")}${btn("Accidente","","sec")}${btn("Faltan equipos","","sec")}</div>
    ${campo("Cuéntalo","Se pinchó una goma en Bonao, estoy esperando la grúa",3)}<div style="margin-top:auto">${btn("Avisar a Transportación",4,"ancho")}</div>`),
  consejo:"Tú no pasas el envío a otro chofer: eso lo decide Transportación. Si te pasan un envío a ti, lo verás en Mis envíos para confirmar."};

T.choferLoTengo = { t:"Reconocer un retiro declarado", c:"Si te llevaste un envío sin confirmarlo en el teléfono.",
  pasos:["En <q>Mis envíos</q> verás el aviso <q>Quien te entregó declaró que retiraste…</q>.",
         "Si de verdad lo tienes, pulsa <q>Lo tengo</q>.",
         "Si te falta algo, avisa a Transportación."],
  pantalla:()=>tel(`<div class="mk-aviso" data-p="1">Quien te entregó declaró que retiraste <b>ENV-…1032</b> sin confirmar. Confirma que lo tienes; si te falta algo, avisa a Transportación.</div>${btn("Lo tengo",2,"accion ancho")}`)};

T.choferHistorial = { t:"Ver lo que entregaste", c:"Para revisar días anteriores.",
  pasos:["En <q>Mis envíos</q>, pulsa <q>Mi historial</q>.",
         "Elige <q>Hoy</q>, <q>7 días</q>, <q>30 días</q> o pon las fechas en <q>Desde</q> y <q>Hasta</q>.",
         "Verás cada entrega con su hora y resultado: <q>Entregado</q>, <q>Rechazado</q>, <q>Reasignado</q> o <q>QR vencido</q>."],
  pantalla:()=>tel(`<b>Mi historial</b><div class="mk-seg" data-p="2"><span class="on">Hoy</span><span>7 días</span><span>30 días</span></div>
    <div class="mk-card" data-p="3"><small style="color:var(--muted)">Miércoles 3/12</small><span>10:42 · ENV-…1032 · Entregado</span><span style="color:var(--muted)">Santiago → Tecnología</span></div>`)};

/* Trámite y Archivo */
T.tramiteRecoger = { t:"Recoger en Transportación", c:"Cuando te llega el aviso de que hay equipos por recoger.",
  pasos:["En la pantalla de inicio, en <q>Por recoger en Transportación</q>, marca los envíos que vas a llevar.",
         "Pulsa <q>Verificar y recoger (N)</q>.",
         "Revisa cada equipo y marca <q>Recibido</q>, <q>Incompleto</q> (está, pero le falta algo), <q>Dañado</q> o <q>Falta</q> (no está). Si no es Recibido, escribe qué pasó.",
         "Pulsa <q>Confirmar recogida</q> y luego <q>Sí, los recojo</q>. Ahora los ves en <q>Llevo encima</q>."],
  estado:"RECIBIDO_TRAMITE_ARCHIVO",
  pantalla:()=>tel(`<div class="mk-seccion">Por recoger en Transportación (2)</div>
    <div class="mk-card" data-p="1"><div class="mk-fila"><span class="mk-casilla si"></span><span>ENV-…1032 · Santiago · 2 equipos<br><small style="color:var(--muted)">Llegó hace 25 min</small></span></div></div>
    <div class="mk-card"><div class="mk-fila"><span class="mk-casilla"></span><span>ENV-…1027 · Baní · 1 equipo<br><small style="color:var(--muted)">Llegó el sábado</small></span>${semaforo("Atención · 5 h")}</div></div>
    ${btn("Verificar y recoger (1)",2,"accion ancho")}
    <div class="mk-card"><b>ENV-…1032 · Santiago</b><span>Laptop · Serial 7H2K91</span>${seg("Recibido",3)}<span>Monitor · Serial CN4421</span>${seg("Incompleto")}</div>
    ${btn("Confirmar recogida",4,"accion ancho")}`,"Luisa R."),
  consejo:"Ningún equipo viene marcado: revisa cada uno. Los incompletos y dañados te los llevas igual. Si Transportación reportó todos los equipos como faltantes, recoge el envío igual: Tecnología lo cierra con incidencia. Una tarjeta con <q>Atención</q> o <q>Atrasado</q> lleva mucho tiempo esperando: recógela primero."};

T.tramiteEntregar = { t:"Entregar en Tecnología con tu código", c:"Cuando llegas a Tecnología con lo que llevas encima.",
  pasos:["En <q>Llevo encima</q>, deja marcados los envíos que entregas.",
         "Pulsa <q>Entregué en Tecnología (N)</q> y luego <q>Sí, los entregué</q>.",
         "Aparece un QR con un código corto. Muéstraselo a soporte técnico para que lo escanee con su celular. Si no puede, díctale el código.",
         "Espera a ver <q>✅ Recibido por…</q>. Recién ahí dejas de responder por los equipos."],
  estado:"ENTREGADO_TECNOLOGIA",
  pantalla:()=>tel(`<div class="mk-seccion">Llevo encima (1)</div>
    <div class="mk-card" data-p="1"><div class="mk-fila"><span class="mk-casilla si"></span><span>ENV-…1032 · Lo recogiste hace 40 min</span></div></div>
    ${btn("Entregué en Tecnología (1)",2,"accion ancho")}
    ${panelCodigo("Entrega en Tecnología",41,"P4T 9WE",3,3)}
    <div class="mk-aviso ok" data-p="4">✅ Recibido por Carlos Díaz 2:10.</div>`,"Luisa R."),
  consejo:"Lo que entregaste y Tecnología aún no confirma está en «Por confirmar en Tecnología». Ahí puedes volver a mostrar el código o generar uno nuevo si venció."};

T.tramiteNombre = { t:"Entregar en nombre de un compañero", c:"Un compañero dejó los equipos en Tecnología y no lo marcó.",
  pasos:["En <q>De mis compañeros</q>, busca el envío y pulsa <q>Entregar en nombre de…</q>.",
         "Escribe el <q>Motivo</q>, por ejemplo <q>no está hoy y los equipos ya están en Tecnología</q>.",
         "Pulsa <q>Sí, se entregó</q>. Aparece el QR para que soporte técnico confirme. Hasta entonces respondes tú."],
  estado:"ENTREGADO_TECNOLOGIA",
  pantalla:()=>tel(`<div class="mk-seccion">De mis compañeros (1)</div>
    <div class="mk-card" data-p="1"><span>ENV-…1029 · Lo lleva Pedro G. · recogido hace 3 h</span>${btn("Entregar en nombre de…","","sec")}</div>
    <div class="mk-card" data-p="2"><b>Entregar en nombre de Pedro G.</b>${campo("Motivo (obligatorio)","No está hoy y los equipos ya están en Tecnología")}</div>${btn("Sí, se entregó",3,"accion ancho")}`,"Luisa R."),
  consejo:"El motivo queda en el registro del envío y en el historial aparece como «Entregado en nombre de otro»."};

T.tramiteAvisos = { t:"Ver tus avisos e historial", c:"Para saber qué hay pendiente y qué hiciste.",
  pasos:["Toca la campana arriba: abre <q>Notificaciones</q>. Los avisos azules son para recoger, los ámbar son demoras y los rojos, problemas.",
         "Toca un aviso, por ejemplo <q>Ver por recoger</q>, para ir directo a lo que hay que hacer. Al abrirlo sale de tu campana. Un aviso que solo informa, como un faltante, dice <q>Marcar como leída</q>: al tocarlo sale de la lista y sigues leyendo los demás. <q>Marcar todas como leídas</q>, al final de la lista, la vacía de un toque.",
         "Abajo del panel puedes encender o apagar el <q>Sonido de notificaciones</q> en tu teléfono.",
         "Para ver lo que recogiste y entregaste, pulsa <q>Mi historial</q> y elige las fechas."],
  pantalla:()=>tel(`<b>Notificaciones</b><div class="mk-card" data-p="1" style="border-left:4px solid var(--info)"><b>Envío disponible</b><span>ENV-…1032 llegó a Transportación.</span><span style="color:var(--primary);font-weight:600" data-p="2">Ver por recoger</span></div>
    <div class="mk-card" style="border-left:4px solid var(--warn)"><b>Traslado demorado</b><span>ENV-…1029 lleva 2 h en traslado.</span></div>
    <div class="mk-fila" data-p="3"><span>Sonido de notificaciones</span><span class="mk-interruptor"></span></div>`,"Luisa R."),
  consejo:"Los avisos de <q>sin recoger</q> y <q>traslado demorado</q> cuentan solo los días laborables: los domingos y los feriados no suman horas. Un envío que llegó el sábado no te avisa el domingo."};

T.tramiteSupervision = { solo:["admin"], t:"Supervisar Trámite y Archivo", c:"Solo el administrador: para ver lo pendiente de todo Trámite y Archivo.",
  pasos:["En el menú <q>Trámite y Archivo</q>, entra a <q>Por recoger y en traslado</q>.",
         "Elige un <q>Usuario</q> o deja <q>Todos los usuarios</q>. Toca una tarjeta del resumen para ver solo esa parte.",
         "En <q>Por confirmar en Tecnología</q> puedes <q>Mostrar código</q> o <q>Generar código nuevo</q> si quien entregó no puede. Queda registrado.",
         "En <q>Historial</q> ves lo que recogió y entregó cada persona, por fechas."],
  consejo:"Es solo consulta: recoger y entregar lo hace el personal de Trámite y Archivo."};

/* Tecnología */
T.tecRecibirTramite = { t:"Recibir lo que trae Trámite y Archivo", c:"Cuando Trámite y Archivo llega con equipos y te muestra su código.",
  pasos:["Escanea el QR del teléfono de Trámite con la cámara de tu teléfono. O entra a <q>En revisión</q> y pulsa <q>Recibir de Trámite</q>, luego <q>Escanear QR</q>.",
         "Si la cámara no lo lee, escribe el código en <q>Código de la entrega</q> y pulsa <q>Buscar</q>.",
         "Revisa cada equipo. Todo empieza como <q>Recibido</q>: cambia solo lo que llegó mal a <q>Incompleto</q>, <q>Dañado</q> o <q>Falta</q> y escribe qué pasó.",
         "Pulsa <q>Confirmar recepción</q> y luego <q>Sí, lo recibí</q>. El envío queda en Tecnología."],
  estado:"RECIBIDO_TECNOLOGIA",
  pantalla:()=>verificacion("tecnologia","En revisión","Recibir de Trámite","Lo trae",[3,3,4]),
  consejo:"Si algún equipo llegó con problema, el envío se cierra como «Recibido con incidencia» y el caso del equipo sigue abierto. Un equipo que ya venía con problema de antes empieza marcado así y no se le reporta otra vez a Trámite. Si un envío de la entrega no llegó, marca «No llegó, dejar pendiente»."};

T.tecVerificar = { t:"Verificar un envío equipo por equipo", c:"Para los envíos de En revisión o Por recibir que no vienen con código.",
  pasos:["En <q>En revisión</q> (o <q>Por recibir</q>), pulsa el check <q>Verificar equipos y completar recepción</q> del envío.",
         "En cada equipo marca <q>Conforme</q> o <q>Con incidencia</q>.",
         "Si es incidencia, escribe en <q>Descripción de la incidencia</q> qué encontraste: daño, faltante, no enciende…",
         "Pulsa <q>Completar recepción</q> y confírmalo."],
  estado:"RECIBIDO_TECNOLOGIA",
  pantalla:()=>web("tecnologia","En revisión",`<div class="mk-fila"><div class="mk-h">En revisión</div>${btn("Recibir de Trámite","","sec")}${btn("Recibir todos conformes","","accion")}</div>
    ${tabla("1fr 1.3fr auto",["Envío","Estado","Acciones"],[fila("",[`<span>ENV-…1036</span>`,mkchip("EN_REVISION"),btn("✓")],1)])}
    <div class="mk-card"><b>Monitor HP E24</b><div class="mk-fila" data-p="2">${btn("Conforme","","sec")}${btn("Con incidencia")}</div>${campo("Descripción de la incidencia","Pantalla rayada en la esquina",3)}</div>
    <div class="mk-fila" style="justify-content:flex-end">${btn("Completar recepción",4,"accion")}</div>`),
  consejo:"Es un estado final: después de completar no admite cambios. Revisa bien antes de confirmar."};

T.tecPrivado = { t:"Recibir un envío privado", c:"Cuando una persona trae los equipos directo desde la filial.",
  pasos:["Entra a <q>Por recibir</q>.",
         "Pulsa el check <q>Recibir equipos</q> en el envío.",
         "Marca cada equipo <q>Conforme</q> o <q>Con incidencia</q> y pulsa <q>Completar recepción</q>."],
  estado:"RECIBIDO_TECNOLOGIA",
  pantalla:()=>web("tecnologia","Por recibir",`<div class="mk-h">Por recibir</div><div class="mk-sub">Envíos por transporte privado que llegan directo desde la filial</div>
    ${tabla("1fr 1fr 1fr auto",["Envío","Transporte","Estado",""],[fila("",[`<span>ENV-…1036</span>`,`<span>Privado</span>`,mkchip("EN_TRANSITO"),btn("✓")],2)])}`)};

T.tecTodos = { t:"Recibir varios envíos conformes de una vez", c:"Cuando llegaron varios envíos y todo vino bien.",
  pasos:["En <q>Por recibir</q> o <q>En revisión</q>, pulsa <q>Recibir todos conformes</q>.",
         "Lee cuántos envíos se recibirán y cuáles quedan fuera.",
         "Pulsa <q>Recibir N</q>."],
  estado:"RECIBIDO_TECNOLOGIA",
  consejo:"Quedan fuera los envíos con incidencias reportadas (se revisan uno a uno) y los que entregó Trámite y Archivo (se reciben en «Recibir de Trámite» con su código)."};

T.tecRespaldo = { t:"Recibir un envío que Trámite no recogió", c:"Solo si Trámite y Archivo no puede recogerlo y el equipo urge.",
  pasos:["En <q>En revisión</q>, abre la tarjeta <q>Sin recoger por Trámite (respaldo)</q> con <q>Mostrar</q>.",
         "Pulsa <q>Recibir sin Trámite (pide el motivo)</q>.",
         "Escribe el motivo y pulsa <q>Continuar con la recepción</q>. Trámite y Archivo recibe un aviso con tu motivo.",
         "Verifica cada equipo y pulsa <q>Completar recepción</q>."],
  estado:"RECIBIDO_TECNOLOGIA"};

T.tecPendientes = { t:"Retirar envíos que llegaron sin chofer", c:"Tu pantalla de inicio: «Equipos pendientes».",
  pasos:["Al entrar, el sistema abre <q>Equipos pendientes</q>: envíos que llegaron a la sede sin chofer a cargo.",
         "Pulsa el check <q>Recibir equipos</q>, revisa la lista de equipos y pulsa <q>Confirmar recepción</q>.",
         "El envío pasa a <q>En revisión</q>, donde lo verificas equipo por equipo."],
  estado:"EN_REVISION"};

T.tecDevolver = { t:"Devolver equipos a una filial", c:"Cuando los equipos ya están revisados.",
  pasos:["Entra a <q>Nuevo envío a filial</q>. Siempre sale de la sede.",
         "Elige la filial en <q>Destino</q>. La lista <q>Equipo</q> muestra los equipos de esa filial que esperan en Tecnología.",
         "Elige el equipo. Si tenía un caso abierto, el <q>Ticket</q> viene heredado; si no, escríbelo. Pulsa <q>Agregar</q>.",
         "Pulsa <q>Guardar envío</q> y luego <q>Crear envío</q>.",
         "Lleva los equipos a Transportación. En el detalle del envío pulsa el botón verde <q>Entregado a transportación</q>, arriba junto a <q>Actualizar</q>, y confirma. Transportación le asigna el chofer."],
  estado:"EN_TRANSPORTACION",
  pantalla:()=>web("tecnologia","Nuevo envío a filial",`<div class="mk-h">Crear envío</div>
    <div class="mk-card"><div class="mk-fila" data-p="2">${campo("Origen *","Tecnología")}${campo("Destino *","Filial Azua")}</div><small style="color:var(--muted)">Los envíos de Tecnología salen siempre de la sede.</small></div>
    <div class="mk-card"><b>Equipos</b><div class="mk-fila" data-p="3">${campo("Equipo *","7H2K91 · Dell Latitude 5440")}${campo("Ticket *","48213 (heredado)")}${btn("Agregar","","sec")}</div></div>
    <div class="mk-fila" style="justify-content:flex-end">${btn("Guardar envío",4,"accion")}${btn("Entregado a transportación",5,"accion")}</div>`),
  consejo:"No se pueden mezclar equipos de filiales distintas: haz un envío por filial. Si cambias el destino, la lista de equipos se vacía."};

T.tecAvisos = { t:"Revisar avisos, revisados e incidencias", c:"Al empezar el día.",
  pasos:["En <q>Notificaciones</q> ves los avisos pendientes. Toca el ojo para ir a donde se atiende.",
         "En <q>Revisados</q> consultas los envíos que ya recibiste.",
         "En <q>Equipos en Tecnología</q> buscas los equipos que están físicamente en Tecnología.",
         "En <q>Incidencias</q> buscas por descripción, número de envío o tipo."],
  pantalla:()=>web("tecnologia","Notificaciones",`<div class="mk-h">Notificaciones de Tecnología</div>
    ${tabla("1.2fr 1.5fr .8fr auto",["Notificación","Mensaje","Envío",""],[fila("",[`<span>Envío entregado por Trámite</span>`,`<span>Luisa R. lo dejó en Tecnología</span>`,`<span>…1032</span>`,`<span style="color:var(--primary)">👁</span>`],1)])}`)};

/* Custodia */
T.custodiaMonitor = { t:"Vigilar la custodia", c:"Para saber quién tiene cada envío y detectar problemas.",
  pasos:["Entra a <q>Monitor de custodia</q>.",
         "Mira las tarjetas de arriba: <q>escaneados sin confirmar</q>, <q>intentos no autorizados hoy</q>, <q>retiros declarados hoy</q> y <q>alertas abiertas</q>. Toca una para ver solo esos eventos.",
         "En <q>Choferes con envíos a su cargo</q>, toca un chofer para ver solo sus movimientos.",
         "Filtra por fechas, filial, chofer, evento o envío y pulsa <q>Buscar</q>.",
         "Toca el número de un envío para ver su <q>Línea de tiempo</q> completa."],
  pantalla:()=>web("admin","Monitor de custodia",`<div class="mk-fila"><div class="mk-h">Monitor de custodia</div>${btn("Exportar","","sec")}</div>
    <div class="mk-fila" data-p="2">${kpi("escaneados sin confirmar",1)}${kpi("intentos no autorizados hoy",0)}${kpi("retiros declarados hoy",1)}${kpi("alertas abiertas",2)}</div>
    <div class="mk-card" data-p="3"><b>Choferes con envíos a su cargo</b><span>Alexander Matos · 3 envíos · Último movimiento: hace 20 min</span></div>
    <div class="mk-fila" data-p="4">${campo("Desde","26/11/2026")}${campo("Chofer","Todos los choferes")}${campo("Evento","Todos los eventos")}${btn("Buscar")}</div>`),
  consejo:"«Exportar» descarga un archivo con los eventos filtrados, para abrirlo en Excel. Los eventos con ubicación tienen el enlace «Ver en mapa»."};

/* Dashboard */
T.dashboard = { t:"Ver el tablero general", c:"Para conocer el movimiento de envíos de todo el sistema.",
  pasos:["Entra a <q>Dashboard</q>: se abre el <q>Dashboard operativo</q>.",
         "Arriba eliges de quién son los envíos: <q>Vista global</q> (o <q>Vista de grupo</q>, si tu puesto ve solo su área) cuenta todo lo que puedes ver; <q>Vista personal</q>, solo los envíos que solicitaste tú.",
         "En <q>Tablero</q> eliges el módulo: <q>Dashboard general</q>, <q>Transportación</q> (los que pasan por Transportación), <q>Tecnología</q> (los que van hacia Tecnología), <q>Incidencias</q> (los que tienen alguna) o <q>Equipos</q>, que cuenta equipos en vez de envíos.",
         "Las tarjetas cuentan lo elegido: <q>Total de envíos</q>, <q>En tránsito</q>, <q>Incidencias</q>, <q>Pendientes de recepción</q>… Toca una para abrir la lista de esos envíos.",
         "Los gráficos y los <q>Últimos envíos</q> también siguen lo elegido.",
         "Usa <q>Pantalla completa</q> para proyectarlo en una reunión."],
  pantalla:()=>web("admin","Dashboard",`<div class="mk-fila"><div class="mk-h">Dashboard operativo</div>${btn("Pantalla completa",6,"sec")}</div>
    <div class="mk-fila">${filtros([["Vista global","on"],["Vista personal"]],2)}<span class="mk-buscar" data-p="3">Tablero: Transportación ▾</span></div>
    <div class="mk-fila" data-p="4">${kpi("Total de envíos",412)}${kpi("En tránsito",9)}${kpi("Incidencias",6)}</div>
    <div class="mk-card" data-p="5"><b>Evolución de envíos en los últimos 12 meses</b><div style="display:flex;align-items:flex-end;gap:6px;height:64px">${[40,52,48,60,58,70,66,75,72,80,78,86].map(h=>`<span style="flex:1;height:${h}%;background:var(--nav);border-radius:3px 3px 0 0"></span>`).join("")}</div></div>`)};

/* Catálogos */
T.filiales = { t:"Agregar o editar una filial", c:"Cuando abre un centro nuevo o cambia su nombre.",
  pasos:["Entra a <q>Catálogos</q> y luego a <q>Filiales</q>. Cada centro tiene su tarjeta; arriba puedes buscar por nombre, código o id de AuthManager y filtrar por <q>Activos</q> o <q>Deshabilitados</q>.",
         "Pulsa <q>Agregar centro</q>. En la ventana elige el <q>Tipo</q> (Filial o Tecnología) y llena <q>Nombre</q> y <q>Código de centro</q>. Si es filial, también el <q>Id en AuthManager</q>.",
         "Pulsa <q>Crear centro</q>. Para cambiar uno existente, pulsa <q>Editar</q> en su tarjeta y luego <q>Guardar cambios</q>.",
         "Para que una filial deje de aparecer en envíos nuevos, pulsa <q>Deshabilitar</q> en su tarjeta. Los envíos que ya tiene no se tocan."],
  pantalla:()=>web("admin","Filiales",`<div class="mk-h">Filiales</div>
    <div class="mk-fila" data-p="1">${buscador("Buscar por nombre, código o id de AuthManager…")}${btn("Agregar centro",2)}</div>
    ${filtros([["Todos 35","on"],["Activos 34"],["Deshabilitados 1"],["Sin id de AuthManager 1","rojo"]])}
    <div class="mk-tarjetas">
      ${tarjeta(TONO.azul,"🏢","Santiago","Código STI",`<span>Filial · AuthManager 12</span><div class="mk-fila">${btn("Editar",3,"sec")}${btn("Deshabilitar",4,"sec")}</div>`)}
      ${tarjeta(TONO.oscuro,"▦","Tecnología","Código TEC",`<span>Tecnología</span><div class="mk-fila">${btn("Editar","","sec")}${btn("Deshabilitar","","sec")}</div>`)}
    </div>
    <div class="mk-card" data-p="2"><b>Agregar centro</b><div class="mk-seg"><span class="on">Filial</span><span>Tecnología</span></div><div class="mk-fila">${campo("Nombre *","Higüey")}${campo("Código de centro *","HIG")}${campo("Id en AuthManager *","27")}</div></div>`),
  consejo:"El Id en AuthManager es lo que permite que los usuarios de esa filial vean sus envíos. No se cambia al editar: lo ajusta Tecnología en la base de datos. Si aparece el filtro rojo «Sin id de AuthManager», esas filiales no tienen id y sus usuarios no pueden entrar: avísale a Tecnología."};

/* Configuración */
T.configValores = { t:"Cambiar un tiempo o un límite", c:"Por ejemplo, cuánto dura un código o cuántos envíos lleva una salida.",
  pasos:["Entra a <q>Configuración</q> y elige la sección a la izquierda: <q>Alertas de custodia</q>, <q>Códigos QR</q>, <q>Límites de operación</q> o <q>Notificaciones</q> (cada cuántos segundos se actualizan las pantallas).",
         "Ajusta el valor con <q>−</q> y <q>+</q> o escribiéndolo. Debajo verás el rango permitido y quién lo cambió la última vez.",
         "Pulsa <q>Guardar</q>, revisa el cambio (<q>Pasa de X a Y</q>) y pulsa <q>Guardar cambio</q>."],
  pantalla:()=>web("admin","Configuración",`<div class="mk-h">Configuración</div>
    <div class="mk-fila" style="align-items:flex-start"><div class="mk-card" style="flex:.7" data-p="1"><b>Alertas de custodia</b><b>Días laborables</b><b style="color:var(--primary)">Códigos QR</b><b>Límites de operación</b><b>Plan del día</b><b>Notificaciones</b></div>
    <div class="mk-card"><b>Códigos QR</b><div class="mk-fila" data-p="2"><span>Código del chofer en la sede</span>${campo("","30 minutos")}</div><small style="color:var(--muted)">Entre 5 minutos y 7 días.</small><div class="mk-fila" style="justify-content:flex-end">${btn("Guardar",3)}</div></div></div>`),
  consejo:"Cada cambio pide confirmación y queda en el «Historial de cambios». Los códigos que ya se mostraron vencen a la hora que tenían."};

T.configDias = { t:"Marcar los días laborables y los feriados", c:"Para que las alertas en horas no cuenten los domingos ni los feriados.",
  pasos:["En <q>Configuración</q>, entra a <q>Días laborables</q>. Arriba está el interruptor <q>Las alertas en horas cuentan solo los días laborables</q>: encendido, los días no laborables y los feriados no suman horas.",
         "En <q>Días de la semana</q>, marca los días que se trabajan (de lunes a sábado si no se cambió) y pulsa <q>Guardar días</q>. Un día laborable cuenta completo, las 24 horas.",
         "Para un feriado, elige la fecha, escribe el nombre, por ejemplo <q>Día de la Independencia</q>, y pulsa <q>Agregar feriado</q>.",
         "Con el lápiz cambias el nombre de un feriado; con la papelera lo quitas. Cada cambio pide confirmación."],
  pantalla:()=>web("admin","Configuración",`<div class="mk-h">Días laborables</div>
    <div class="mk-card" data-p="1"><div class="mk-fila" style="justify-content:space-between"><span><b>Las alertas en horas cuentan solo los días laborables</b><br><small style="color:var(--muted)">Los días no laborables y los feriados no suman.</small></span><span class="mk-interruptor"></span></div></div>
    <div class="mk-card" data-p="2"><b>Días de la semana</b><div class="mk-fila">${["Lun","Mar","Mié","Jue","Vie","Sáb"].map(d=>`<span><span class="mk-casilla si"></span> ${d}</span>`).join("")}<span><span class="mk-casilla"></span> Dom</span></div></div>
    <div class="mk-card"><div class="mk-fila" data-p="3">${campo("Fecha","27/02/2027")}${campo("Nombre","Día de la Independencia")}${btn("Agregar feriado")}</div>
    <b>Días feriados</b><div class="mk-fila" data-p="4" style="justify-content:space-between"><span>Navidad · 25/12/2026</span><span>✎ 🗑</span></div></div>`),
  consejo:"Solo cambian las alertas en horas: recepción en la filial y recogida y traslado de Trámite y Archivo. Las de minutos y los códigos siguen con el reloj. El feriado vale para esa fecha y ese año: los que se mueven cada año se agregan de nuevo."};

T.configAvisos = { t:"Decidir qué avisos llegan y a quién", c:"Para apagar un aviso, mandarlo a otra área o dejarlo sin sonido.",
  pasos:["En <q>Configuración</q>, entra a <q>Notificaciones</q>. Arriba está <q>Actualización de las pantallas</q>: cada cuántos segundos se actualizan solas las pantallas abiertas (30 si no se cambió).",
         "Debajo está el interruptor general del sonido. Apagado, ningún aviso suena para nadie.",
         "Más abajo, en <q>Avisos, uno por uno</q>, cada fila es un tipo de aviso. <q>Activo</q> apagado: el aviso no se crea para nadie.",
         "Marca o desmarca las áreas que lo reciben: <q>Tecnología</q>, <q>Transportación</q>, <q>Trámite</q> o <q>Filial</q>. Filial es la filial del envío, nunca todas.",
         "<q>Suena</q> apagado: el aviso llega a la campana sin tono. Cada cambio pide confirmación."],
  pantalla:()=>web("admin","Configuración",`<div class="mk-h">Notificaciones</div>
    <div class="mk-card" data-p="1"><div class="mk-fila" style="justify-content:space-between"><span>Actualización de las pantallas</span>${campo("","30 segundos")}</div></div>
    <div class="mk-card" data-p="2"><div class="mk-fila" style="justify-content:space-between"><b>Las notificaciones nuevas suenan</b><span class="mk-interruptor"></span></div></div>
    ${tabla("1.6fr .6fr .6fr .6fr .6fr .6fr .6fr",["Aviso","Activo","Tecn.","Transp.","Trámite","Filial",`<span data-p="5">Suena</span>`],[
      fila("",[`<span>Equipos por recoger en Transportación</span>`,`<span class="mk-interruptor"></span>`,`<span class="mk-casilla"></span>`,`<span class="mk-casilla"></span>`,`<span class="mk-casilla si"></span>`,`<span class="mk-casilla"></span>`,`<span class="mk-interruptor"></span>`],3),
      fila("",[`<span>Entrega del chofer por recibir en la filial 🔒</span>`,`<span class="mk-interruptor"></span>`,`<span class="mk-casilla"></span>`,`<span class="mk-casilla si"></span>`,`<span class="mk-casilla"></span>`,`<span class="mk-casilla si"></span>`,`<span class="mk-interruptor no"></span>`],4)])}`),
  consejo:"Los avisos con candado no se pueden apagar porque llevan a quien debe actuar (por ejemplo, al código de entrega). En ellos sí puedes agregar áreas, pero no quitar la que actúa. Un cambio vale para los avisos que se creen después. El administrador ve en su campana todos los avisos que se crean, también los que van solo a una filial, como <q>por recibir en filial</q>, una sola vez cada uno."};

T.configNombres = { t:"Cambiar el nombre de un estado", c:"Cuando el nombre de un paso del envío confunde.",
  pasos:["En <q>Configuración</q>, entra a <q>Nombres de los estados</q>. Arriba están los <q>Estados en uso</q>, en el orden del recorrido; abajo, los <q>Retirados</q>, que siguen apareciendo en envíos viejos.",
         "Cambia el <q>Nombre</q> y, si quieres, la <q>Descripción</q>.",
         "Pulsa <q>Guardar</q> y confirma. El nombre nuevo sale en todas las etiquetas, listas y filtros."],
  pantalla:()=>web("admin","Configuración",`<div class="mk-h">Nombres de los estados</div>
    <div class="mk-card" data-p="1"><b>Estados en uso</b><div class="mk-fila" data-p="2"><code>INCIDENCIA_TRANSPORTACION</code>${campo("Nombre","En camino con incidencia")}${campo("Descripción (opcional)","Hubo un problema en el camino")}</div>
    <div class="mk-fila" style="justify-content:flex-end">${btn("Deshacer","","sec")}${btn("Guardar",3)}</div></div>
    <small style="color:var(--muted)">El historial conserva el nombre que tenía el estado en cada momento.</small>`),
  consejo:"Solo cambia lo que se lee: el flujo, los filtros y los reportes siguen igual. El historial de cada envío conserva el nombre que tenía el estado en cada momento, así que un mismo estado puede verse con dos nombres según cuándo pasó. Cada estado debe tener un nombre propio."};

T.configTiempos = { t:"Fijar cuánto puede tardar cada etapa", c:"Para que los envíos que se quedan parados se marquen en atención o atrasados.",
  pasos:["En <q>Configuración</q>, entra a <q>Tiempos por etapa</q>. Cada fila es un paso del envío, en el orden del recorrido.",
         "Escribe las horas de <q>Atención</q> y de <q>Atrasado</q>. Atrasado debe ser mayor que Atención. Vacío = esa etapa no avisa.",
         "Pulsa <q>Guardar</q> y confirma.",
         "Desde ahí, los envíos que pasan ese tiempo llevan la etiqueta <q>Atención · 5 h</q> o <q>Atrasado · 2 d</q> en la lista de Envíos, en Envíos en ruta y en Trámite, y el tablero de Transportación cuenta los atrasados."],
  pantalla:()=>web("admin","Configuración",`<div class="mk-h">Tiempos por etapa</div>
    <div class="mk-card" data-p="1"><b>Etapas del envío</b><div class="mk-fila" data-p="2"><span style="flex:1.4"><b>Recibido por transportación</b></span>${campo("Atención","4 h")}${campo("Atrasado","24 h · 1 d")}</div>
    <div class="mk-fila"><span style="flex:1.4"><b>En tránsito</b></span>${campo("Atención","Sin aviso")}${campo("Atrasado","Sin aviso")}</div>
    <div class="mk-fila" style="justify-content:flex-end">${btn("Guardar",3)}</div></div>
    <div class="mk-fila" data-p="4">${semaforo("Atención · 5 h")}${semaforo("Atrasado · 2 d",true)}</div>`),
  consejo:"El tiempo se cuenta desde que el envío entró al paso en que está, y empieza de nuevo si vuelve a entrar. Con <q>Días laborables</q> encendido se cuentan solo las horas laborales. Al principio todas las etapas están vacías: nada se marca hasta que pongas tiempos."};

T.configInterruptores = { t:"Encender o apagar una función", c:"Plan del día obligatorio, transporte privado, validación con GLPI y sonido.",
  pasos:["En <q>Configuración</q>, elige la sección: <q>Plan del día</q>, <q>Transporte privado</q>, <q>Validación con GLPI</q> o <q>Notificaciones</q> (el sonido general).",
         "Lee qué pasa con la función encendida y apagada.",
         "Toca el interruptor y confirma en el mensaje."],
  pantalla:()=>web("admin","Configuración",`<div class="mk-h">Configuración</div>
    <div class="mk-card" data-p="2"><b>Plan del día obligatorio</b><span style="color:var(--muted)">Encendido: la filial solo ve a los choferes de su ruta de hoy. Si hoy no tiene chofer, crea el envío sin chofer y puede pedir un viaje de emergencia.</span><div class="mk-fila"><span>Plan del día obligatorio</span><span class="mk-interruptor" data-p="3"></span></div></div>
    <div class="mk-card"><b>Transporte privado</b><div class="mk-fila"><span>Las filiales pueden enviar por su cuenta</span><span class="mk-interruptor"></span></div></div>`),
  consejo:"Con la validación con GLPI apagada, los tickets entran «sin validar» y todos los que crean envíos ven un aviso. Al encenderla, valídalos con «Validar todos»."};

T.configCatalogos = { t:"Mantener los tipos y los parentescos", c:"Las listas que se eligen en los formularios.",
  pasos:["En <q>Configuración</q>, entra a <q>Tipos de equipo</q> o <q>Tipos de incidencia</q>. Los parentescos están en <q>Transporte privado</q>, debajo del interruptor, y solo aparecen con el transporte privado activo.",
         "Escribe el nombre nuevo. En incidencias elige el grupo: <q>Problemas del viaje</q> o <q>Problemas con los equipos</q>.",
         "Pulsa <q>Agregar tipo</q> (o <q>Agregar parentesco</q>) y confirma.",
         "Para renombrar, usa el lápiz. Para que deje de ofrecerse, apaga su interruptor: no se borran."],
  pantalla:()=>web("admin","Configuración",`<div class="mk-h">Transporte privado · Parentescos</div>
    <div class="mk-card"><div class="mk-fila" data-p="2">${campo("","Abuelo/a")}${btn("Agregar parentesco",3)}</div>
    <div class="mk-fila" style="justify-content:space-between"><span>Madre</span><span>✎ <span class="mk-interruptor" style="display:inline-block;vertical-align:middle"></span></span></div>
    <div class="mk-fila" style="justify-content:space-between" data-p="4"><span>Vecino/a <small style="color:var(--muted)">· No se ofrece en envíos nuevos</small></span><span>✎ <span class="mk-interruptor no" style="display:inline-block;vertical-align:middle"></span></span></div></div>`),
  consejo:"El grupo de una incidencia no se cambia después. Los tipos del sistema llevan un candado: se pueden renombrar y desactivar, pero no borrar. Un envío guarda el parentesco tal como estaba: renombrar o desactivar uno no cambia los envíos viejos."};

T.configHistorial = { t:"Ver quién cambió la configuración", c:"Para revisar cambios recientes.",
  pasos:["En <q>Configuración</q>, entra a <q>Historial de cambios</q>.",
         "Filtra por sección o deja <q>Todo</q>.",
         "Cada cambio muestra el valor anterior y el nuevo, quién lo hizo y a qué hora."]};

/* ---------- Módulos ---------- */
const MODULOS = [
  { id:"filial", n:"Filial", i:"filial", s:"Tu tablero, recibir y tus equipos.",
    resumen:"Es el módulo de cada filial: su tablero, lo que recibe de los choferes y sus equipos. Para crear envíos y entregarlos al chofer, la filial usa también las pantallas de Envíos.",
    quien:"Filial",
    pantallas:[["Dashboard (Mi filial)","Tablero de la filial: envíos por etapa, alertas y equipos fuera."],["Crear envío","Registra un envío a Tecnología."],["Mis envíos","Lista y detalle de los envíos de la filial."],["Recibir envíos","Recibe lo que trae el chofer con su QR o su código."],["Mis equipos","Equipos de la filial, en el local y fuera."]],
    tareas:["tablero","crearEnvio","entregarChofer","recibirFilial","recibirSinCodigo","emergencia","privado","verEnvio","equiposFuera"]},
  { id:"envios", n:"Envíos", i:"envios", s:"Crear, entregar y seguir envíos.",
    resumen:"Aquí se crean los envíos, se entregan al chofer con el QR y se sigue su historia completa: estado, quién lo tiene, línea de tiempo e incidencias.",
    quien:"Filial (como «Mis envíos»), Transportación y Administrador. Tecnología abre el detalle de un envío desde sus propias pantallas",
    pantallas:[["Todos los envíos","Lista con filtro avanzado. La filial la ve como «Mis envíos»."],["Crear envío","Formulario del envío: general, transporte y equipos."],["Detalle del envío","Estado, quién lo tiene, entrega al chofer y las pestañas Resumen, Equipos, Transportación, Recepción, Historial, Línea de tiempo e Incidencias."]],
    tareas:["crearEnvio","entregarChofer","privado","emergencia","verEnvio","editarEnvio"]},
  { id:"equipos", n:"Equipos", i:"equipos", s:"Inventario, asignación y descarte.",
    resumen:"El inventario de equipos lo gobierna Tecnología: los registra, los asigna a las filiales y los descarta. Aquí también se ve dónde está cada equipo ahora mismo.",
    quien:"Tecnología y Administrador",
    pantallas:[["Todos los equipos","Inventario con «Dónde está», filial asignada y estado."],["Registrar equipo","Alta de un equipo nuevo en Tecnología."],["Descarte de equipos","Quitar un equipo de su filial o sacarlo del inventario."],["Ficha del equipo","Historial de asignaciones y de viajes del equipo; cada viaje se abre para ver cómo viajó."]],
    tareas:["buscarEquipo","asignarEquipos","registrarEquipo","descartar"]},
  { id:"transportacion", n:"Transportación", i:"transportacion", s:"Sede, choferes, flota y plan del día.",
    resumen:"Transportación recibe en la sede lo que traen los choferes, asigna choferes a los envíos que vuelven a las filiales, atiende los problemas en ruta y organiza la flota y el plan de cada día.",
    quien:"Transportación y Administrador",
    pantallas:[["Dashboard","Envíos por etapa en las dos direcciones."],["Recepción del chofer","Entregas por confirmar en la sede y envíos que el chofer no ha confirmado."],["Envíos en ruta","Lo que va en camino: problemas y cambios de chofer."],["Asignar chofer a envíos","Envíos que esperan chofer, agrupados por destino."],["Transporte","Vehículos de la institución."],["Choferes","Choferes internos y su vínculo con LogiTrack."],["Plan del día","Con qué vehículo sale cada chofer y qué filiales visita."],["Vista del chofer","Lo que tiene un chofer ahora, solo consulta."],["Historial de los choferes","Entregas terminadas por fecha y chofer."]],
    tareas:["recibirSede","asignarChofer","enRuta","confirmarNombre","recibirRespaldo","planDia","atenderEmergencia","choferes","vehiculos","vistaChofer","seguimientoTransp"]},
  { id:"chofer", n:"Chofer (teléfono)", i:"chofer", s:"Recibir con QR y entregar con código.",
    resumen:"El chofer usa una pantalla de teléfono sin menú. Ve solo lo que tiene asignado: lo que debe confirmar, lo que lleva a su cargo y lo que entregó y espera que le reciban.",
    quien:"Chofer",
    pantallas:[["Mis envíos","Por confirmar, a tu cargo, esperando que confirmen y esperando al chofer nuevo."],["Escanear QR","Abre la cámara para recibir un envío o una salida."],["Reportar problema","Avisa a Transportación de un problema en el camino."],["Mi historial","Entregas terminadas por fecha."]],
    tareas:["choferEntrar","choferRecibir","choferSalida","choferSede","choferFilial","choferProblema","choferLoTengo","choferHistorial"]},
  { id:"tramite", n:"Trámite y Archivo", i:"tramite", s:"De Transportación a Tecnología.",
    resumen:"Trámite y Archivo recoge en Transportación los equipos que van a Tecnología y los entrega allí. Usa una pantalla de teléfono sin menú, dividida en lo que hay por recoger, lo que lleva encima y lo que falta que Tecnología confirme.",
    quien:"Trámite y Archivo (el Administrador lo supervisa)",
    pantallas:[["Por recoger y en traslado","Su pantalla de inicio: por recoger, llevo encima, por confirmar en Tecnología y de mis compañeros."],["Verificar y recoger","Revisión equipo por equipo al recoger."],["Historial","Lo que recogió y entregó, por fechas."],["Notificaciones","La campana: avisos de envíos por recoger, demoras y problemas."]],
    tareas:["tramiteRecoger","tramiteEntregar","tramiteNombre","tramiteAvisos","tramiteSupervision"]},
  { id:"tecnologia", n:"Tecnología", i:"tecnologia", s:"Recibir, revisar y devolver.",
    resumen:"Tecnología recibe los equipos que llegan de las filiales, los revisa equipo por equipo y prepara los envíos de vuelta. Sus pantallas siguen el recorrido real de un equipo que llega.",
    quien:"Tecnología y Administrador",
    pantallas:[["Equipos pendientes","Pantalla de inicio: envíos que llegaron a la sede sin chofer a cargo."],["Notificaciones","Avisos pendientes de Tecnología."],["Nuevo envío a filial","Envío de vuelta de Tecnología a una filial."],["Por recibir","Envíos por transporte privado que llegan directo de la filial."],["En revisión","Envíos listos para verificar, y «Recibir de Trámite»."],["Revisados","Envíos que Tecnología ya recibió."],["Equipos en Tecnología","Equipos que están físicamente en Tecnología."],["Incidencias","Novedades registradas en envíos y equipos."]],
    tareas:["tecRecibirTramite","tecVerificar","tecPrivado","tecTodos","tecRespaldo","tecPendientes","tecDevolver","tecAvisos"]},
  { id:"custodia", n:"Custodia", i:"custodia", s:"Quién tuvo cada envío y qué pasó.",
    resumen:"El Monitor de custodia registra cada escaneo, confirmación y alerta. Sirve para saber quién tuvo cada envío en cada momento y detectar problemas a tiempo.",
    quien:"Transportación, Tecnología y Administrador. La filial ve la custodia de cada envío en su Resumen.",
    pantallas:[["Monitor de custodia","Indicadores, choferes con envíos a su cargo, filtros y eventos."]],
    tareas:["custodiaMonitor"]},
  { id:"dashboard", n:"Dashboard", i:"dashboard", s:"Tablero general del sistema.",
    resumen:"El tablero general resume toda la operación de envíos. Cada puesto tiene además su propio tablero: Mi filial, Dashboard de Transportación o Equipos pendientes de Tecnología.",
    quien:"Administrador",
    pantallas:[["Dashboard operativo","Indicadores, gráficos y últimos envíos; por vista (global o personal) y por módulo."]],
    tareas:["dashboard"]},
  { id:"catalogos", n:"Catálogos", i:"catalogos", s:"Filiales y centros.",
    resumen:"Los centros del sistema: cada filial y Tecnología. De aquí salen los orígenes y destinos de los envíos.",
    quien:"Administrador",
    pantallas:[["Filiales","Alta, edición y baja de centros."]],
    tareas:["filiales"]},
  { id:"config", n:"Configuración", i:"config", s:"Tiempos, avisos, días y funciones.",
    resumen:"Los ajustes del sistema: tiempos de alerta, días laborables y feriados, duración de los códigos, límites, qué avisos llegan a cada área, los nombres de los estados, los tiempos de cada etapa, funciones que se encienden o apagan y las listas de tipos y parentescos. Cada cambio pide confirmación y queda registrado.",
    quien:"Administrador",
    pantallas:[["Alertas de custodia","Cuándo avisar de algo pendiente."],["Días laborables","Qué días cuentan para las alertas en horas, y los feriados."],["Códigos QR","Cuánto dura cada código antes de vencer."],["Límites de operación","Envíos por salida, equipos por asignación, largo mínimo de motivos y días del historial."],["Plan del día","Si la filial solo ve a los choferes de su ruta de hoy."],["Notificaciones","Cada cuántos segundos se actualizan las pantallas, el sonido general y los avisos uno por uno: activo, áreas que lo reciben y si suena."],["Validación con GLPI","Comprobar los tickets en la mesa de ayuda."],["Transporte privado","Si las filiales pueden enviar por su cuenta y, activo, los parentescos de quien lleva el envío."],["Tipos de equipo / de incidencia","Las listas de los formularios."],["Nombres de los estados","Cómo se llama cada paso del envío."],["Tiempos por etapa","Cuándo un envío pide atención o va atrasado."],["Historial de cambios","Quién cambió qué y cuándo."]],
    tareas:["configValores","configDias","configAvisos","configTiempos","configNombres","configInterruptores","configCatalogos","configHistorial"]}
];

/* ---------- Preguntas ---------- */
const PREGUNTAS = [
  ["La cámara no lee el QR.","Escribe el código corto que sale debajo del QR. Si el teléfono no deja abrir la cámara desde LogiTrack, revisa el permiso de cámara del navegador o escanea el QR con la cámara normal del teléfono."],
  ["Dice «Ya lo está recibiendo…» al escanear.","El QR es de un solo uso y otra persona ya lo abrió. Si esa persona no va a terminar, quien entregó puede pulsar <q>Generar otro código</q>: la otra persona deja de poder confirmar."],
  ["El código venció.","Quien entrega genera uno nuevo: el chofer o Trámite y Archivo pulsan <q>Generar código nuevo</q> en su pantalla. En el QR de entrega al chofer, si vence sin escanearse, el envío vuelve a quien lo entregó y se pulsa <q>Entregar de nuevo</q>."],
  ["El chofer no puede escanear o confirmar.","Revisa en <q>Choferes</q> que esté <q>Vinculado</q>. Si su teléfono está descargado, Transportación usa <q>Confirmar en nombre del chofer</q> en la Recepción del chofer, con el motivo."],
  ["El chofer no puede mostrar su código al entregar.","En la sede, Transportación usa <q>Recibir en nombre del chofer</q> desde Envíos en ruta. En la filial, se usa <q>Recibir sin código</q> en Recibir envíos. Las dos piden un motivo."],
  ["El chofer rechazó el envío.","El envío vuelve a quien lo entregó, con el motivo que escribió el chofer. Revisa lo que falta, corrígelo y vuelve a pulsar <q>Entregar a chofer</q>. En una salida de varios envíos, solo vuelve el que rechazó."],
  ["El chofer se llevó los equipos sin confirmar.","Si el chofer ya escaneó el QR, en el detalle del envío pulsa <q>Declarar retiro sin confirmación</q> y escribe el motivo. Queda registrado y al chofer le aparece el botón <q>Lo tengo</q> para reconocerlo."],
  ["Llegó un equipo dañado, incompleto o falta uno.","Al recibir, marca ese equipo <q>Dañado</q>, <q>Incompleto</q> o <q>Falta</q> (o <q>Con incidencia</q> en Tecnología) y escribe qué pasó. Queda reportado en el tramo donde pasó y el envío se cierra con incidencia."],
  ["De varios envíos, uno no llegó.","Al recibir, marca <q>No llegó, dejar pendiente</q> en ese envío. Se recibe el resto y el que falta sigue a cargo de quien lo traía."],
  ["Hay que cambiar de chofer a mitad del camino.","Solo lo hace Transportación, desde <q>Envíos en ruta</q> o desde el detalle del envío, con <q>Cambiar chofer</q>. El chofer anterior responde hasta que el nuevo confirme."],
  ["Hoy no hay chofer para mi filial.","Crea el envío igual y pulsa <q>Solicitar viaje de emergencia</q> con el motivo. Transportación recibe el aviso y te pone en la ruta de un chofer."],
  ["El chofer marcó la entrega en la filial equivocada.","Transportación abre el envío y pulsa <q>Deshacer entrega en filial</q> con el motivo. El envío vuelve a estar en camino con el mismo chofer."],
  ["La mesa de ayuda (GLPI) no responde al buscar el ticket.","Puedes elegir el equipo de la lista igual. Si la validación está apagada, los tickets quedan sin validar y el administrador los valida después en Configuración."],
  ["Una alerta salió más tarde de lo esperado, o no salió el domingo.","Las alertas que se miden en horas (recepción en la filial, recogida y traslado de Trámite y Archivo) cuentan solo los días laborables: los domingos y los feriados no suman. Por eso un envío que llegó el sábado avisa el lunes. Los días laborables y los feriados los fija el administrador en Configuración."],
  ["No veo una opción que sale en este manual.","Cada puesto ve solo lo que le toca, y algunos botones aparecen solo en ciertos estados del envío. Si crees que te falta un permiso, pídeselo a Tecnología."]
];

/* ---------- Glosario ---------- */
const GLOSARIO = [
  ["Custodia","Quién responde por los equipos en cada momento. Pasa de unas manos a otras solo cuando quien recibe confirma en el sistema."],
  ["QR de un solo uso","El primero que lo escanea toma la entrega. Si otra persona lo intenta después, el sistema no la deja."],
  ["Código corto","Las 6 letras y números debajo del QR. Sirve igual que el QR cuando la cámara no lo lee."],
  ["Salida","Varios envíos que Transportación le da a un mismo chofer con un solo QR. Se confirman uno por uno."],
  ["Incidencia","Algo que salió mal: un equipo dañado, incompleto o que falta, o un problema en el camino."],
  ["Recibido / Incompleto / Dañado / Falta","Las cuatro opciones al recibir un equipo. Incompleto: está, pero le falta algo (la fuente, el cargador). Falta: el equipo no está."],
  ["Respaldo","Una vía para cuando lo normal no se puede, por ejemplo recibir sin código. Siempre pide un motivo y queda registrada."],
  ["Retiro declarado","Cuando quien entregó declara que el chofer se llevó los equipos sin confirmar en su teléfono."],
  ["Plan del día","Con qué vehículo sale cada chofer y qué filiales visita ese día."],
  ["Viaje de emergencia","Lo que pide una filial cuando hoy no tiene chofer y el envío no puede esperar."],
  ["Caso abierto","Un equipo que salió de su filial y aún no vuelve. Conserva su número de ticket hasta volver."],
  ["GLPI","La mesa de ayuda donde están los tickets. LogiTrack la consulta para saber qué equipo tiene cada ticket."],
  ["Día laborable","Un día que cuenta para las alertas en horas, completo, las 24 horas. De lunes a sábado si el administrador no lo cambió; los domingos y los feriados no cuentan."],
  ["Atención / Atrasado","Etiquetas de un envío que lleva mucho tiempo en el mismo paso: <q>Atención · 5 h</q> en ámbar, <q>Atrasado · 2 d</q> en rojo. Los tiempos de cada paso los fija el administrador."]
];

/* ======================================================================
   Pintar
   ====================================================================== */
const $ = id => document.getElementById(id);
const modPorId = id => MODULOS.find(m=>m.id===id);

/* ======================================================================
   Manual por puesto
   El sistema abre este manual con ?perfil=<id> (lo pone el librito del encabezado según el
   perfil del usuario) y aquí se muestra solo lo de ese puesto. Sin perfil, o con el del
   administrador (Global), se ve completo. Es ayuda, no seguridad: lo que cada uno puede hacer
   lo sigue decidiendo el sistema.
   ====================================================================== */
const PERFIL = (()=>{
  const id = new URLSearchParams(location.search).get("perfil");
  return PERFILES.find(p=>p.id===id && p.id!=="admin") || null;
})();
const MIS_MODULOS = PERFIL ? MODULOS.filter(m=>PERFIL.mods.includes(m.id)) : MODULOS;
const MIS_VIAJES = PERFIL ? VIAJES.filter(v=>v.pasos.some(p=>p[1]===PERFIL.n)) : VIAJES;
/* Tareas marcadas con `solo` (p. ej. la supervisión del administrador) no salen a otros puestos. */
const tareasDe = m => m.tareas.map((k,i)=>({k,i})).filter(({k})=>!PERFIL || !T[k].solo || T[k].solo.includes(PERFIL.id));
/* A quién le sirve cada pregunta de "Si algo sale mal", en el mismo orden que PREGUNTAS. null = a todos. */
const PREGUNTA_PARA = [null, null, null,
  ["filial","transportacion","chofer"], ["filial","transportacion","chofer"], ["filial","transportacion","chofer"],
  ["filial","transportacion"], ["filial","transportacion","tramite","tecnologia"], ["filial","transportacion","tramite","tecnologia"],
  ["filial","transportacion","chofer"], ["filial","transportacion"], ["filial","transportacion","chofer"],
  ["filial","tecnologia"], ["filial","transportacion","tramite","tecnologia"], null];
const preguntaMia = i => !PERFIL || !PREGUNTA_PARA[i] || PREGUNTA_PARA[i].includes(PERFIL.id);
/* Lo básico que no aplica a las pantallas de teléfono sin menú (chofer, Trámite y Archivo). */
const BASICO_NO_PARA = { menu:["chofer","tramite"], campana:["chofer"], config:["chofer","tramite"], reloj:["chofer"] };
const basicoMio = b => !PERFIL || !(BASICO_NO_PARA[b.i]||[]).includes(PERFIL.id);

if(PERFIL){
  document.title = `Manual de usuario LogiTrack · ${PERFIL.n}`;
  document.querySelector(".barra-titulo").textContent = `Manual de usuario · ${PERFIL.n}`;
  $("perfiles").hidden = true;
  document.querySelector('nav a[href="#perfiles"]').hidden = true;
  document.querySelector(".portada .intro").insertAdjacentHTML("afterend", `
    <div class="mi-puesto">
      <span class="perfil-icono">${svg(PERFIL.i,26)}</span>
      <div><div class="mi-puesto-eti">Manual para tu puesto</div><h2>${PERFIL.n}</h2><p>${PERFIL.d}</p>
        <div class="mi-puesto-datos"><span><b>Al entrar vas a:</b> ${PERFIL.entra}</span><span><b>Lo usas desde:</b> ${PERFIL.disp}</span></div></div>
    </div>`);
  $("modulos").querySelector(".bajada").textContent = MIS_MODULOS.length>1
    ? "Estos son los módulos de tu puesto. Elige uno para ver sus tareas, cada una con sus pasos y una pantalla de ejemplo."
    : "Estas son las tareas de tu puesto, cada una con sus pasos y una pantalla de ejemplo. Pasa el cursor o toca cada paso para ver dónde está en la pantalla.";
  $("viaje").querySelector(".bajada").textContent = "Así viaja un envío de principio a fin. Los pasos marcados «Te toca a ti» son los tuyos; los demás te ayudan a entender de dónde viene el envío y a quién se lo pasas.";
}
/* Numerar las secciones que quedaron a la vista. */
[...document.querySelectorAll(".bloque")].filter(s=>!s.hidden).forEach((s,n)=>{ const e=s.querySelector(".paso-num-sec"); if(e) e.textContent=n+1; });

/* Antes de empezar */
$("basicos").innerHTML = BASICOS.filter(basicoMio).map(b=>`<div class="basico"><h3><span>${svg(b.i,20)}</span>${b.t}</h3><p>${b.p}</p><ul>${b.l.map(x=>`<li>${x}</li>`).join("")}</ul></div>`).join("");

/* Perfiles */
$("listaPerfiles").innerHTML = PERFILES.map(p=>`<button class="perfil" aria-pressed="false" data-p="${p.id}"><span class="perfil-icono">${svg(p.i,22)}</span><strong>${p.n}</strong><small>${p.s}</small></button>`).join("");
function abrirPerfil(id){
  const p = PERFILES.find(x=>x.id===id); if(!p) return;
  document.querySelectorAll(".perfil").forEach(b=>b.setAttribute("aria-pressed", b.dataset.p===id));
  $("panelPerfil").innerHTML = `<div><h3>${p.n}</h3><p>${p.d}</p>
      <div class="dato"><b>Al entrar vas a</b><span>${p.entra}</span></div>
      <div class="dato"><b>Lo usas desde</b><span>${p.disp}</span></div></div>
    <div><div class="dato"><b>Tus módulos</b></div><div class="mods-perfil">${p.mods.map(m=>`<button data-ir="${m}">${svg(modPorId(m).i,16)}${modPorId(m).n}</button>`).join("")}</div>
      <p style="font-size:14px;color:var(--muted);margin-top:10px">Toca un módulo para ver sus tareas.</p></div>`;
}
$("listaPerfiles").addEventListener("click", e=>{ const b=e.target.closest(".perfil"); if(b) abrirPerfil(b.dataset.p); });
$("panelPerfil").addEventListener("click", e=>{ const b=e.target.closest("[data-ir]"); if(b){ abrirModulo(b.dataset.ir); $("panelModulo").scrollIntoView({block:"start"}); } });

/* El viaje */
const esMio = p => PERFIL && p[1]===PERFIL.n;
/* Al tocar una parada propia se va a su primer paso propio; si no, al primero de la parada. */
const p0mio = (s,i)=>esMio(s) || !viaje.pasos.some(x=>x[0]===i && esMio(x));
const primerPaso = v => Math.max(0, v.pasos.findIndex(esMio));
let viaje = MIS_VIAJES[0], pasoV = primerPaso(viaje);
function pintarTabs(){
  $("viajeTabs").innerHTML = MIS_VIAJES.map(v => `<button role="tab" aria-selected="${v===viaje}" data-v="${v.id}">${v.nombre}</button>`).join("");
  $("notaViaje").textContent = viaje.nota;
}
function pintarRuta(){
  const n = viaje.paradas.length, r = $("ruta");
  r.style.setProperty("--n", n);
  r.style.setProperty("--mitad", `calc((100% - 56px) / ${n} / 2)`);
  r.innerHTML = `<div class="ruta-linea"><div class="ruta-avance" id="avance"></div><div class="camion" id="camion">${svg("chofer",24)}</div></div>
    <div class="paradas">${viaje.paradas.map((p,i)=>`<button class="parada${PERFIL&&p[0]===PERFIL.id?" tuya":""}" data-i="${i}" aria-label="Ir a ${p[1]}">
      <span class="parada-circulo">${svg(p[0],28)}</span><span class="parada-nombre">${p[1]}</span><span class="parada-sub">${p[2]}</span></button>`).join("")}</div>`;
  pintarPaso();
}
function pintarPaso(){
  const p = viaje.pasos[pasoV], n = viaje.paradas.length, at = p[0];
  document.querySelectorAll(".parada").forEach((el,i)=>{ el.classList.toggle("actual", i===at); el.classList.toggle("pasada", i<at); });
  const pct = n>1 ? at/(n-1)*100 : 0;
  $("avance").style.width = pct+"%"; $("camion").style.left = pct+"%";
  $("pasoViaje").innerHTML = `
    <div class="paso-numero${esMio(p)?" mio":""}">${pasoV+1}<span style="font-size:15px;color:var(--muted);font-weight:600">/${viaje.pasos.length}</span></div>
    <div><div class="paso-quien">${p[1]}${esMio(p)?' <span class="te-toca">Te toca a ti</span>':""}</div><div class="paso-hace">${p[2]} Pulsa <q>${p[3]}</q>.</div>
      <div class="paso-queda">El envío queda en ${chip(p[4])}</div>
      <div class="paso-responde">Responde por los equipos: <b>${ESTADOS[p[4]].q}</b></div></div>
    <div class="paso-botones"><button class="btn sec" id="vAnt" ${pasoV===0?"disabled":""}>Anterior</button>
      <button class="btn" id="vSig">${pasoV===viaje.pasos.length-1?"Volver a empezar":"Siguiente paso"}</button></div>`;
}
$("viajeTabs").addEventListener("click", e=>{
  const b = e.target.closest("button[data-v]"); if(!b) return;
  viaje = MIS_VIAJES.find(v=>v.id===b.dataset.v); pasoV = primerPaso(viaje); pintarTabs(); pintarRuta();
});
$("viaje").addEventListener("click", e=>{
  if(e.target.closest("#vSig")){ pasoV = pasoV===viaje.pasos.length-1 ? 0 : pasoV+1; pintarPaso(); }
  else if(e.target.closest("#vAnt")){ pasoV = Math.max(0,pasoV-1); pintarPaso(); }
  else { const pa = e.target.closest(".parada"); if(pa){ const i=+pa.dataset.i; const k=viaje.pasos.findIndex(s=>s[0]===i && (!PERFIL || p0mio(s,i))); if(k>=0){pasoV=k;pintarPaso();} } }
});

/* Módulos */
$("listaModulos").innerHTML = MIS_MODULOS.map(m=>`<button class="modulo" aria-pressed="false" data-m="${m.id}"><span class="modulo-icono">${svg(m.i,22)}</span><span><strong>${m.n}</strong><small>${m.s}</small></span></button>`).join("");
function abrirModulo(id, tareaIdx){
  const m = modPorId(id); if(!m) return;
  document.querySelectorAll(".modulo").forEach(b=>b.setAttribute("aria-pressed", b.dataset.m===id));
  $("panelModulo").innerHTML = `
    <div class="panel-cabeza"><span class="modulo-icono">${svg(m.i,26)}</span><div><h3>${m.n}</h3><p>${m.resumen}</p><div class="quien-usa">Lo usan: <b>${m.quien}</b></div></div></div>
    <div class="pantallas"><div class="etiqueta">Pantallas del módulo</div><dl>${m.pantallas.map(([a,b])=>`<dt>${a}</dt><dd>${b}</dd>`).join("")}</dl></div>
    <p class="etiqueta-tareas">Tareas (${tareasDe(m).length}) · toca una para ver los pasos</p>
    ${tareasDe(m).map(({k,i},n)=>{ const t=T[k]; return `<article class="tarea" id="t-${m.id}-${i}" data-k="${k}">
      <button aria-expanded="false"><span class="tarea-num">${n+1}</span><span><span class="tarea-titulo">${t.t}</span><span class="tarea-cuando">${t.c}</span></span><span class="tarea-flecha">${svg("flecha",20)}</span></button>
      <div class="tarea-cuerpo${t.pantalla?"":" solo"}"><div><ol class="pasos">${t.pasos.map((p,j)=>`<li data-k="${j+1}" tabindex="0">${p}</li>`).join("")}</ol>
      ${t.estado?`<div class="resultado"><b>Al terminar, el envío queda en</b>${chip(t.estado)}</div>`:""}
      ${t.consejo?`<div class="consejo">${t.consejo}</div>`:""}</div>
      ${t.pantalla?`<div class="lienzo"></div>`:""}</div></article>`; }).join("")}`;
  history.replaceState(null,"","#"+m.id);
  if(tareaIdx!=null){ const el=$(`t-${id}-${tareaIdx}`); abrirTarea(el); el.scrollIntoView({block:"start"}); }
}
function abrirTarea(el, forzar){
  const abierta = forzar || !el.classList.contains("abierta");
  el.classList.toggle("abierta", abierta);
  el.querySelector("button").setAttribute("aria-expanded", abierta);
  const lienzo = el.querySelector(".lienzo");
  if(abierta && lienzo && !lienzo.innerHTML){
    lienzo.innerHTML = T[el.dataset.k].pantalla() + `<p class="ayuda-mock">Pantalla de ejemplo. Los números coinciden con los pasos.</p>`;
  }
}
$("listaModulos").addEventListener("click", e=>{ const b=e.target.closest(".modulo"); if(b) abrirModulo(b.dataset.m); });
const panel = $("panelModulo");
panel.addEventListener("click", e=>{
  const b = e.target.closest(".tarea>button"); if(b) abrirTarea(b.parentElement);
  const li = e.target.closest(".pasos li"); if(li) resaltar(li);
});
function resaltar(li){
  const tarea = li.closest(".tarea");
  tarea.querySelectorAll(".pasos li").forEach(x=>x.classList.toggle("activo", x===li));
  tarea.querySelectorAll("[data-p]").forEach(x=>x.classList.toggle("resaltado", x.dataset.p===li.dataset.k));
}
panel.addEventListener("mouseover", e=>{ const li = e.target.closest(".pasos li"); if(li) resaltar(li); });
panel.addEventListener("focusin", e=>{ const li = e.target.closest(".pasos li"); if(li) resaltar(li); });

/* Buscador: tareas de todos los módulos, sin repetir; luego preguntas y palabras. */
const normal = s => s.normalize("NFD").replace(/[̀-ͯ]/g,"").toLowerCase();
const limpio = s => s.replace(/<[^>]+>/g,"");
const vistas = new Set(), indice = [];
MIS_MODULOS.forEach(m => tareasDe(m).forEach(({k,i})=>{
  if(vistas.has(k)) return; vistas.add(k);
  const t = T[k];
  indice.push({tipo:"tarea", m:m.id, i, titulo:t.t, donde:m.n, txt:normal(t.t+" "+t.c+" "+m.n+" "+limpio(t.pasos.join(" "))+" "+limpio(t.consejo||""))});
}));
PREGUNTAS.forEach((p,i)=>preguntaMia(i) && indice.push({tipo:"pregunta", i, titulo:p[0], donde:"Si algo sale mal", txt:normal(p[0]+" "+limpio(p[1]))}));
GLOSARIO.forEach((g,i)=>indice.push({tipo:"glosario", i, titulo:g[0], donde:"Palabras del sistema", txt:normal(g[0]+" "+g[1])}));
const caja = $("resultados");
function buscar(texto){
  const q = normal(texto.trim());
  if(q.length<2){ caja.classList.remove("abierto"); caja.innerHTML=""; return; }
  const palabras = q.split(/\s+/);
  const hits = indice.map(x=>({x, s: palabras.every(p=>x.txt.includes(p)) ? (palabras.every(p=>normal(x.titulo).includes(p))?2:1) : 0}))
    .filter(h=>h.s).sort((a,b)=>b.s-a.s).slice(0,10).map(h=>h.x);
  caja.innerHTML = hits.length ? hits.map((h,n)=>`<button data-n="${n}"><span>${h.titulo}</span><small>${h.donde}</small></button>`).join("")
    : `<div class="nada">No encontré nada con esa palabra. Prueba con otra o elige tu módulo más abajo.</div>`;
  caja._hits = hits;
  caja.classList.add("abierto");
}
$("buscar").addEventListener("input", e=>buscar(e.target.value));
caja.addEventListener("click", e=>{
  const b = e.target.closest("button[data-n]"); if(!b) return;
  const h = caja._hits[+b.dataset.n];
  caja.classList.remove("abierto");
  if(h.tipo==="tarea") abrirModulo(h.m, h.i);
  else if(h.tipo==="pregunta"){ const d=document.querySelector(`details.pregunta[data-i="${h.i}"]`); d.open=true; d.scrollIntoView({block:"center"}); }
  else { const d=document.querySelectorAll(".termino")[h.i]; d.scrollIntoView({block:"center"}); }
});
const ATAJOS = ["recibir","QR","código","crear envío","cambiar chofer","plan del día","incidencia"];
/* Solo los atajos que encuentran algo para este puesto. */
$("atajos").insertAdjacentHTML("beforeend", ATAJOS.filter(a=>indice.some(x=>normal(a).split(/s+/).every(p=>x.txt.includes(p)))).map(a=>`<button>${a}</button>`).join(""));
$("atajos").addEventListener("click", e=>{ const b=e.target.closest("button"); if(b){ $("buscar").value=b.textContent; buscar(b.textContent); $("buscar").focus(); } });

/* Estados */
const ORDEN = {
  "Todos": Object.keys(ESTADOS),
  "De la filial a Tecnología": ["EN_FILIAL","ENTREGADO_CHOFER","RECIBIDO_CHOFER","EN_TRANSITO","INCIDENCIA_TRANSPORTACION","PENDIENTE_RECEPCION_TRANSPORTACION","RECIBIDO_TRANSPORTACION","RECIBIDO_TRAMITE_ARCHIVO","ENTREGADO_TECNOLOGIA","RECIBIDO_TECNOLOGIA","RECIBIDO_TECNOLOGIA_INCIDENCIA"],
  "Por transporte privado": ["EN_FILIAL","DESPACHADO_TRANSPORTE_PRIVADO","EN_TRANSITO","RECIBIDO_TECNOLOGIA","RECIBIDO_TECNOLOGIA_INCIDENCIA"],
  "De Tecnología a la filial": ["PREPARACION_TECNOLOGIA","DESPACHADO_TECNOLOGIA","EN_TRANSPORTACION","ENTREGADO_CHOFER","EN_TRANSITO","INCIDENCIA_TRANSPORTACION","PENDIENTE_RECEPCION_FILIAL","RECIBIDO_FILIAL","RECIBIDO_FILIAL_INCIDENCIA"]
};
let ordenSel = "De la filial a Tecnología";
function pintarEstados(){
  $("filtroEstados").innerHTML = Object.keys(ORDEN).map(k=>`<button aria-pressed="${k===ordenSel}">${k}</button>`).join("");
  $("listaEstados").innerHTML = ORDEN[ordenSel].map(k=>`<div class="estado">${chip(k)}<p>${ESTADOS[k].d}</p><small>Responde: <b>${ESTADOS[k].q}</b></small></div>`).join("");
}
$("filtroEstados").addEventListener("click", e=>{ const b=e.target.closest("button"); if(b){ ordenSel=b.textContent; pintarEstados(); } });

/* Preguntas y glosario */
$("listaPreguntas").innerHTML = PREGUNTAS.map(([p,r],i)=>preguntaMia(i) ? `<details class="pregunta" data-i="${i}"><summary>${p}</summary><div>${r}</div></details>` : "").join("");
$("listaGlosario").innerHTML = GLOSARIO.map(([t,d])=>`<div class="termino"><b>${t}</b><p>${d}</p></div>`).join("");

/* Inicio */
pintarTabs(); pintarRuta(); pintarEstados(); if(!PERFIL) abrirPerfil("filial");
/* Con un solo módulo (chofer, Trámite y Archivo) sobra elegir: se muestran sus tareas directo. */
if(MIS_MODULOS.length===1) $("listaModulos").hidden = true;
const hash = location.hash.slice(1);
abrirModulo(MIS_MODULOS.some(m=>m.id===hash) ? hash : MIS_MODULOS[0].id);
if(hash && !MIS_MODULOS.some(m=>m.id===hash)) history.replaceState(null,"","#"+hash);
window.addEventListener("beforeprint", ()=>{ document.querySelectorAll(".tarea").forEach(t=>abrirTarea(t,true)); document.querySelectorAll("details.pregunta").forEach(d=>d.open=true); });
