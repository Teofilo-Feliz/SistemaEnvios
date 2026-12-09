<script setup>
import { computed, onMounted, ref, watch } from "vue";
import {
  ArrowRight,
  BellRing,
  CalendarDays,
  Boxes,
  Gauge,
  History,
  Link2,
  QrCode,
  RefreshCw,
  Route,
  Signpost,
  Tags,
  Timer,
  Truck,
  Users,
} from "lucide-vue-next";
import Pagination from "@/components/common/Pagination.vue";
import { configuracionService } from "@/services/configuracionService";
import { aPagina } from "@/services/paginacion";
import { useUiStore } from "@/stores/uiStore";
import { textoValorEnMinutos } from "@/utils/duracion";

/** Todo cambio hecho desde Configuración, agrupado por día: quién, qué, de qué valor a cuál. */
const SECCIONES = {
  ALERTAS: { texto: "Alertas de custodia", icono: Timer },
  AVISOS: { texto: "Avisos", icono: BellRing },
  CALENDARIO_LABORAL: { texto: "Días laborables", icono: CalendarDays },
  CODIGOS_QR: { texto: "Códigos QR", icono: QrCode },
  LIMITES: { texto: "Límites de operación", icono: Gauge },
  NOTIFICACIONES: { texto: "Notificaciones", icono: BellRing },
  NOMBRES_ESTADOS: { texto: "Nombres de los estados", icono: Signpost },
  PLAN_DIARIO: { texto: "Plan del día", icono: Route },
  GLPI: { texto: "Validación con GLPI", icono: Link2 },
  TRANSPORTE_PRIVADO: { texto: "Transporte privado", icono: Truck },
  PARENTESCOS: { texto: "Parentescos", icono: Users },
  TIEMPOS_ETAPA: { texto: "Tiempos por etapa", icono: Timer },
  TIPOS_EQUIPO: { texto: "Tipos de equipo", icono: Boxes },
  TIPOS_INCIDENCIA: { texto: "Tipos de incidencia", icono: Tags },
};

// Los tiempos de los códigos QR se guardan en minutos ("1440 minutos"): se leen como en su
// sección ("1 día").
const valor = (c, v) => (c.seccion === "CODIGOS_QR" && v ? textoValorEnMinutos(v) : v);

const ui = useUiStore();
const seccion = ref("");
const pagina = ref({ items: [], totalItems: 0 });
const page = ref(1);
// Cuántos cambios por página. El servidor entrega solo esa página y el total.
const TAMANOS = [10, 20, 50];
const pageSize = ref(20);
const cargando = ref(true);
const raiz = ref(null);

async function cargar() {
  cargando.value = true;
  try {
    pagina.value = aPagina(
      await configuracionService.historial({
        seccion: seccion.value || undefined,
        page: page.value,
        pageSize: pageSize.value,
      }),
    );
    // Si se borraron filas o cambió el filtro y la página quedó vacía, se va a la última que existe.
    const ultima = Math.max(1, pagina.value.totalPages || 1);
    if (!pagina.value.items.length && page.value > ultima) page.value = ultima;
  } catch (e) {
    ui.notify(e.userMessage || "No fue posible cargar el historial.", "error");
  } finally {
    cargando.value = false;
  }
}

const dia = (f) =>
  new Date(f).toLocaleDateString("es-DO", {
    weekday: "long",
    day: "numeric",
    month: "long",
    year: "numeric",
  });
const hora = (f) => new Date(f).toLocaleTimeString("es-DO", { hour: "2-digit", minute: "2-digit" });

const porDia = computed(() => {
  const grupos = [];
  for (const c of pagina.value.items) {
    const clave = dia(c.fecha);
    const ultimo = grupos.at(-1);
    if (ultimo?.dia === clave) ultimo.cambios.push(c);
    else grupos.push({ dia: clave, cambios: [c] });
  }
  return grupos;
});

// Un filtro o un tamaño nuevo empiezan en la primera página.
watch([seccion, pageSize], () => {
  if (page.value === 1) cargar();
  else page.value = 1;
});
watch(page, async () => {
  await cargar();
  // Al cambiar de página se vuelve al principio de la lista, no al final donde está el paginador.
  const suave = !window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  raiz.value?.scrollIntoView({ behavior: suave ? "smooth" : "auto", block: "start" });
});
onMounted(cargar);
</script>

<template>
  <div ref="raiz" class="cfg-block">
    <div class="cfg-block-head">
      <div class="filtros" role="group" aria-label="Filtrar por sección">
        <button
          type="button"
          class="filtro"
          :class="{ 'is-active': !seccion }"
          :aria-pressed="!seccion"
          @click="seccion = ''"
        >
          Todo
        </button>
        <button
          v-for="(s, clave) in SECCIONES"
          :key="clave"
          type="button"
          class="filtro"
          :class="{ 'is-active': seccion === clave }"
          :aria-pressed="seccion === clave"
          @click="seccion = clave"
        >
          {{ s.texto }}
        </button>
      </div>
      <button
        type="button"
        class="cfg-icon-btn"
        title="Actualizar"
        aria-label="Actualizar"
        :disabled="cargando"
        @click="cargar"
      >
        <RefreshCw :size="15" />
      </button>
    </div>

    <div v-if="cargando && !pagina.items.length" class="cfg-empty">Cargando…</div>
    <div v-else-if="!pagina.items.length" class="cfg-empty">
      <History :size="22" class="vacio-icono" />
      <strong>Sin cambios registrados</strong>
      Cuando alguien cambie un ajuste de esta pantalla, aparecerá aquí.
    </div>
    <div v-else :class="{ 'is-loading': cargando }" :aria-busy="cargando">
      <section v-for="g in porDia" :key="g.dia" class="dia">
        <h4>{{ g.dia }}</h4>
        <ol class="cambios">
          <li v-for="(c, i) in g.cambios" :key="`${c.fecha}-${i}`" class="cambio">
            <span class="cambio-icono">
              <component :is="SECCIONES[c.seccion]?.icono || History" :size="15" />
            </span>
            <div class="cambio-texto">
              <p class="que">{{ c.elemento }}</p>
              <p class="valores">
                <template v-if="c.valorAnterior">
                  <span class="antes">{{ valor(c, c.valorAnterior) }}</span>
                  <ArrowRight :size="13" class="flecha" />
                </template>
                <span class="despues">{{ valor(c, c.valorNuevo) ?? "—" }}</span>
              </p>
            </div>
            <div class="cambio-quien">
              <strong>{{ c.usuario || "Usuario no identificado" }}</strong>
              <span>{{ hora(c.fecha) }}</span>
            </div>
          </li>
        </ol>
      </section>
    </div>
    <footer v-if="pagina.items.length" class="pie">
      <label class="tamano">
        Por página
        <select v-model.number="pageSize" class="form-control" aria-label="Cambios por página">
          <option v-for="t in TAMANOS" :key="t" :value="t">{{ t }}</option>
        </select>
      </label>
      <Pagination
        class="paginador"
        :page="page"
        :total="pagina.totalItems"
        :page-size="pageSize"
        @update:page="page = $event"
      />
    </footer>
  </div>
</template>

<style scoped>
.is-loading {
  opacity: 0.55;
  transition: opacity 0.15s;
}
.pie {
  display: flex;
  align-items: center;
  border-top: 1px solid var(--border);
}
.tamano {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 0 14px;
  color: var(--muted);
  font-size: 13px;
  white-space: nowrap;
}
.tamano select {
  height: 30px;
  width: 70px;
}
.paginador {
  flex: 1;
  border-top: 0 !important;
}
@media (max-width: 640px) {
  .pie {
    flex-direction: column;
    align-items: stretch;
  }
  .tamano {
    padding: 10px 14px 0;
  }
}
.filtros {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}
.filtro {
  padding: 5px 12px;
  border: 1px solid #d7dde7;
  border-radius: 999px;
  background: #fff;
  color: #4c5d68;
  font-size: 13px;
}
.filtro:hover {
  border-color: #b3c6cf;
}
.filtro.is-active {
  border-color: var(--primary);
  background: var(--primary);
  color: #fff;
}
.filtro:focus-visible {
  outline: 3px solid #8fadbb;
  outline-offset: 1px;
}
.vacio-icono {
  display: block;
  margin: 0 auto 8px;
  color: #b6c0c8;
}
.dia + .dia {
  border-top: 1px solid var(--border);
}
.dia h4 {
  margin: 0;
  padding: 14px 18px 4px;
  color: var(--muted);
  font-size: 13px;
  font-weight: 600;
}
.dia h4::first-letter {
  text-transform: uppercase;
}
.cambios {
  margin: 0;
  padding: 0 0 6px;
  list-style: none;
}
.cambio {
  display: grid;
  grid-template-columns: 30px 1fr auto;
  gap: 12px;
  align-items: start;
  padding: 10px 18px;
}
.cambio-icono {
  display: grid;
  place-items: center;
  width: 30px;
  height: 30px;
  border-radius: 8px;
  background: #f3f6f8;
  color: var(--primary);
}
.que {
  margin: 0;
  font-size: 14px;
  font-weight: 600;
  color: #22323c;
}
.valores {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  margin: 4px 0 0;
  font-size: 13px;
}
.antes {
  color: var(--muted);
  text-decoration: line-through;
  text-decoration-color: #c4ccd3;
}
.flecha {
  color: #7d8a94;
}
.despues {
  color: #22323c;
  font-weight: 600;
}
.cambio-quien {
  text-align: right;
  font-size: 13px;
}
.cambio-quien strong {
  display: block;
  color: #3c4a55;
  font-weight: 600;
}
.cambio-quien span {
  color: var(--muted);
}
/* Valores largos (nombres, listas) se parten en vez de ensanchar la columna. */
.cambio-texto,
.cambio-quien {
  min-width: 0;
  overflow-wrap: anywhere;
}
@media (max-width: 640px) {
  /* Los filtros ocupan el resto de la cabecera y el botón de actualizar sigue a su lado. */
  .filtros {
    flex: 1 1 0;
    min-width: 0;
  }
  .cambio {
    grid-template-columns: 30px minmax(0, 1fr);
    padding-inline: 14px;
  }
  .cambio-quien {
    grid-column: 2;
    text-align: left;
  }
}
</style>
