using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Un envío interno listo para la custodia por chofer: todos los estados, las transiciones que
/// usa la custodia (igual que 20261105_CustodiaChofer.sql) y un chofer con usuario vinculado.
/// </summary>
internal sealed class EscenarioCustodia
{
    public static readonly Guid UsuarioFilial = Guid.Parse("1f1f1f1f-0000-4000-8000-000000000001");
    public static readonly Guid UsuarioChofer = Guid.Parse("c0c0c0c0-0000-4000-8000-000000000002");
    public static readonly Guid UsuarioOtroChofer = Guid.Parse("c0c0c0c0-0000-4000-8000-000000000003");
    public static readonly Guid UsuarioTramite = Guid.Parse("7a7a7a7a-0000-4000-8000-000000000004");
    public static readonly Guid UsuarioOtroTramite = Guid.Parse("7a7a7a7a-0000-4000-8000-000000000005");

    public required SistemaEnviosDbContext Db { get; init; }
    public required Dictionary<string, EstadoEnvio> Estados { get; init; }
    public required Ubicacion Filial { get; init; }
    public required Ubicacion Tecnologia { get; init; }
    public required ChoferInterno Chofer { get; init; }
    public required ChoferInterno OtroChofer { get; init; }
    public required TipoTransporte TipoInterno { get; init; }
    public required TipoTransporte TipoPrivado { get; init; }

    public const int FilialExternaId = 41;

    private static readonly (string De, string A)[] Transiciones =
    [
        // Flujo actual que sigue vivo.
        (EstadoEnvioCodigos.EntregadoATransportacion, EstadoEnvioCodigos.EnTransito),
        (EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.RecibidoPorTransportacion),
        (EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTecnologia),
        (EstadoEnvioCodigos.EnPreparacionTecnologia, EstadoEnvioCodigos.DespachadoPorTecnologia),
        (EstadoEnvioCodigos.DespachadoPorTecnologia, EstadoEnvioCodigos.EnTransportacion),
        (EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.RecibidoEnFilial),
        // La filial recibe con motivo lo que el chofer no marcó, con un equipo con problema.
        (EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.RecibidoEnFilialConIncidencia),
        (EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.IncidenciaEnTransportacion),
        (EstadoEnvioCodigos.IncidenciaEnTransportacion, EstadoEnvioCodigos.EnTransito),
        (EstadoEnvioCodigos.EnFilial, EstadoEnvioCodigos.DespachadoTransportePrivado),
        (EstadoEnvioCodigos.DespachadoTransportePrivado, EstadoEnvioCodigos.EnTransito),
        // Custodia por chofer.
        (EstadoEnvioCodigos.EnFilial, EstadoEnvioCodigos.EntregadoAChofer),
        (EstadoEnvioCodigos.EnTransportacion, EstadoEnvioCodigos.EntregadoAChofer),
        (EstadoEnvioCodigos.IncidenciaEnTransportacion, EstadoEnvioCodigos.EntregadoAChofer),
        (EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.RecibidoPorChofer),
        (EstadoEnvioCodigos.RecibidoPorChofer, EstadoEnvioCodigos.EnTransito),
        (EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.EnFilial),
        (EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.EnTransportacion),
        (EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.IncidenciaEnTransportacion),
        (EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.PendienteRecepcionFilial),
        (EstadoEnvioCodigos.PendienteRecepcionFilial, EstadoEnvioCodigos.RecibidoEnFilial),
        (EstadoEnvioCodigos.PendienteRecepcionFilial, EstadoEnvioCodigos.RecibidoEnFilialConIncidencia),
        // Deshacer un "entregué en la filial" marcado por error.
        (EstadoEnvioCodigos.PendienteRecepcionFilial, EstadoEnvioCodigos.EnTransito),
        // Trámite y Archivo (igual que 20261127_TramiteArchivo.sql): recoge en Transportación,
        // entrega en Tecnología, y Tecnología verifica; o recibe directo si Trámite no marcó la entrega.
        (EstadoEnvioCodigos.RecibidoPorTransportacion, EstadoEnvioCodigos.RecibidoPorTramiteArchivo),
        (EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.EntregadoATecnologia),
        (EstadoEnvioCodigos.EntregadoATecnologia, EstadoEnvioCodigos.RecibidoPorTecnologia),
        (EstadoEnvioCodigos.EntregadoATecnologia, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia),
        (EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.RecibidoPorTecnologia),
        (EstadoEnvioCodigos.RecibidoPorTramiteArchivo, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia),
        // Confirmación de la entrega en la sede (igual que 20261130_ConfirmacionEntregaSede.sql): el
        // chofer entrega y Transportación confirma. EN_TRANSITO -> RECIBIDO_TRANSPORTACION, arriba,
        // queda como respaldo "en nombre del chofer".
        (EstadoEnvioCodigos.EnTransito, EstadoEnvioCodigos.PendienteRecepcionTransportacion),
        (EstadoEnvioCodigos.PendienteRecepcionTransportacion, EstadoEnvioCodigos.RecibidoPorTransportacion),
    ];

    /// <summary>El catálogo de tipos de incidencia con los seis de sistema, igual que el script de la base.</summary>
    public static void SembrarTiposIncidencia(SistemaEnviosDbContext db) =>
        db.TiposIncidencia.AddRange(TiposIncidencia.DeSistema.Select(x => new TipoIncidencia
        {
            Codigo = x.Codigo, Nombre = x.Nombre, Ambito = x.Ambito, Activo = true, Sistema = true
        }));

    public static SistemaEnviosDbContext CrearContexto() => new(
        new DbContextOptionsBuilder<SistemaEnviosDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            // Igual que en la API (DependencyInjection): cada movimiento del historial guarda el nombre de su estado.
            .AddInterceptors(new SelloNombreEstadoInterceptor())
            .Options);

    public static async Task<EscenarioCustodia> CrearAsync(SistemaEnviosDbContext db)
    {
        var codigos = typeof(EstadoEnvioCodigos).GetFields()
            .Where(x => x.IsLiteral && x.FieldType == typeof(string))
            .Select(x => (string)x.GetRawConstantValue()!)
            .ToArray();
        var finales = new[]
        {
            EstadoEnvioCodigos.RecibidoPorTecnologia, EstadoEnvioCodigos.RecibidoPorTecnologiaConIncidencia,
            EstadoEnvioCodigos.RecibidoEnFilial, EstadoEnvioCodigos.RecibidoEnFilialConIncidencia,
            EstadoEnvioCodigos.RecepcionValidadaEnFilial
        };
        var estados = codigos.ToDictionary(x => x, x => new EstadoEnvio
        {
            Codigo = x, Nombre = x, Activo = true, EsFinal = finales.Contains(x)
        });
        var filial = new Ubicacion { Nombre = "Filial La Vega", CodigoCentro = "LA-VEGA", FilialExternaId = FilialExternaId, Tipo = TipoUbicacionEnum.Filial, Activo = true };
        var tecnologia = new Ubicacion { Nombre = "Tecnología", CodigoCentro = "TECNOLOGIA", Tipo = TipoUbicacionEnum.Tecnologia, Activo = true };
        var interno = new TipoTransporte { Codigo = "INTERNO", Nombre = "Interno", Estrategia = EstrategiaTransporteEnum.TransportacionInstitucional, Activo = true };
        var privado = new TipoTransporte { Codigo = "PRIVADO", Nombre = "Privado", Estrategia = EstrategiaTransporteEnum.EntregaDirectaTecnologia, Activo = true };
        var chofer = new ChoferInterno { NombreCompleto = "Ramón Castillo", NumeroEmpleado = "EMP-4101", Activo = true, UsuarioId = UsuarioChofer };
        var otro = new ChoferInterno { NombreCompleto = "José Encarnación", NumeroEmpleado = "EMP-4102", Activo = true, UsuarioId = UsuarioOtroChofer };
        var tipoEquipo = new TipoEquipo { Nombre = "Laptop", Activo = true };
        db.AddRange(estados.Values);
        db.AddRange(filial, tecnologia, interno, privado, chofer, otro, tipoEquipo);
        SembrarTiposIncidencia(db);
        await db.SaveChangesAsync();

        db.TransicionesEstadoEnvio.AddRange(Transiciones.Select(x => new TransicionEstadoEnvio
        {
            EstadoOrigenId = estados[x.De].EstadoEnvioId,
            EstadoDestinoId = estados[x.A].EstadoEnvioId,
            Activo = true
        }));
        await db.SaveChangesAsync();

        return new EscenarioCustodia
        {
            Db = db, Estados = estados, Filial = filial, Tecnologia = tecnologia,
            Chofer = chofer, OtroChofer = otro, TipoInterno = interno, TipoPrivado = privado
        };
    }

    /// <summary>Envío con transporte interno a cargo de <see cref="Chofer"/> y N equipos.</summary>
    public async Task<Envio> EnvioAsync(
        string codigoEstado,
        DireccionEnvioEnum direccion = DireccionEnvioEnum.HaciaTecnologia,
        int equipos = 2,
        bool privado = false,
        ChoferInterno? chofer = null,
        bool conTransporte = true)
    {
        chofer ??= Chofer;
        var haciaTecnologia = direccion == DireccionEnvioEnum.HaciaTecnologia;
        var envio = new Envio
        {
            NumeroEnvio = $"ENV-2026-11-{Db.Envios.Count() + 1:000000}",
            UbicacionOrigenId = haciaTecnologia ? Filial.UbicacionId : Tecnologia.UbicacionId,
            UbicacionDestinoId = haciaTecnologia ? Tecnologia.UbicacionId : Filial.UbicacionId,
            EstadoEnvioId = Estados[codigoEstado].EstadoEnvioId,
            Direccion = direccion,
            UsuarioSolicitanteId = UsuarioFilial
        };
        Db.Envios.Add(envio);
        await Db.SaveChangesAsync();

        if (!conTransporte)
        {
            for (var i = 0; i < equipos; i++)
                await AgregarEquipoAsync(envio);
            return envio;
        }

        var transporte = new Transporte
        {
            EnvioId = envio.EnvioId,
            TipoTransporteId = privado ? TipoPrivado.TipoTransporteId : TipoInterno.TipoTransporteId
        };
        if (privado)
            transporte.Privado = new TransportePrivado { NombreResponsable = "R", Parentesco = "P", DocumentoResponsable = "00112345678", PlacaVehiculo = "A1" };
        else
            transporte.Interno = new TransporteInterno
            {
                ChoferInternoId = chofer.ChoferInternoId,
                NombreChoferAlMomento = chofer.NombreCompleto,
                NumeroEmpleadoAlMomento = chofer.NumeroEmpleado
            };
        Db.Transportes.Add(transporte);

        for (var i = 0; i < equipos; i++)
            await AgregarEquipoAsync(envio);

        await Db.SaveChangesAsync();
        return envio;
    }

    /// <summary>
    /// Envío interno hacia Tecnología que el chofer ya dejó en la sede (RECIBIDO_TRANSPORTACION):
    /// lo que Trámite y Archivo tiene pendiente de recoger.
    /// </summary>
    public Task<Envio> EnvioEnTransportacionAsync(int equipos = 3) =>
        EnvioAsync(EstadoEnvioCodigos.RecibidoPorTransportacion, DireccionEnvioEnum.HaciaTecnologia, equipos);

    public async Task<EnvioEquipo> AgregarEquipoAsync(Envio envio)
    {
        var tipo = await Db.TiposEquipo.FirstAsync();
        var equipo = new Equipo
        {
            CodigoActivo = $"ADR-{Db.Equipos.Count() + 100:000}",
            NumeroSerie = $"SN-{Guid.NewGuid():N}"[..12],
            TipoEquipoId = tipo.TipoEquipoId,
            UbicacionActualId = envio.UbicacionOrigenId,
            Marca = "Dell",
            Modelo = "Latitude"
        };
        Db.Equipos.Add(equipo);
        await Db.SaveChangesAsync();
        var linea = new EnvioEquipo
        {
            EnvioId = envio.EnvioId, EquipoId = equipo.EquipoId, NumeroTicket = "1001",
            Observaciones = "x", UsuarioSolicitanteId = UsuarioFilial
        };
        Db.EnvioEquipos.Add(linea);
        await Db.SaveChangesAsync();
        return linea;
    }

    public Task<Envio> RecargarAsync(Envio envio) =>
        Db.Envios.Include(x => x.EstadoEnvio).SingleAsync(x => x.EnvioId == envio.EnvioId);
}
