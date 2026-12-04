import { Bus, Car, CarFront, Motorbike, Truck, Van } from "lucide-vue-next";

// El servidor manda el tipo como texto (JsonStringEnumConverter). Un ícono por tipo, nunca logos
// de marcas.
export const TIPOS_VEHICULO = [
  { valor: "Carro", texto: "Carro", icono: Car },
  { valor: "Camioneta", texto: "Camioneta", icono: Van },
  { valor: "Jeepeta", texto: "Jeepeta", icono: CarFront },
  { valor: "Camion", texto: "Camión", icono: Truck },
  { valor: "Motor", texto: "Motor", icono: Motorbike },
  { valor: "Otro", texto: "Otro", icono: Bus },
];

const OTRO = TIPOS_VEHICULO[TIPOS_VEHICULO.length - 1];

/** El tipo de vehículo con su texto e ícono; "Otro" si no se reconoce. */
export function tipoVehiculo(valor) {
  return TIPOS_VEHICULO.find((t) => t.valor === valor) ?? OTRO;
}

/**
 * Colores de vehículo que se reconocen por su nombre. El color se escribe como texto libre, así
 * que la tarjeta se pinta con el primero que aparezca en él ("Azul marino" antes que "Azul").
 * `tono` es el color de la pintura; `claro` marca los colores sobre los que el ícono va oscuro.
 * El blanco se muestra apenas gris para que la franja no desaparezca sobre la tarjeta blanca.
 */
export const COLORES_VEHICULO = [
  { nombre: "Blanco", tono: "#dfe4e8", claro: true },
  { nombre: "Negro", tono: "#2b2f33" },
  { nombre: "Gris", tono: "#7b8790" },
  { nombre: "Plateado", tono: "#a9b2ba", claro: true, alias: ["plata", "plateada"] },
  { nombre: "Rojo", tono: "#c0392b", alias: ["roja"] },
  { nombre: "Vino", tono: "#7b2433", alias: ["guinda", "borgona"] },
  { nombre: "Azul marino", tono: "#1f3a5f" },
  { nombre: "Azul", tono: "#2e6db4" },
  { nombre: "Celeste", tono: "#6fb3dd", claro: true },
  { nombre: "Verde", tono: "#2f7d4f" },
  { nombre: "Amarillo", tono: "#e8c22a", claro: true, alias: ["amarilla"] },
  { nombre: "Naranja", tono: "#e07b24", alias: ["anaranjado"] },
  { nombre: "Dorado", tono: "#b8913a", alias: ["dorada", "champagne"] },
  { nombre: "Beige", tono: "#d8c7a3", claro: true, alias: ["crema", "arena"] },
  { nombre: "Morado", tono: "#6a3d8f", alias: ["violeta", "purpura", "morada"] },
  { nombre: "Rosado", tono: "#d46a92", alias: ["rosa", "rosada"] },
  { nombre: "Marrón", tono: "#6e4b33", alias: ["marron", "cafe", "chocolate"] },
];

const sinTildes = (texto) =>
  String(texto ?? "")
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .toLowerCase();

// Las claves más largas primero: "azul marino" tiene que ganarle a "azul".
const CLAVES = COLORES_VEHICULO.flatMap((c) =>
  [c.nombre, ...(c.alias ?? [])].map((clave) => ({ clave: sinTildes(clave), color: c })),
).sort((a, b) => b.clave.length - a.clave.length);

/** El color reconocido en el nombre que se escribió, o null si no se reconoce ninguno. */
export function colorVehiculo(texto) {
  const normal = sinTildes(texto);
  if (!normal) return null;
  return CLAVES.find(({ clave }) => new RegExp(`\\b${clave}\\b`).test(normal))?.color ?? null;
}
