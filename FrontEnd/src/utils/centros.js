import { Building2, Cpu } from "lucide-vue-next";

// Tipos de centro (tabla Ubicaciones). El servidor los manda como texto ("Filial", "Tecnologia")
// por JsonStringEnumConverter, pero acepta el número al guardar: aquí se trabaja con el número y
// se reconocen las dos formas al leer.
export const TIPO_FILIAL = 1;
export const TIPO_TECNOLOGIA = 2;

export const TIPOS_CENTRO = [
  { valor: TIPO_FILIAL, nombre: "Filial", texto: "Filial", icono: Building2, tono: "filial" },
  {
    valor: TIPO_TECNOLOGIA,
    nombre: "Tecnologia",
    texto: "Tecnología",
    icono: Cpu,
    tono: "tecnologia",
  },
];

/** El tipo de centro con su número, texto e ícono; venga como número o como texto. */
export function tipoCentro(tipo) {
  return TIPOS_CENTRO.find((t) => t.valor === tipo || t.nombre === tipo) ?? TIPOS_CENTRO[0];
}
