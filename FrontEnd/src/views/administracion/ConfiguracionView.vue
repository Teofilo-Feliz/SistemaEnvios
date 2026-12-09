<script setup>
import { computed, onBeforeUnmount, onMounted, ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import {
  BellRing,
  CalendarDays,
  Boxes,
  Gauge,
  History,
  Hourglass,
  Link2,
  QrCode,
  Route,
  Signpost,
  Tags,
  Timer,
  Truck,
  Users,
} from "lucide-vue-next";
import PageHeader from "@/components/common/PageHeader.vue";
import SeccionAlertas from "@/components/configuracion/SeccionAlertas.vue";
import SeccionCodigosQr from "@/components/configuracion/SeccionCodigosQr.vue";
import SeccionDiasLaborables from "@/components/configuracion/SeccionDiasLaborables.vue";
import SeccionGlpi from "@/components/configuracion/SeccionGlpi.vue";
import SeccionLimites from "@/components/configuracion/SeccionLimites.vue";
import SeccionNombresEstados from "@/components/configuracion/SeccionNombresEstados.vue";
import SeccionNotificaciones from "@/components/configuracion/SeccionNotificaciones.vue";
import SeccionParentescos from "@/components/configuracion/SeccionParentescos.vue";
import SeccionPlanDiario from "@/components/configuracion/SeccionPlanDiario.vue";
import SeccionTiemposEtapa from "@/components/configuracion/SeccionTiemposEtapa.vue";
import SeccionTransportePrivado from "@/components/configuracion/SeccionTransportePrivado.vue";
import SeccionTiposEquipo from "@/components/configuracion/SeccionTiposEquipo.vue";
import SeccionTiposIncidencia from "@/components/configuracion/SeccionTiposIncidencia.vue";
import SeccionHistorial from "@/components/configuracion/SeccionHistorial.vue";
import { configuracionService, EVENTO_GLPI_CAMBIADA } from "@/services/configuracionService";
import { parametroService } from "@/services/parametroService";
import { calendarioService } from "@/services/calendarioService";
import "@/components/configuracion/configuracion.css";

/**
 * Configuración del sistema de envíos (solo perfil Global). Lo que se ajusta aquí es de la
 * operación; quién es quién y qué puede hacer lo decide AuthManager. La sección abierta va en la
 * URL (?seccion=glpi) para poder enlazarla y para que sobreviva a recargar la página.
 *
 * La lista de la izquierda muestra el estado de los interruptores: lo que está apagado se ve sin
 * tener que entrar a buscarlo.
 */
const SECCIONES = [
  {
    clave: "alertas",
    titulo: "Alertas de custodia",
    resumen: "Cuándo avisar de algo pendiente",
    descripcion:
      "Los tiempos con los que el sistema vigila los equipos que van con un chofer. Los cambios aplican en la próxima revisión, sin reiniciar nada.",
    icono: Timer,
    componente: SeccionAlertas,
  },
  {
    clave: "dias-laborables",
    titulo: "Días laborables",
    resumen: "Qué días cuentan para las alertas",
    descripcion:
      "Las alertas medidas en horas pueden dejar de contar los días no laborables y los feriados. Los cambios aplican en la próxima revisión de las alertas.",
    icono: CalendarDays,
    componente: SeccionDiasLaborables,
  },
  {
    clave: "codigos-qr",
    titulo: "Códigos QR",
    resumen: "Cuánto dura cada código antes de vencer",
    descripcion:
      "Cada código guarda su vencimiento al generarse: un cambio vale para los códigos que se generen desde ese momento.",
    icono: QrCode,
    componente: SeccionCodigosQr,
  },
  {
    clave: "limites",
    titulo: "Límites de operación",
    resumen: "Topes y mínimos del trabajo diario",
    descripcion:
      "Cuántos envíos lleva un chofer por salida, cuántos equipos se asignan de una vez, el largo mínimo de los motivos y los días que muestran los historiales.",
    icono: Gauge,
    componente: SeccionLimites,
  },
  {
    clave: "plan-diario",
    titulo: "Plan del día",
    resumen: "Choferes de la filial según su ruta",
    descripcion:
      "Si es obligatorio, cada filial solo ve a los choferes que Transportación puso en su ruta de hoy. El día se cuenta en hora de República Dominicana.",
    icono: Route,
    componente: SeccionPlanDiario,
  },
  {
    clave: "notificaciones",
    titulo: "Notificaciones",
    resumen: "Actualización de pantallas y sonido",
    descripcion:
      "Cada cuántos segundos se actualizan solas las pantallas abiertas, y el interruptor general del sonido. Apagado, ningún aviso nuevo suena para nadie; encendido, cada usuario lo decide en su dispositivo.",
    icono: BellRing,
    componente: SeccionNotificaciones,
  },
  {
    clave: "glpi",
    titulo: "Validación con GLPI",
    resumen: "Comprobar los tickets en la mesa de ayuda",
    descripcion:
      "Al agregar un equipo a un envío se comprueba en GLPI que su ticket exista y tenga un solo equipo. Si GLPI no está disponible, apáguela para que la operación siga.",
    icono: Link2,
    componente: SeccionGlpi,
  },
  {
    clave: "transporte-privado",
    titulo: "Transporte privado",
    resumen: "Envíos que la filial manda por su cuenta",
    descripcion:
      "Permite que una filial entregue el envío a una persona de confianza que lo lleva directo a Tecnología, sin pasar por Transportación.",
    icono: Truck,
    componente: SeccionTransportePrivado,
  },
  {
    clave: "parentescos",
    titulo: "Parentescos",
    resumen: "Quién lleva el envío privado",
    descripcion:
      "Los parentescos que se eligen en el transporte privado. Uno no se borra: se desactiva, y los envíos que ya lo tienen lo conservan, igual que si se le cambia el nombre.",
    icono: Users,
    componente: SeccionParentescos,
  },
  {
    clave: "tipos-equipo",
    titulo: "Tipos de equipo",
    resumen: "Laptop, monitor, impresora…",
    descripcion:
      "Los tipos que se eligen al registrar un equipo. Un tipo no se borra: se desactiva y los equipos que ya lo tienen lo conservan.",
    icono: Boxes,
    componente: SeccionTiposEquipo,
  },
  {
    clave: "tipos-incidencia",
    titulo: "Tipos de incidencia",
    resumen: "Qué puede pasar en el camino",
    descripcion:
      "Los motivos que se eligen al reportar un problema. Las incidencias ya registradas conservan su tipo aunque lo desactive.",
    icono: Tags,
    componente: SeccionTiposIncidencia,
  },
  {
    clave: "nombres-estados",
    titulo: "Nombres de los estados",
    resumen: "Cómo se llama cada paso del envío",
    descripcion:
      "El nombre y la descripción con que se muestra cada estado del envío. Solo cambia lo que se lee: el flujo, los filtros y los reportes siguen igual, porque deciden por el código.",
    icono: Signpost,
    componente: SeccionNombresEstados,
  },
  {
    clave: "tiempos-etapa",
    titulo: "Tiempos por etapa",
    resumen: "Cuándo un envío pide atención o va atrasado",
    descripcion:
      "Las horas que un envío puede pasar en cada etapa antes de marcarse en atención o atrasado. Vacío, la etapa no avisa. La etiqueta se ve en la lista de Envíos, en Envíos en ruta y en Trámite, y los atrasados se cuentan en el tablero de Transportación.",
    icono: Hourglass,
    componente: SeccionTiemposEtapa,
  },
  {
    clave: "historial",
    titulo: "Historial de cambios",
    resumen: "Quién cambió qué y cuándo",
    descripcion:
      "Cada cambio hecho en esta pantalla, con quién lo hizo y el valor de antes y de después.",
    icono: History,
    componente: SeccionHistorial,
  },
];

const route = useRoute();
const router = useRouter();
const actual = computed(
  () => SECCIONES.find((s) => s.clave === route.query.seccion) || SECCIONES[0],
);
const abrir = (clave) => router.replace({ query: { ...route.query, seccion: clave } });

// Estado de los interruptores para la lista de la izquierda.
const glpi = ref(null);
const privado = ref(null);
const sonido = ref(null);
const planDiario = ref(null);
const calendario = ref(null);
async function cargarResumen() {
  const [g, p, n, d, c] = await Promise.allSettled([
    configuracionService.glpi(),
    configuracionService.transportePrivado(),
    parametroService.listarNotificaciones(),
    parametroService.listarPlanDiario(),
    calendarioService.obtener(),
  ]);
  if (c.status === "fulfilled") calendario.value = c.value.data;
  if (g.status === "fulfilled") glpi.value = g.value.data;
  if (p.status === "fulfilled") privado.value = p.value.data;
  if (n.status === "fulfilled")
    sonido.value = n.value.data.find((x) => x.codigo === "SONIDO_NOTIFICACIONES_ACTIVO") || null;
  if (d.status === "fulfilled")
    planDiario.value = d.value.data.find((x) => x.codigo === "PLAN_DIARIO_REQUERIDO") || null;
}

function estadoDe(clave) {
  if (clave === "glpi" && glpi.value) {
    if (!glpi.value.activa) return { texto: "Apagada", tono: "warn" };
    if (glpi.value.ticketsSinValidar)
      return { texto: `${glpi.value.ticketsSinValidar} sin validar`, tono: "warn" };
    return { texto: "Encendida", tono: "on" };
  }
  if (clave === "transporte-privado" && privado.value?.existe)
    return privado.value.activo
      ? { texto: "Activo", tono: "on" }
      : { texto: "Desactivado", tono: "off" };
  if (clave === "notificaciones" && sonido.value)
    return sonido.value.valor
      ? { texto: "Con sonido", tono: "on" }
      : { texto: "Sin sonido", tono: "off" };
  if (clave === "plan-diario" && planDiario.value)
    return planDiario.value.valor === 1
      ? { texto: "Obligatorio", tono: "on" }
      : { texto: "Apagado", tono: "off" };
  if (clave === "dias-laborables" && calendario.value)
    return calendario.value.soloTiempoLaboral
      ? { texto: "Solo días laborables", tono: "on" }
      : { texto: "Todas las horas", tono: "off" };
  return null;
}

onMounted(() => {
  cargarResumen();
  window.addEventListener(EVENTO_GLPI_CAMBIADA, cargarResumen);
});
onBeforeUnmount(() => window.removeEventListener(EVENTO_GLPI_CAMBIADA, cargarResumen));
</script>

<template>
  <div class="cfg">
    <PageHeader
      title="Configuración"
      subtitle="Ajustes del sistema de envíos. Cada cambio pide confirmación y queda registrado."
    />
    <div class="cfg-layout">
      <nav class="cfg-nav" aria-label="Secciones de configuración">
        <button
          v-for="s in SECCIONES"
          :key="s.clave"
          type="button"
          class="cfg-nav-item"
          :class="{ 'is-active': actual.clave === s.clave }"
          :aria-current="actual.clave === s.clave ? 'page' : undefined"
          @click="abrir(s.clave)"
        >
          <span class="cfg-nav-icon"><component :is="s.icono" :size="17" /></span>
          <span class="cfg-nav-text">
            <strong>{{ s.titulo }}</strong>
            <small>{{ s.resumen }}</small>
            <span v-if="estadoDe(s.clave)" class="cfg-pill" :class="estadoDe(s.clave).tono">
              {{ estadoDe(s.clave).texto }}
            </span>
          </span>
        </button>
      </nav>

      <section class="cfg-panel" :aria-labelledby="`cfg-${actual.clave}`">
        <header class="cfg-panel-head">
          <h2 :id="`cfg-${actual.clave}`">{{ actual.titulo }}</h2>
          <p>{{ actual.descripcion }}</p>
        </header>
        <!-- Sin KeepAlive a propósito: cada sección se lee de nuevo al abrirla y nunca muestra
             un valor que otro administrador ya cambió. -->
        <component :is="actual.componente" :key="actual.clave" @cambio="cargarResumen" />
      </section>
    </div>
  </div>
</template>
