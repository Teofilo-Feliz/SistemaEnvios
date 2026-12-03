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
