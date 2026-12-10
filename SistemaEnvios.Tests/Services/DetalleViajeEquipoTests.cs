using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Equipos;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// La ventana de un viaje en la ficha del equipo: todo lo que le pasó a ESE equipo en ese envío
/// (ticket, nota de salida, recepción, incidencias, lo que se hizo con él en el inventario y el
/// recorrido del envío), para diagnosticarlo sin abrir cada pantalla.
/// </summary>
public sealed class DetalleViajeEquipoTests
{
    private static readonly Guid UsuarioId = Guid.Parse("2c1f4b9e-7a3d-4a2f-9c8b-1e5d6f7a8b90");
    private static readonly Guid TecnicoId = Guid.Parse("8f0a6c1d-2b3e-4f5a-9b8c-7d6e5f4a3b21");

    [Fact]
    public async Task Ida_TraeTicketNotaRecepcionEIncidenciasConNombres()
    {
        await using var db = await SembrarAsync();
        var (equipo, ida, _) = Ids(db);

        var r = await Servicio(db).ObtenerViajeAsync(equipo, ida);

        Assert.True(r.IsSuccess, r.Error);
        var v = r.Value!;
        Assert.Equal("ENV-IDA", v.NumeroEnvio);
        Assert.Equal("Azua", v.Origen);
        Assert.Equal("Tecnología", v.Destino);
        Assert.Equal("Falla de pantalla", v.Observaciones);
        Assert.Equal("Ana Gómez", v.CreadoPor);

        Assert.Equal("T-500", v.Ticket.Numero);
        Assert.True(v.Ticket.EsAperturaDeCaso);
        Assert.Null(v.Ticket.AbiertoEnEnvio);
        Assert.Equal("Ana Gómez", v.Ticket.Solicitante);
        Assert.False(v.Ticket.ValidadoEnGlpi);
        Assert.Equal("Reparado", v.Ticket.MotivoCierreCaso);

        Assert.NotNull(v.Recepcion);
        Assert.Equal(EstadoRecepcionEquipoEnum.VerificadoConIncidencia, v.Recepcion!.Estado);
        Assert.Equal("Pedro Técnico", v.Recepcion.VerificadoPor);
        Assert.Equal("Sin cargador", v.Recepcion.Observaciones);

        var incidencia = Assert.Single(v.Incidencias);
        Assert.Equal("Faltante", incidencia.TipoNombre);
        Assert.Equal("Pedro Técnico", incidencia.Usuario);
    }

    /// <summary>
    /// Lo que se hizo con el equipo después de llegar (quitarlo de la filial) entra en este viaje;
    /// la asignación que crea el viaje siguiente ya no: es de ese otro viaje.
    /// </summary>
    [Fact]
    public async Task Ida_MuestraLoQueSeHizoEnElInventarioHastaElSiguienteViaje()
    {
        await using var db = await SembrarAsync();
        var (equipo, ida, _) = Ids(db);

        var movimientos = (await Servicio(db).ObtenerViajeAsync(equipo, ida)).Value!.Movimientos;

        var quitar = Assert.Single(movimientos);
        Assert.Equal(AccionInventarioEnum.QuitarDeFilial, quitar.Accion);
        Assert.Equal("Azua", quitar.Anterior);
        Assert.Equal("Pedro Técnico", quitar.Usuario);
    }

    /// <summary>
    /// El viaje de vuelta hereda el ticket: dice de qué envío viene y el cierre del caso es el del
    /// viaje que lo abrió. Lo que pasó después (asignarlo a otra filial, descartarlo) se ve aquí.
    /// </summary>
    [Fact]
    public async Task Vuelta_DiceDeDondeVieneElTicketYQueSeHizoDespues()
    {
        await using var db = await SembrarAsync();
        var (equipo, _, vuelta) = Ids(db);

        var v = (await Servicio(db).ObtenerViajeAsync(equipo, vuelta)).Value!;

        Assert.False(v.Ticket.EsAperturaDeCaso);
        Assert.Equal("ENV-IDA", v.Ticket.AbiertoEnEnvio);
        Assert.Equal("Reparado", v.Ticket.MotivoCierreCaso);
        Assert.True(v.Ticket.ValidadoEnGlpi);
        Assert.Null(v.Recepcion);
        Assert.Empty(v.Incidencias);
        Assert.Equal(
            [AccionInventarioEnum.Asignacion, AccionInventarioEnum.Baja],
            v.Movimientos.Select(x => x.Accion));
        Assert.Equal("Santiago", v.Movimientos[0].Nueva);
        Assert.Equal("ENV-VUELTA", v.Movimientos[0].NumeroEnvio);
    }

    [Fact]
    public async Task TraeElRecorridoDelEnvioConElNombreDeCadaPaso()
    {
        await using var db = await SembrarAsync();
        var (equipo, ida, _) = Ids(db);

        var recorrido = (await Servicio(db).ObtenerViajeAsync(equipo, ida)).Value!.Recorrido;

        var paso = Assert.Single(recorrido);
        Assert.Equal("ESTADO", paso.Clase);
        Assert.Equal("Recibido en Tecnología", paso.Titulo);
        Assert.Equal("Pedro Técnico", paso.Usuario);
    }

    [Fact]
    public async Task UnEnvioEnQueElEquipoNoViajoEsNotFound()
    {
        await using var db = await SembrarAsync();
        var (equipo, _, _) = Ids(db);
        var deOtro = db.Envios.Single(x => x.NumeroEnvio == "ENV-DE-OTRO").EnvioId;

        var r = await Servicio(db).ObtenerViajeAsync(equipo, deOtro);

        Assert.Equal(ErrorType.NotFound, r.ErrorType);
    }

    [Fact]
    public async Task UnEquipoFueraDeSuAlcanceEsForbidden()
    {
        await using var db = await SembrarAsync();
        var ajeno = db.Equipos.Single(x => x.NumeroSerie == "SN-AJENO").EquipoId;
        var deOtro = db.Envios.Single(x => x.NumeroEnvio == "ENV-DE-OTRO").EnvioId;

        var r = await Servicio(db, "1,AZUA", "Administrador de Filial").ObtenerViajeAsync(ajeno, deOtro);

        Assert.Equal(ErrorType.Forbidden, r.ErrorType);
    }

    private static (int Equipo, int Ida, int Vuelta) Ids(SistemaEnviosDbContext db) => (
        db.Equipos.Single(x => x.NumeroSerie == "SN-VIAJERO").EquipoId,
        db.Envios.Single(x => x.NumeroEnvio == "ENV-IDA").EnvioId,
        db.Envios.Single(x => x.NumeroEnvio == "ENV-VUELTA").EnvioId);

    private static EquipoService Servicio(
        SistemaEnviosDbContext db, string affiliate = "1,AZUA", string posicion = "Programador Senior")
    {
        IUserContext u = new FakeUserContext(UsuarioId, affiliate, roles: [posicion]);
        return new EquipoService(db, new UnitOfWork(db),
            new CrearEquipoRequestValidator(), new ActualizarEquipoRequestValidator(),
            u, AlcanceDePrueba.Crear(db, u));
    }

    private static async Task<SistemaEnviosDbContext> SembrarAsync()
    {
        var db = new SistemaEnviosDbContext(new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var azua = new Ubicacion { Nombre = "Azua", CodigoCentro = "F01", FilialExternaId = 1, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var santiago = new Ubicacion { Nombre = "Santiago", CodigoCentro = "F41", FilialExternaId = 41, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TEC", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var recibido = new EstadoEnvio { Codigo = EstadoEnvioCodigos.RecibidoPorTecnologia, Nombre = "Recibido en Tecnología", Activo = true };
        var enFilial = new EstadoEnvio { Codigo = EstadoEnvioCodigos.RecibidoEnFilial, Nombre = "Recibido en la filial", Activo = true, EsFinal = true };
        var tipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(azua, santiago, tecnologia, recibido, enFilial, tipo);
        db.TiposIncidencia.Add(new TipoIncidencia { Codigo = TiposIncidencia.Faltante, Nombre = "Faltante", Ambito = "EQUIPO", Activo = true, Sistema = true });
        db.UsuariosReferencia.AddRange(
            new UsuarioReferencia { UsuarioExternoId = UsuarioId, NombreCompleto = "Ana Gómez", Activo = true },
            new UsuarioReferencia { UsuarioExternoId = TecnicoId, NombreCompleto = "Pedro Técnico", Activo = true });
        await db.SaveChangesAsync();

        var viajero = new Equipo { TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = azua.UbicacionId, Marca = "Dell", Modelo = "L1", NumeroSerie = "SN-VIAJERO", CodigoActivo = "ADR-01" };
        var otro = new Equipo { TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = azua.UbicacionId, Marca = "HP", Modelo = "L2", NumeroSerie = "SN-OTRO", CodigoActivo = "ADR-02" };
        var ajeno = new Equipo { TipoEquipoId = tipo.TipoEquipoId, UbicacionActualId = santiago.UbicacionId, Marca = "Acer", Modelo = "L4", NumeroSerie = "SN-AJENO", CodigoActivo = "ADR-04" };
        db.Equipos.AddRange(viajero, otro, ajeno);
        await db.SaveChangesAsync();

        var ida = new Envio { NumeroEnvio = "ENV-IDA", UbicacionOrigenId = azua.UbicacionId, UbicacionDestinoId = tecnologia.UbicacionId, EstadoEnvioId = recibido.EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaTecnologia, UsuarioSolicitanteId = UsuarioId, UsuarioCreacionId = UsuarioId, FechaCreacion = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc) };
        var vuelta = new Envio { NumeroEnvio = "ENV-VUELTA", UbicacionOrigenId = tecnologia.UbicacionId, UbicacionDestinoId = santiago.UbicacionId, EstadoEnvioId = enFilial.EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaFilial, UsuarioSolicitanteId = UsuarioId, UsuarioCreacionId = TecnicoId, FechaCreacion = new DateTime(2026, 2, 20, 12, 0, 0, DateTimeKind.Utc) };
        var deOtro = new Envio { NumeroEnvio = "ENV-DE-OTRO", UbicacionOrigenId = santiago.UbicacionId, UbicacionDestinoId = tecnologia.UbicacionId, EstadoEnvioId = recibido.EstadoEnvioId, Direccion = DireccionEnvioEnum.HaciaTecnologia, UsuarioSolicitanteId = UsuarioId, FechaCreacion = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc) };
        db.Envios.AddRange(ida, vuelta, deOtro);
        await db.SaveChangesAsync();

        var aperturaIda = new EnvioEquipo { EnvioId = ida.EnvioId, EquipoId = viajero.EquipoId, NumeroTicket = "T-500", Observaciones = "Falla de pantalla", UsuarioSolicitanteId = UsuarioId, TicketSinValidar = true, FechaCierreCaso = new DateTime(2026, 2, 21, 0, 0, 0, DateTimeKind.Utc), MotivoCierreCaso = "Reparado", FechaCreacion = ida.FechaCreacion };
        db.EnvioEquipos.Add(aperturaIda);
        await db.SaveChangesAsync();
        db.EnvioEquipos.AddRange(
            new EnvioEquipo { EnvioId = vuelta.EnvioId, EquipoId = viajero.EquipoId, NumeroTicket = "T-500", Observaciones = "Pantalla reemplazada", EnvioEquipoOrigenId = aperturaIda.EnvioEquipoId, UsuarioSolicitanteId = UsuarioId, FechaCreacion = vuelta.FechaCreacion },
            new EnvioEquipo { EnvioId = deOtro.EnvioId, EquipoId = ajeno.EquipoId, NumeroTicket = "T-600", Observaciones = "No enciende", UsuarioSolicitanteId = UsuarioId, FechaCreacion = deOtro.FechaCreacion });

        var llegada = new DateTime(2026, 1, 12, 15, 0, 0, DateTimeKind.Utc);
        db.Recepciones.Add(new Recepcion
        {
            EnvioId = ida.EnvioId,
            EstadoRecepcion = EstadoRecepcionEnum.CompletadaConIncidencia,
            UsuarioQueAsignoId = TecnicoId,
            FechaCreacion = llegada,
            Equipos =
            {
                new RecepcionEquipo
                {
                    EnvioEquipoId = aperturaIda.EnvioEquipoId,
                    EstadoRecepcionEquipo = EstadoRecepcionEquipoEnum.VerificadoConIncidencia,
                    FechaVerificacion = llegada,
                    Observaciones = "Sin cargador",
                    FechaCreacion = llegada,
                    UsuarioCreacionId = TecnicoId
                }
            }
        });
        db.Incidencias.Add(new Incidencia { EnvioId = ida.EnvioId, EnvioEquipoId = aperturaIda.EnvioEquipoId, Tipo = TiposIncidencia.Faltante, Descripcion = "Falta el cargador", FechaCreacion = llegada, UsuarioCreacionId = TecnicoId });
        db.HistorialEstadosEnvio.Add(new HistorialEstadoEnvio { EnvioId = ida.EnvioId, EstadoEnvioId = recibido.EstadoEnvioId, UbicacionId = tecnologia.UbicacionId, UsuarioId = TecnicoId, Fecha = llegada, NombreEstado = "Recibido en Tecnología", FechaCreacion = llegada });

        db.AsignacionesEquipo.AddRange(
            // Antes del viaje: no es de ninguno de los dos.
            new AsignacionEquipo { EquipoId = viajero.EquipoId, Accion = AccionInventarioEnum.CargaInicial, UbicacionNuevaId = azua.UbicacionId, UsuarioId = Guid.Empty, Fecha = new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc) },
            new AsignacionEquipo { EquipoId = viajero.EquipoId, Accion = AccionInventarioEnum.QuitarDeFilial, UbicacionAnteriorId = azua.UbicacionId, Motivo = "Retenido en Tecnología", UsuarioId = TecnicoId, Fecha = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc) },
            // La asignación crea el envío de vuelta un instante antes que él.
            new AsignacionEquipo { EquipoId = viajero.EquipoId, Accion = AccionInventarioEnum.Asignacion, UbicacionNuevaId = santiago.UbicacionId, EnvioId = vuelta.EnvioId, UsuarioId = TecnicoId, Fecha = vuelta.FechaCreacion.AddSeconds(-1) },
            new AsignacionEquipo { EquipoId = viajero.EquipoId, Accion = AccionInventarioEnum.Baja, UbicacionAnteriorId = santiago.UbicacionId, Motivo = "Obsoleto", UsuarioId = TecnicoId, Fecha = new DateTime(2026, 3, 5, 0, 0, 0, DateTimeKind.Utc) });
        await db.SaveChangesAsync();
        return db;
    }
}
