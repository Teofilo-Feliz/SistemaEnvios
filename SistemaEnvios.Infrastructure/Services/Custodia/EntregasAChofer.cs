using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Transportes;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// Crear y reemplazar asignaciones, en un solo sitio: lo usan la entrega al chofer y el cambio de
/// chofer desde el transporte, y las dos tienen que dejar el tramo igual.
/// </summary>
public sealed class EntregasAChofer(SistemaEnviosDbContext db)
{
    /// <summary>
    /// Quien entrega y quien recibe tienen que ser dos personas: si el chofer está vinculado al mismo
    /// usuario que entrega, una sola persona firmaría las dos partes de la custodia. Lo comprueban
    /// todos los caminos que entregan a un chofer (entrega, cambio en ruta, cambio desde el transporte).
    /// </summary>
    public static string EntregaASiMismo(string chofer) =>
        $"No puede entregarse los equipos a usted mismo: el chofer {chofer} está vinculado a su usuario. " +
        "Otra persona debe hacer la entrega.";

    /// <remarks>
    /// El QR nace con su vencimiento (MIN_VENCIMIENTO_QR_CHOFER vigente): si el superadministrador
    /// cambia el tiempo después, este QR sigue valiendo lo que se le dijo a quien entregó.
    /// </remarks>
    public async Task<AsignacionChofer> CrearAsync(
        Envio envio, Transporte transporte, ChoferInterno chofer, int estadoOrigenId,
        Guid usuarioId, DateTime fecha, CancellationToken ct, int? entregadoPorChoferId = null)
    {
        var minutos = await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoQrChofer, ct);
        // El vehículo del plan de hoy (día de RD de la entrega, no el UTC), sin terminar, con la
        // placa de este momento. Sin plan, el tramo sale sin vehículo. No mira el interruptor.
        var vehiculo = await RutaDelDia.Vigentes(db, DiaRd.De(fecha))
            .Where(p => p.ChoferInternoId == chofer.ChoferInternoId)
            .Select(p => new { p.VehiculoId, p.Vehiculo!.Placa })
            .FirstOrDefaultAsync(ct);
        var asignacion = new AsignacionChofer
        {
            EnvioId = envio.EnvioId,
            TransporteId = transporte.TransporteId,
            ChoferInternoId = chofer.ChoferInternoId,
            ChoferInterno = chofer,
            EstadoOrigenId = estadoOrigenId,
            EntregadoPorUsuarioId = usuarioId,
            EntregadoPorChoferInternoId = entregadoPorChoferId,
            TokenQr = Guid.NewGuid(),
            FechaEntrega = fecha,
            VenceQr = VigenciaCodigo.VenceEn(fecha, minutos),
            Resultado = ResultadoAsignacionChoferEnum.Pendiente,
            VehiculoId = vehiculo?.VehiculoId,
            PlacaVehiculoAlMomento = vehiculo?.Placa,
            Activa = true
        };
        db.AsignacionesChofer.Add(asignacion);
        return asignacion;
    }

    /// <summary>El token deja de servir: otro chofer va a recibir el envío.</summary>
    public static void Reemplazar(AsignacionChofer asignacion, DateTime fecha, string motivo)
    {
        asignacion.Resultado = ResultadoAsignacionChoferEnum.Reemplazada;
        asignacion.Activa = false;
        asignacion.FechaFin = fecha;
        asignacion.Motivo = motivo;
    }

    /// <summary>
    /// El envío llegó a destino: el tramo del chofer termina. Deja de verlo en "Mis envíos", pierde
    /// el alcance sobre él y el envío queda libre para otra asignación. No guarda.
    /// </summary>
    /// <returns>
    /// La asignación cerrada (o null si el envío no venía con un chofer), y si el propio chofer ya
    /// había marcado la entrega en destino antes de cerrarse.
    /// </returns>
    public static async Task<(AsignacionChofer? Asignacion, bool ChoferMarcoLaEntrega)> FinalizarActivaAsync(
        SistemaEnviosDbContext db, int envioId, DateTime fecha, CancellationToken ct)
    {
        var activa = await db.AsignacionesChofer.FirstOrDefaultAsync(
            x => x.EnvioId == envioId && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada, ct);
        if (activa is null) return (null, false);
        var marcada = activa.FechaEntregaDestino is not null;
        activa.Resultado = ResultadoAsignacionChoferEnum.Finalizada;
        activa.Activa = false;
        activa.FechaEntregaDestino ??= fecha;
        activa.FechaFin = fecha;
        return (activa, marcada);
    }

    /// <summary>
    /// El chofer pasa a tener el envío: ENTREGADO_CHOFER → RECIBIDO_CHOFER → EN_TRANSITO, la
    /// asignación queda confirmada y el transporte también. La usan la confirmación del chofer, la
    /// manual y el retiro declarado, que solo difieren en quién da fe. No guarda ni registra el
    /// evento: eso lo hace quien llama, con su tipo.
    /// </summary>
    /// <remarks>Requiere <c>a.Envio.EstadoEnvio</c> y <c>a.ChoferInterno</c> cargados.</remarks>
    public static async Task<SistemaEnvios.Application.Common.Result> AplicarConfirmacionAsync(
        SistemaEnviosDbContext db, MaquinaEstados maquina, AsignacionChofer a, TipoConfirmacionChoferEnum tipo,
        string observacionRecibido, Guid usuarioId, DateTime fecha, CancellationToken ct)
    {
        var chofer = a.ChoferInterno;
        var recibido = await maquina.AplicarAsync(a.Envio, Domain.Constants.EstadoEnvioCodigos.RecibidoPorChofer,
            usuarioId, fecha, observacionRecibido, ct);
        if (recibido.IsFailure) return recibido;
        var enRuta = await maquina.AplicarAsync(a.Envio, Domain.Constants.EstadoEnvioCodigos.EnTransito,
            usuarioId, fecha, $"En tránsito con el chofer {chofer.NombreCompleto}.", ct);
        if (enRuta.IsFailure) return enRuta;

        a.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        a.TipoConfirmacion = tipo;
        a.FechaConfirmacion = fecha;
        var interno = await db.TransportesInternos.SingleAsync(x => x.TransporteId == a.TransporteId, ct);
        interno.FechaEntregaTransportacion ??= a.FechaEntrega;
        interno.EntregaConfirmada = true;
        interno.FechaConfirmacionEntrega = fecha;
        interno.UsuarioConfirmacionId = usuarioId;
        // En un cambio de chofer en ruta, el transporte pasa al nuevo recién ahora: hasta que
        // confirmara, el que respondía era el anterior.
        if (a.EntregadoPorChoferInternoId is not null)
        {
            interno.ChoferInternoId = a.ChoferInternoId;
            interno.NombreChoferAlMomento = chofer.NombreCompleto;
            interno.NumeroEmpleadoAlMomento = chofer.NumeroEmpleado;
            // Y el anterior deja de responder justo ahora, no cuando Transportación hizo el cambio.
            var anterior = await db.AsignacionesChofer
                .Where(x => x.EnvioId == a.EnvioId && x.ChoferInternoId == a.EntregadoPorChoferInternoId
                    && x.Resultado == ResultadoAsignacionChoferEnum.Reemplazada && x.FechaFin == null)
                .OrderByDescending(x => x.AsignacionChoferId)
                .FirstOrDefaultAsync(ct);
            if (anterior is not null) anterior.FechaFin = fecha;
        }
        return SistemaEnvios.Application.Common.Result.Success();
    }

    /// <summary>
    /// En un cambio de chofer en ruta que no se concretó (el nuevo rechazó o su QR venció), el
    /// envío lo sigue teniendo el anterior: su asignación vuelve a estar activa. No guarda, y debe
    /// llamarse después de guardar la asignación del nuevo ya inactiva (índice único).
    /// </summary>
    public static async Task ReactivarAnteriorAsync(
        SistemaEnviosDbContext db, int envioId, int choferAnteriorId, CancellationToken ct)
    {
        var anterior = await db.AsignacionesChofer
            .Where(x => x.EnvioId == envioId && x.ChoferInternoId == choferAnteriorId
                && x.Resultado == ResultadoAsignacionChoferEnum.Reemplazada)
            .OrderByDescending(x => x.AsignacionChoferId)
            .FirstOrDefaultAsync(ct);
        if (anterior is null) return;
        anterior.Activa = true;
        anterior.Resultado = ResultadoAsignacionChoferEnum.Confirmada;
        anterior.FechaFin = null;
    }

    /// <summary>
    /// Para cambios que deben guardarse en dos pasos dentro de una transacción. El índice único
    /// "una asignación activa por envío" se comprueba fila por fila, así que la vieja tiene que
    /// quedar inactiva en la base antes de insertar la nueva. Va dentro de la estrategia de
    /// ejecución porque la conexión usa reintentos (EnableRetryOnFailure), y con ellos una
    /// transacción abierta a mano no se admite.
    /// </summary>
    public static Task EnTransaccionAsync(SistemaEnviosDbContext db, Func<Task> trabajo, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaccion = await db.Database.BeginTransactionAsync(ct);
            await trabajo();
            await transaccion.CommitAsync(ct);
        });
}

/// <summary>
/// Se lanza dentro de <see cref="EntregasAChofer.EnTransaccionAsync"/> cuando un paso falla después
/// de un primer guardado: salir sin más confirmaría la mitad del trabajo. Al lanzarla, la
/// transacción no llega al commit y se deshace; quien llama la atrapa y devuelve el resultado.
/// </summary>
public sealed class OperacionRevertida(SistemaEnvios.Application.Common.Result resultado)
    : Exception(resultado.Error)
{
    public SistemaEnvios.Application.Common.Result Resultado { get; } = resultado;
}
