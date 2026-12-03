using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

public sealed class ChoferService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    MaquinaEstados maquina,
    RegistroCustodia registro,
    TimeProvider reloj,
    IValidator<ConfirmarEntregaRequest> validarConfirmacion,
    IValidator<RechazarEntregaRequest> validarRechazo,
    // Solo lo usan "Mis envíos" y el historial, para que quien supervisa (Global o Transportación)
    // vea los de cualquier chofer. Opcional para no tocar a quienes construyen el servicio sin él
    // (las pruebas): sin él, nadie supervisa.
    IAlcanceEnvios? alcance = null) : IChoferService
{
    private const string NoEsTuya = "La entrega no existe o no está asignada a ti.";
    private const string YaProcesada = "La entrega ya fue procesada.";
    private const string Reasignada = "Esta entrega fue reasignada a otro chofer.";
    private const string ClaveTransportacion = "TRANSPORTACION";
    /// <summary>El rango más largo del historial: el mismo tope que el de Trámite y Archivo.</summary>
    private const int DiasHistorialMaximo = 92;

    public async Task<Result<MisEnviosResponse>> ListarMisEnviosAsync(int? choferInternoId = null, CancellationToken ct = default)
    {
        static Result<MisEnviosResponse> Fallo(string error, ErrorType tipo) => Result<MisEnviosResponse>.Failure(error, tipo);
        var sinVincular = Result<MisEnviosResponse>.Success(new MisEnviosResponse(false, [], [], [], []));
        if (usuario.UserId is not Guid usuarioId)
            return Fallo("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        // Global (superadministrador) o Transportación supervisan: ven la pantalla del chofer que elijan, en solo
        // consulta. No se registra como chofer: no lo es.
        var supervision = await SupervisaChoferesAsync(ct);
        ChoferInterno? chofer;
        if (supervision)
        {
            if (choferInternoId is not int elegido) return sinVincular;
            chofer = await db.ChoferesInternos.AsNoTracking().FirstOrDefaultAsync(x => x.ChoferInternoId == elegido, ct);
            if (chofer is null) return Fallo("El chofer no existe.", ErrorType.NotFound);
        }
        else
        {
            // Solo quien entra con el permiso del chofer queda en la lista para vincularlo. Antes era
            // todo el que abría la pantalla; ahora también la consulta quien tiene envios.consultar.
            if (usuario.Permissions.Contains(PermissionNames.TransportesChofer, StringComparer.OrdinalIgnoreCase))
                await RegistrarUsuarioChoferAsync(usuarioId, ct);
            chofer = await db.ChoferesInternos.AsNoTracking().FirstOrDefaultAsync(x => x.UsuarioId == usuarioId && x.Activo, ct);
            if (choferInternoId is int pedido && pedido != chofer?.ChoferInternoId)
                return Fallo("Solo puedes ver tu propia pantalla de chofer.", ErrorType.Forbidden);
            if (chofer is null) return sinVincular;
        }

        var asignaciones = await db.AsignacionesChofer.AsNoTracking()
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionOrigen)
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionDestino)
            .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .Where(x => x.ChoferInternoId == chofer.ChoferInternoId && x.Activa)
            .OrderBy(x => x.FechaEntrega)
            .ToListAsync(ct);
        var envioIds = asignaciones.Select(x => x.EnvioId).ToList();
        var equipos = await db.EnvioEquipos.AsNoTracking()
            .Where(x => envioIds.Contains(x.EnvioId))
            .GroupBy(x => x.EnvioId)
            .Select(g => new { EnvioId = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.EnvioId, x => x.Total, ct);
        int Equipos(int envioId) => equipos.GetValueOrDefault(envioId);

        var porConfirmar = asignaciones
            .Where(x => x.Resultado == ResultadoAsignacionChoferEnum.Pendiente)
            // El QR es del chofer: en supervisión no se da (con él se abre su entrega).
            .Select(x => new EntregaPendienteChofer(supervision ? Guid.Empty : x.TokenQr, x.EnvioId, x.Envio.NumeroEnvio,
                x.Envio.UbicacionOrigen.Nombre, Equipos(x.EnvioId), x.FechaEntrega, x.FechaPrimerEscaneo))
            .ToList();

        // Lo ya entregado en la sede o en una filial sigue en su lista hasta que quien recibe
        // confirme, con el QR y el código que tiene que mostrar.
        var minutos = new Dictionary<string, int>
        {
            [EstadoEnvioCodigos.PendienteRecepcionTransportacion] = await MinutosCodigoSedeAsync(ct),
            [EstadoEnvioCodigos.PendienteRecepcionFilial] = await MinutosCodigoAsync(ParametrosSistemaCodigos.MinVencimientoCodigoFilial, ct)
        };
        var ahoraSede = Ahora();
        EnvioChoferItem Item(AsignacionChofer x)
        {
            var estado = x.Envio.EstadoEnvio.Codigo;
            var enDestino = PorConfirmarEnDestino(estado);
            var vale = enDestino ? minutos[estado] : 0;
            // Tomado por quien recibe (QR de un solo uso): el token se conserva (es la clave del
            // lote y la ruta de renovar), pero el código ya no se da y el QR no se dibuja. Vencido el
            // código, la toma terminó: se ve como cualquier lote vencido.
            var tomado = enDestino && RecepcionSedeService.TomaVigente(x, vale, ahoraSede);
            // En supervisión, ni el QR ni el código del lote: son lo que el chofer muestra a quien
            // recibe. Sí cuándo vence y quién lo escaneó.
            return new EnvioChoferItem(x.EnvioId, x.Envio.NumeroEnvio, x.Envio.UbicacionOrigen.Nombre,
                x.Envio.UbicacionDestino.Nombre, Equipos(x.EnvioId), estado,
                enDestino && !supervision ? x.TokenEntregaSede : null,
                enDestino && !tomado && !supervision ? x.CodigoEntregaSede : null,
                enDestino ? VigenciaCodigo.Vence(x.VenceCodigoEntregaSede, x.FechaCodigoEntregaSede, vale) : null,
                tomado ? x.NombreEscaneoSede : null,
                tomado ? x.FechaEscaneoSede : null);
        }

        // Lo que va hacia Tecnología se entrega en Transportación, todo junto. Lo que va a filiales,
        // en cada filial: un grupo por destino, también por lote (un QR para lo que deja en esa filial).
        var grupos = asignaciones
            .Where(x => x.Resultado == ResultadoAsignacionChoferEnum.Confirmada)
            .GroupBy(x => x.Envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
                ? (Clave: ClaveTransportacion, Destino: "Transportación", Lote: true)
                : (Clave: $"UBICACION-{x.Envio.UbicacionDestinoId}", Destino: x.Envio.UbicacionDestino.Nombre, Lote: true))
            .OrderBy(g => g.Key.Clave == ClaveTransportacion ? 0 : 1).ThenBy(g => g.Key.Destino)
            .Select(g => new GrupoDestinoChofer(g.Key.Clave, g.Key.Destino, g.Key.Lote, g.Select(Item).ToList()))
            .ToList();

        var confirmadas = asignaciones
            .Where(x => x.Resultado == ResultadoAsignacionChoferEnum.Confirmada && x.TipoConfirmacion == TipoConfirmacionChoferEnum.Declarada)
            .Select(x => x.AsignacionChoferId).ToList();
        var reconocidas = await db.EventosCustodia.AsNoTracking()
            .Where(x => x.AsignacionChoferId != null && confirmadas.Contains(x.AsignacionChoferId.Value)
                && x.Tipo == TiposEventoCustodia.Confirmacion)
            .Select(x => x.AsignacionChoferId!.Value).ToListAsync(ct);
        var porReconocer = asignaciones
            .Where(x => confirmadas.Contains(x.AsignacionChoferId) && !reconocidas.Contains(x.AsignacionChoferId))
            .Select(x => x.EnvioId).ToList();

        // Transportación se lo pasó a otro chofer y ese chofer aún no confirma: responde éste.
        var esperando = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Pendiente
                && x.EntregadoPorChoferInternoId == chofer.ChoferInternoId)
            .OrderBy(x => x.FechaEntrega)
            .Select(x => new EnvioEsperandoChofer(x.EnvioId, x.Envio.NumeroEnvio, x.Envio.UbicacionDestino.Nombre,
                x.ChoferInterno.NombreCompleto, x.FechaEntrega))
            .ToListAsync(ct);

        return Result<MisEnviosResponse>.Success(new MisEnviosResponse(true, porConfirmar, grupos, porReconocer, esperando));
    }

    public async Task<Result> ReconocerRetiroDeclaradoAsync(int envioId, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var asignacion = await db.AsignacionesChofer.Include(x => x.ChoferInterno).FirstOrDefaultAsync(
            x => x.EnvioId == envioId && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada
                && x.TipoConfirmacion == TipoConfirmacionChoferEnum.Declarada, ct);
        // De lo que no es suyo no se dice nada: igual que si no existiera.
        if (asignacion is null || asignacion.ChoferInterno.UsuarioId != usuarioId)
            return Result.Failure("No tienes una custodia declarada pendiente de reconocer en ese envío.", ErrorType.NotFound);

        var yaReconocida = await db.EventosCustodia.AnyAsync(
            x => x.AsignacionChoferId == asignacion.AsignacionChoferId && x.Tipo == TiposEventoCustodia.Confirmacion, ct);
        if (yaReconocida) return Result.Success();

        registro.Registrar(envioId, TiposEventoCustodia.Confirmacion, usuarioId, Ahora(), asignacion.AsignacionChoferId,
            asignacion.ChoferInternoId, dispositivo, "El chofer reconoce la custodia declarada por quien entregó.");
        await unitOfWork.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>República Dominicana no tiene horario de verano: siempre UTC−4.</summary>
    private static readonly TimeSpan DesfaseRepublicaDominicana = TimeSpan.FromHours(-4);

    public async Task<Result<IReadOnlyList<EntregaCerradaChofer>>> ListarHistorialAsync(
        DateOnly? desde, DateOnly? hasta, int? choferInternoId = null, CancellationToken ct = default)
    {
        static Result<IReadOnlyList<EntregaCerradaChofer>> Fallo(string error, ErrorType tipo) =>
            Result<IReadOnlyList<EntregaCerradaChofer>>.Failure(error, tipo);
        if (usuario.UserId is not Guid usuarioId)
            return Fallo("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var asignaciones = db.AsignacionesChofer.AsNoTracking().Where(x => !x.Activa);
        if (await SupervisaChoferesAsync(ct))
        {
            // Quien supervisa: lo de todos los choferes, o lo del que elija. No el suyo, que no tiene.
            if (choferInternoId is int elegido) asignaciones = asignaciones.Where(x => x.ChoferInternoId == elegido);
        }
        else
        {
            var chofer = await db.ChoferesInternos.AsNoTracking()
                .Where(x => x.UsuarioId == usuarioId).Select(x => (int?)x.ChoferInternoId).FirstOrDefaultAsync(ct);
            if (choferInternoId is int pedido && pedido != chofer)
                return Fallo("Solo puedes consultar tu propio historial.", ErrorType.Forbidden);
            if (chofer is not int propio) return Result<IReadOnlyList<EntregaCerradaChofer>>.Success([]);
            asignaciones = asignaciones.Where(x => x.ChoferInternoId == propio);
        }

        // El día se cuenta en hora local, no en UTC: lo que el chofer hizo a las 9 p. m. es de hoy.
        // Sin fechas, los últimos DIAS_HISTORIAL_POR_DEFECTO días, como el historial de Trámite.
        var ultimo = hasta ?? DateOnly.FromDateTime(Ahora().Add(DesfaseRepublicaDominicana));
        var diasPorDefecto = desde is null
            ? await ParametroVigente.ValorAsync(db, ParametrosSistemaCodigos.DiasHistorialPorDefecto,
                ParametrosSistemaPorOmision.DiasHistorialPorDefecto, ct)
            : 1;
        var primero = desde ?? ultimo.AddDays(-(diasPorDefecto - 1));
        if (primero > ultimo) return Fallo("La fecha inicial no puede ser posterior a la final.", ErrorType.Validation);
        if (ultimo.DayNumber - primero.DayNumber + 1 > DiasHistorialMaximo)
            return Fallo($"El historial se consulta por un máximo de {DiasHistorialMaximo} días.", ErrorType.Validation);
        var inicio = primero.ToDateTime(TimeOnly.MinValue) - DesfaseRepublicaDominicana;
        var fin = ultimo.AddDays(1).ToDateTime(TimeOnly.MinValue) - DesfaseRepublicaDominicana;

        // Una entrega en filial cuenta el día en que el chofer la dejó, no el día en que la filial
        // la verificó: es lo que el chofer hizo. Partido en dos en vez de "(FechaEntregaDestino ??
        // FechaFin) en el día": con COALESCE la base recorre la tabla entera —lo que pesa cuando
        // Global ve a todos los choferes—; así cada mitad usa su índice.
        var historial = await asignaciones
            .Where(x => (x.FechaEntregaDestino >= inicio && x.FechaEntregaDestino < fin)
                || (x.FechaEntregaDestino == null && x.FechaFin >= inicio && x.FechaFin < fin))
            .OrderByDescending(x => x.FechaEntregaDestino ?? x.FechaFin)
            .Select(x => new EntregaCerradaChofer(x.EnvioId, x.Envio.NumeroEnvio, x.Envio.UbicacionOrigen.Nombre,
                x.Envio.UbicacionDestino.Nombre, x.Resultado, (x.FechaEntregaDestino ?? x.FechaFin)!.Value, x.Motivo,
                x.ChoferInterno.NombreCompleto))
            .ToListAsync(ct);
        return Result<IReadOnlyList<EntregaCerradaChofer>>.Success(historial);
    }

    public async Task<Result<IReadOnlyList<ChoferDelHistorial>>> ListarChoferesDelHistorialAsync(CancellationToken ct = default)
    {
        if (usuario.UserId is null)
            return Result<IReadOnlyList<ChoferDelHistorial>>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        if (!await SupervisaChoferesAsync(ct))
            return Result<IReadOnlyList<ChoferDelHistorial>>.Failure("Solo Transportación o el superadministrador consultan a los choferes.", ErrorType.Forbidden);

        // Los inactivos también: su historial sigue ahí. Al final, para que no estorben.
        var choferes = await db.ChoferesInternos.AsNoTracking()
            .OrderByDescending(x => x.Activo).ThenBy(x => x.NombreCompleto)
            .Select(x => new ChoferDelHistorial(x.ChoferInternoId, x.NombreCompleto, x.Activo))
            .ToListAsync(ct);
        return Result<IReadOnlyList<ChoferDelHistorial>>.Success(choferes);
    }

    /// <summary>
    /// Quien supervisa a los choferes en solo consulta: el superadministrador (Global) y
    /// Transportación, que administra la flota.
    /// </summary>
    private async Task<bool> SupervisaChoferesAsync(CancellationToken ct) =>
        alcance is not null && await alcance.ResolverPerfilAsync(ct) is PerfilAlcance.Global or PerfilAlcance.Transportacion;

    public async Task<Result<EntregaParaChoferResponse>> AbrirEntregaAsync(
        Guid token, DatosDispositivo dispositivo, bool escaneado = true, CancellationToken ct = default)
    {
        var (asignacion, error) = await BuscarPropiaAsync(token, dispositivo, ct);
        if (asignacion is null) return Result<EntregaParaChoferResponse>.Failure(error!.Error!, error.ErrorType);

        // Solo leer el QR cuenta como escaneo: es lo que prueba que el chofer estuvo frente a
        // quien entrega, y de eso dependen la alerta de 15 minutos y el retiro declarado.
        // Y solo mientras la entrega espera al chofer: reabrir una ya confirmada o rechazada no es
        // escanear nada, y contarlo ensuciaría el monitor de custodia.
        // Un segundo intento si la revisión automática (alerta o vencimiento) tocó la asignación en
        // el mismo instante: el escaneo no puede terminar en un error del servidor.
        for (var intento = 0; escaneado && asignacion.Activa && asignacion.Resultado == ResultadoAsignacionChoferEnum.Pendiente; intento++)
        {
            var fecha = Ahora();
            asignacion.FechaPrimerEscaneo ??= fecha;
            registro.Registrar(asignacion.EnvioId, TiposEventoCustodia.Escaneo, usuario.UserId, fecha,
                asignacion.AsignacionChoferId, asignacion.ChoferInternoId, dispositivo);
            try
            {
                await unitOfWork.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateConcurrencyException) when (intento == 0)
            {
                db.ChangeTracker.Clear();
                (asignacion, error) = await BuscarPropiaAsync(token, dispositivo, ct);
                if (asignacion is null) return Result<EntregaParaChoferResponse>.Failure(error!.Error!, error.ErrorType);
            }
        }

        // Un QR ya usado (confirmado, rechazado, vencido o reasignado) solo dice cómo quedó: no
        // vuelve a mostrar los equipos, porque ya no hay nada que verificar con él.
        var vigente = asignacion.Activa && asignacion.Resultado == ResultadoAsignacionChoferEnum.Pendiente;
        var equipos = !vigente ? [] : await PorVerificar(asignacion.EnvioId).AsNoTracking()
            .OrderBy(x => x.EnvioEquipoId)
            .Select(x => new EquipoParaVerificar(x.EnvioEquipoId, x.Equipo.CodigoActivo, x.Equipo.NumeroSerie,
                x.Equipo.TipoEquipo.Nombre, x.Equipo.Marca, x.Equipo.Modelo))
            .ToListAsync(ct);
        var envio = asignacion.Envio;
        var anterior = asignacion.EntregadoPorChoferInternoId is int anteriorId
            ? await db.ChoferesInternos.AsNoTracking().Where(x => x.ChoferInternoId == anteriorId)
                .Select(x => x.NombreCompleto).FirstOrDefaultAsync(ct)
            : null;
        return Result<EntregaParaChoferResponse>.Success(new EntregaParaChoferResponse(
            asignacion.TokenQr, envio.EnvioId, envio.NumeroEnvio, envio.UbicacionOrigen.Nombre,
            envio.UbicacionDestino.Nombre, asignacion.Resultado, equipos, anterior));
    }

    public async Task<Result<SalidaParaChoferResponse>> AbrirSalidaAsync(
        Guid tokenSalida, DatosDispositivo dispositivo, bool escaneado = true, CancellationToken ct = default)
    {
        // Cada entrega se abre con su propio token, como si se hubiera leído su QR: así el escaneo,
        // el escaneo no autorizado y lo que se muestra quedan exactamente igual que con un envío.
        var tokens = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.TokenSalida == tokenSalida)
            .OrderBy(x => x.Envio.UbicacionDestino.Nombre).ThenBy(x => x.Envio.NumeroEnvio)
            .Select(x => x.TokenQr)
            .ToListAsync(ct);
        if (tokens.Count == 0) return Result<SalidaParaChoferResponse>.Failure(NoEsTuya, ErrorType.NotFound);

        var entregas = new List<EntregaParaChoferResponse>();
        foreach (var token in tokens)
        {
            var abierta = await AbrirEntregaAsync(token, dispositivo, escaneado, ct);
            if (abierta.IsFailure)
                return Result<SalidaParaChoferResponse>.Failure(abierta.Error!, abierta.ErrorType);
            entregas.Add(abierta.Value!);
        }
        return Result<SalidaParaChoferResponse>.Success(new SalidaParaChoferResponse(tokenSalida, entregas));
    }

    public async Task<Result> ConfirmarEntregaAsync(
        Guid token, ConfirmarEntregaRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var validacion = await validarConfirmacion.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Result.Failure(validacion.ToErrorMessage(), ErrorType.Validation);

        var (asignacion, error) = await BuscarPropiaAsync(token, dispositivo, ct);
        if (asignacion is null) return error!;
        var pendiente = VerificarPendiente(asignacion);
        if (pendiente.IsFailure) return pendiente;

        // Solo en un cambio de chofer en ruta puede faltar algo: el chofer nuevo recibe en la
        // carretera lo que traía el anterior. En cualquier otra entrega, si falta un equipo no se
        // confirma: se rechaza, y el envío vuelve a quien lo entregó.
        var faltantes = (request.EnvioEquipoIdsFaltantes ?? []).Distinct().ToList();
        if (faltantes.Count > 0 && asignacion.EntregadoPorChoferInternoId is null)
            return Result.Failure("Solo en un cambio de chofer se puede confirmar con faltantes.", ErrorType.Validation);
        if (request.EnvioEquipoIds.Intersect(faltantes).Any())
            return Result.Failure("Un equipo no puede estar verificado y faltante a la vez.", ErrorType.Validation);

        var delEnvio = await PorVerificar(asignacion.EnvioId).Select(x => x.EnvioEquipoId).ToListAsync(ct);
        if (!delEnvio.ToHashSet().SetEquals(request.EnvioEquipoIds.Concat(faltantes)))
            return Result.Failure(faltantes.Count > 0
                ? "Indica por cada equipo si lo tienes o si falta."
                : "Debes verificar todos los equipos del envío.", ErrorType.Validation);

        var usuarioId = usuario.UserId!.Value;
        var fecha = Ahora();
        var nombre = asignacion.ChoferInterno.NombreCompleto;
        var confirmada = await EntregasAChofer.AplicarConfirmacionAsync(db, maquina, asignacion, TipoConfirmacionChoferEnum.Chofer,
            faltantes.Count == 0
                ? $"El chofer {nombre} verificó y confirmó los {delEnvio.Count} equipos."
                : $"El chofer {nombre} confirmó {delEnvio.Count - faltantes.Count} de {delEnvio.Count} equipos; faltan {faltantes.Count}.",
            usuarioId, fecha, ct);
        if (confirmada.IsFailure) return confirmada;
        if (faltantes.Count > 0)
        {
            var anterior = await db.ChoferesInternos.AsNoTracking()
                .Where(x => x.ChoferInternoId == asignacion.EntregadoPorChoferInternoId)
                .Select(x => x.NombreCompleto).SingleAsync(ct);
            var nombres = await db.EnvioEquipos.AsNoTracking().Where(x => faltantes.Contains(x.EnvioEquipoId))
                .Select(x => x.Equipo.CodigoActivo ?? x.Equipo.NumeroSerie ?? "#" + x.EnvioEquipoId).ToListAsync(ct);
            db.Notificaciones.Add(AvisosDeCustodia.FaltanteEnCambio(asignacion.EnvioId, asignacion.Envio.NumeroEnvio,
                nombre, anterior, string.Join(", ", nombres), fecha));
            // Del equipo, no del tramo (CK_Incidencias_UnSoloAlcance); el tramo lo lleva el envío.
            foreach (var equipo in faltantes)
                db.Incidencias.Add(new Incidencia
                {
                    EnvioId = asignacion.EnvioId,
                    EnvioEquipoId = equipo,
                    Tipo = TiposIncidencia.Faltante,
                    Descripcion = $"Faltante detectado en el cambio de chofer. Último responsable: {anterior}.",
                    FechaCreacion = fecha,
                    UsuarioCreacionId = usuarioId
                });
        }
        registro.Registrar(asignacion.EnvioId, TiposEventoCustodia.Confirmacion, usuarioId, fecha,
            asignacion.AsignacionChoferId, asignacion.ChoferInternoId, ConUbicacion(dispositivo, request.Latitud, request.Longitud));

        return await GuardarAsync(ct);
    }

    public async Task<Result<EntregaSedeResponse>> EntregarEnTransportacionAsync(
        EntregaLoteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        static Result<EntregaSedeResponse> Fallo(string error, ErrorType tipo) => Result<EntregaSedeResponse>.Failure(error, tipo);
        var ids = (request.EnvioIds ?? []).Distinct().ToList();
        if (ids.Count == 0) return Fallo("Selecciona al menos un envío.", ErrorType.Validation);
        if (request.Latitud is < -90m or > 90m || request.Longitud is < -180m or > 180m)
            return Fallo("La ubicación enviada no es válida.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId)
            return Fallo("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var chofer = await db.ChoferesInternos.AsNoTracking().FirstOrDefaultAsync(x => x.UsuarioId == usuarioId && x.Activo, ct);
        if (chofer is null) return Fallo("Tu usuario no está vinculado a un chofer activo.", ErrorType.Forbidden);

        var envios = await db.Envios.Include(x => x.EstadoEnvio).Where(x => ids.Contains(x.EnvioId)).ToListAsync(ct);
        var asignaciones = await db.AsignacionesChofer
            .Where(x => ids.Contains(x.EnvioId) && x.Activa && x.ChoferInternoId == chofer.ChoferInternoId
                && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada)
            .ToDictionaryAsync(x => x.EnvioId, ct);

        // Todo o nada: se revisan todos antes de tocar ninguno, y el mensaje dice cuál falló.
        foreach (var id in ids)
        {
            var envio = envios.FirstOrDefault(x => x.EnvioId == id);
            var motivo = envio is null || !asignaciones.ContainsKey(id) ? "no está a tu cargo"
                : envio.Direccion != DireccionEnvioEnum.HaciaTecnologia ? "va hacia una filial, no hacia la sede"
                : envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EnTransito ? "ya no está en tránsito"
                : null;
            if (motivo is not null)
                {
                // De lo que no es suyo no se dice ni el número: solo el identificador que mandó.
                var nombre = asignaciones.ContainsKey(id) ? envio!.NumeroEnvio : $"#{id}";
                return Fallo($"El envío {nombre} no puede entregarse en Transportación: {motivo}.", ErrorType.Conflict);
            }
        }

        // Que el chofer diga que lo dejó no basta: cuenta cuando Transportación lo confirma con su
        // propia sesión, leyendo este token (QR) o escribiendo este código. Uno por lote.
        var fecha = Ahora();
        var token = Guid.NewGuid();
        var codigo = await CodigoEntregaSede.NuevoUnicoAsync(db, ct);
        // Nace con su vencimiento: un cambio posterior del parámetro no mueve el de este código.
        var vence = VigenciaCodigo.VenceEn(fecha, await MinutosCodigoSedeAsync(ct));
        var ubicacion = ConUbicacion(dispositivo, request.Latitud, request.Longitud);
        foreach (var envio in envios)
        {
            var llegada = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.PendienteRecepcionTransportacion, usuarioId, fecha,
                $"El chofer {chofer.NombreCompleto} lo entregó en Transportación; falta que Transportación lo confirme.", ct);
            if (llegada.IsFailure) return Fallo(llegada.Error!, llegada.ErrorType);

            // El tramo sigue abierto: el chofer responde hasta que Transportación confirme. El aviso
            // a Trámite y Archivo sale recién con esa confirmación.
            var asignacion = asignaciones[envio.EnvioId];
            asignacion.FechaEntregaDestino = fecha;
            asignacion.TokenEntregaSede = token;
            asignacion.CodigoEntregaSede = codigo;
            asignacion.FechaCodigoEntregaSede = fecha;
            asignacion.VenceCodigoEntregaSede = vence;
            registro.Registrar(envio.EnvioId, TiposEventoCustodia.EntregaEnDestino, usuarioId, fecha,
                asignacion.AsignacionChoferId, chofer.ChoferInternoId, ubicacion, "Entregado en Transportación (sede), por confirmar.");
            // Transportación se entera al momento (campana y toast), no cuando vence la alerta.
            db.Notificaciones.Add(AvisosDeCustodia.PorRecibirEnSede(envio, chofer.NombreCompleto, fecha));
        }

        var guardado = await GuardarAsync(ct);
        if (guardado.IsFailure) return Fallo(guardado.Error!, guardado.ErrorType);
        return Result<EntregaSedeResponse>.Success(new EntregaSedeResponse(
            envios.Count, [.. envios.Select(x => x.NumeroEnvio)], token, codigo, vence));
    }

    public async Task<Result<EntregaSedeResponse>> RenovarEntregaSedeAsync(Guid token, bool liberar, CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId)
            return Result<EntregaSedeResponse>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        // Solo lo que sigue esperando a quien recibe (Transportación en la sede, o la filial): lo que
        // ya confirmó no tiene nada que renovar.
        var lote = await db.AsignacionesChofer
            .Include(x => x.ChoferInterno)
            .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .Where(x => x.TokenEntregaSede == token && x.Activa
                && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada
                && (x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionTransportacion
                    || x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionFilial))
            .OrderBy(x => x.Envio.NumeroEnvio)
            .ToListAsync(ct);
        // De lo que no es suyo no se dice nada: igual que si no existiera.
        if (lote.Count == 0 || lote.Any(x => x.ChoferInterno.UsuarioId != usuarioId))
            return Result<EntregaSedeResponse>.Failure("La entrega no existe o no está a tu cargo.", ErrorType.NotFound);

        // Un lote es de un solo tramo: su estado dice cuánto vale el código.
        var estado = lote[0].Envio.EstadoEnvio.Codigo;
        var minutos = await MinutosCodigoAsync(ParametroDelCodigo(estado), ct);
        var ahora = Ahora();

        // Tomado por quien recibe: solo se suelta pidiéndolo (el botón "Generar otro código", tras
        // confirmar). Un "Mostrar código" que llegue justo después del escaneo no la suelta. Una
        // toma de un código ya vencido terminó sola: se renueva como cualquier lote vencido.
        var toma = lote.FirstOrDefault(x => RecepcionSedeService.TomaVigente(x, minutos, ahora));
        if (toma is not null && !liberar)
            return Result<EntregaSedeResponse>.Failure(EscaneoQr.YaLoEstaRecibiendo(NombreToma(toma, estado)), ErrorType.Conflict);
        // El vencimiento guardado de cada una (las de antes de guardarlo, con el valor vigente); el
        // más próximo del lote, por si alguna quedara distinta.
        var vence = lote.Min(x => VigenciaCodigo.Vence(x.VenceCodigoEntregaSede, x.FechaCodigoEntregaSede, minutos))
            ?? VigenciaCodigo.VenceEn(ahora, minutos);
        EntregaSedeResponse Respuesta(Guid t, string c, DateTime hasta) =>
            new(lote.Count, [.. lote.Select(x => x.Envio.NumeroEnvio)], t, c, hasta);

        // Si todavía sirve, se devuelve el mismo: así dos toques no invalidan el QR que ya se mostró.
        // Con toma, siempre uno nuevo: el que vio quien lo tomó deja de servirle.
        if (toma is null && VigenciaCodigo.Vigente(vence, ahora))
            return Result<EntregaSedeResponse>.Success(Respuesta(token, lote[0].CodigoEntregaSede!, vence));

        // Solo vuelve a empezar la vigencia del código. FechaEntregaDestino no se toca: dice cuándo
        // lo dejó de verdad, y de ella cuelgan su historial y la alerta de "sin confirmar".
        var nuevoToken = Guid.NewGuid();
        var nuevoCodigo = await CodigoEntregaSede.NuevoUnicoAsync(db, ct);
        // El nuevo vale lo que diga el parámetro hoy.
        var nuevoVence = VigenciaCodigo.VenceEn(ahora, minutos);
        // El nombre antes de borrar la toma (es una de las filas del lote).
        var liberado = toma is null ? null
            : $"{lote[0].ChoferInterno.NombreCompleto} generó otro código; {NombreToma(toma, estado)} ya no puede confirmar.";
        foreach (var asignacion in lote)
        {
            asignacion.TokenEntregaSede = nuevoToken;
            asignacion.CodigoEntregaSede = nuevoCodigo;
            asignacion.FechaCodigoEntregaSede = ahora;
            asignacion.VenceCodigoEntregaSede = nuevoVence;
            // También la toma vencida que hubiera quedado: con el código nuevo volvería a contar.
            RecepcionSedeService.BorrarToma(asignacion);
            if (toma is null) continue;
            registro.Registrar(asignacion.EnvioId, TiposEventoCustodia.EscaneoLiberado, usuarioId, ahora,
                asignacion.AsignacionChoferId, asignacion.ChoferInternoId, null, liberado);
        }
        var guardado = await GuardarAsync(ct);
        if (guardado.IsFailure) return Result<EntregaSedeResponse>.Failure(guardado.Error!, guardado.ErrorType);
        return Result<EntregaSedeResponse>.Success(Respuesta(nuevoToken, nuevoCodigo, nuevoVence));
    }

    public async Task<Result<EstadoEntregaQrResponse>> EstadoEntregaSedeAsync(IReadOnlyList<int> envioIds, Guid? token = null, CancellationToken ct = default)
    {
        static Result<EstadoEntregaQrResponse> Fallo(string error, ErrorType tipo) => Result<EstadoEntregaQrResponse>.Failure(error, tipo);
        if (usuario.UserId is not Guid usuarioId) return Fallo("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var ids = (envioIds ?? []).Distinct().ToList();
        if (ids.Count == 0) return Fallo("Indica al menos un envío.", ErrorType.Validation);

        // La última asignación de cada envío dice de quién es: el token se borra al confirmar, así
        // que se pregunta por los envíos. De lo que no es suyo no se dice nada.
        var ultimas = (await db.AsignacionesChofer.AsNoTracking()
                .Where(x => ids.Contains(x.EnvioId))
                .Select(x => new
                {
                    x.AsignacionChoferId,
                    x.EnvioId,
                    UsuarioChofer = x.ChoferInterno.UsuarioId,
                    Estado = x.Envio.EstadoEnvio.Codigo,
                    x.TokenEntregaSede,
                    x.EscaneoSedePorUsuarioId,
                    x.NombreEscaneoSede,
                    x.FechaEscaneoSede,
                    x.FechaCodigoEntregaSede,
                    x.VenceCodigoEntregaSede
                })
                .ToListAsync(ct))
            .GroupBy(x => x.EnvioId)
            .Select(g => g.MaxBy(x => x.AsignacionChoferId)!)
            .ToList();
        if (ultimas.Count != ids.Count || ultimas.Any(x => x.UsuarioChofer != usuarioId))
            return Fallo("La entrega no existe o no está a tu cargo.", ErrorType.NotFound);

        var pendientes = ultimas.Where(x => PorConfirmarEnDestino(x.Estado)).ToList();
        if (pendientes.Count == 0)
        {
            // Quién confirmó: el último RECEPCION_TRANSPORTACION (sede) o RECEPCION_FILIAL de esos envíos.
            var confirmo = await db.EventosCustodia.AsNoTracking()
                .Where(x => ids.Contains(x.EnvioId)
                    && (x.Tipo == TiposEventoCustodia.RecepcionTransportacion || x.Tipo == TiposEventoCustodia.RecepcionFilial))
                .OrderByDescending(x => x.Fecha)
                .Select(x => new { x.Tipo, x.UsuarioId, x.Observaciones, x.Fecha })
                .FirstOrDefaultAsync(ct);
            return Result<EstadoEntregaQrResponse>.Success(confirmo is null
                ? new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Confirmado, null, null, null, null)
                : new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Confirmado, null, null,
                    confirmo.Tipo == TiposEventoCustodia.RecepcionFilial
                        ? await RecepcionFilialService.QuienConfirmoAsync(db, confirmo.UsuarioId, confirmo.Observaciones, ct)
                        : await RecepcionSedeService.QuienConfirmoAsync(db, confirmo.UsuarioId, confirmo.Observaciones, ct),
                    confirmo.Fecha));
        }

        // La pantalla preguntó con el token de su código y el lote ya tiene otro: el chofer generó
        // otro desde otro lugar. El que muestra ya no sirve; tiene que pedir el vigente.
        var reemplazado = token is Guid mostrado && pendientes.Any(x => x.TokenEntregaSede != mostrado);

        // La toma termina con la vigencia del código: vencido, se ve Vencido aunque alguien lo tomara.
        var minutos = await MinutosCodigoAsync(ParametroDelCodigo(pendientes[0].Estado), ct);
        var vence = pendientes.Min(x => VigenciaCodigo.Vence(x.VenceCodigoEntregaSede, x.FechaCodigoEntregaSede, minutos));
        if (!VigenciaCodigo.Vigente(vence, Ahora()))
            return Result<EstadoEntregaQrResponse>.Success(
                new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Vencido, null, null, null, null, reemplazado));

        var toma = pendientes.FirstOrDefault(x => x.EscaneoSedePorUsuarioId is not null);
        return Result<EstadoEntregaQrResponse>.Success(toma is null
            ? new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Esperando, null, null, null, null, reemplazado)
            : new EstadoEntregaQrResponse(EstadoEntregaQrEnum.Escaneado, toma.NombreEscaneoSede, toma.FechaEscaneoSede, null, null, reemplazado));
    }

    public async Task<Result<EntregaSedeResponse>> EntregarEnFilialAsync(
        EntregaLoteRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        static Result<EntregaSedeResponse> Fallo(string error, ErrorType tipo) => Result<EntregaSedeResponse>.Failure(error, tipo);
        var ids = (request.EnvioIds ?? []).Distinct().ToList();
        if (ids.Count == 0) return Fallo("Selecciona al menos un envío.", ErrorType.Validation);
        if (request.Latitud is < -90m or > 90m || request.Longitud is < -180m or > 180m)
            return Fallo("La ubicación enviada no es válida.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId)
            return Fallo("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var chofer = await db.ChoferesInternos.AsNoTracking().FirstOrDefaultAsync(x => x.UsuarioId == usuarioId && x.Activo, ct);
        if (chofer is null) return Fallo("Tu usuario no está vinculado a un chofer activo.", ErrorType.Forbidden);

        var envios = await db.Envios
            .Include(x => x.EstadoEnvio)
            .Include(x => x.UbicacionDestino)
            .Where(x => ids.Contains(x.EnvioId))
            .ToListAsync(ct);
        var asignaciones = await db.AsignacionesChofer
            .Where(x => ids.Contains(x.EnvioId) && x.Activa && x.ChoferInternoId == chofer.ChoferInternoId
                && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada)
            .ToDictionaryAsync(x => x.EnvioId, ct);

        // Todo o nada: se revisan todos antes de tocar ninguno, y el mensaje dice cuál falló. Lo que
        // ya marcó antes de esta versión (por confirmar, sin código) entra para generarle el código:
        // es su "Mostrar código".
        Envio? primero = null;
        foreach (var id in ids)
        {
            var envio = envios.FirstOrDefault(x => x.EnvioId == id);
            asignaciones.TryGetValue(id, out var asignacion);
            var estado = envio?.EstadoEnvio.Codigo;
            var motivo = envio is null || asignacion is null ? "no está a tu cargo"
                : envio.Direccion != DireccionEnvioEnum.HaciaFilial ? "va hacia la sede, no hacia una filial"
                : estado == EstadoEnvioCodigos.PendienteRecepcionFilial && asignacion.TokenEntregaSede is not null
                    ? "ya lo entregaste; muestra su código desde «Mis envíos»"
                : estado is not (EstadoEnvioCodigos.EnTransito or EstadoEnvioCodigos.PendienteRecepcionFilial) ? "ya no está en tránsito"
                : null;
            // De lo que no es suyo no se dice ni el número: solo el identificador que mandó.
            var nombre = asignacion is null || envio is null ? $"#{id}" : envio.NumeroEnvio;
            if (motivo is not null)
                return Fallo($"El envío {nombre} no puede entregarse en la filial: {motivo}.", ErrorType.Conflict);
            // Un QR por filial: lo que va a otra se entrega allá, con su propio código.
            primero ??= envio;
            if (envio!.UbicacionDestinoId != primero.UbicacionDestinoId)
                return Fallo($"El envío {nombre} va a {envio.UbicacionDestino.Nombre}, no a {primero.UbicacionDestino.Nombre}: " +
                    "entrega en cada filial solo lo suyo.", ErrorType.Validation);
        }

        // Que el chofer diga que lo dejó no basta: cuenta cuando la filial lo confirma con su propia
        // sesión, leyendo este token (QR) o escribiendo este código. Uno por lote, como en la sede, y
        // en las mismas columnas (una asignación es de un solo tramo).
        var fecha = Ahora();
        var token = Guid.NewGuid();
        var codigo = await CodigoEntregaSede.NuevoUnicoAsync(db, ct);
        var vence = VigenciaCodigo.VenceEn(fecha, await MinutosCodigoAsync(ParametrosSistemaCodigos.MinVencimientoCodigoFilial, ct));
        var ubicacion = ConUbicacion(dispositivo, request.Latitud, request.Longitud);
        var filial = primero!.UbicacionDestino.Nombre;
        foreach (var envio in envios)
        {
            var asignacion = asignaciones[envio.EnvioId];
            asignacion.TokenEntregaSede = token;
            asignacion.CodigoEntregaSede = codigo;
            asignacion.FechaCodigoEntregaSede = fecha;
            asignacion.VenceCodigoEntregaSede = vence;
            RecepcionSedeService.BorrarToma(asignacion);
            // Ya estaba marcado (de antes de esta versión): solo recibe su código.
            if (envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionFilial) continue;

            var entregado = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.PendienteRecepcionFilial, usuarioId, fecha,
                $"El chofer {chofer.NombreCompleto} lo entregó en {filial}; falta que la filial lo confirme.", ct);
            if (entregado.IsFailure) return Fallo(entregado.Error!, entregado.ErrorType);

            // El tramo sigue abierto: el chofer responde hasta que la filial confirme.
            asignacion.FechaEntregaDestino = fecha;
            registro.Registrar(envio.EnvioId, TiposEventoCustodia.EntregaEnDestino, usuarioId, fecha,
                asignacion.AsignacionChoferId, chofer.ChoferInternoId, ubicacion, $"Entregado en {filial}, por confirmar.");
            // La filial se entera al momento (campana y toast), como Transportación en la sede.
            db.Notificaciones.Add(AvisosDeCustodia.PorRecibirEnFilial(envio, chofer.NombreCompleto, filial, fecha));
        }

        var guardado = await GuardarAsync(ct);
        if (guardado.IsFailure) return Fallo(guardado.Error!, guardado.ErrorType);
        return Result<EntregaSedeResponse>.Success(new EntregaSedeResponse(
            envios.Count, [.. envios.OrderBy(x => x.NumeroEnvio).Select(x => x.NumeroEnvio)], token, codigo, vence));
    }

    public async Task<Result> RechazarEntregaAsync(
        Guid token, RechazarEntregaRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var validacion = await validarRechazo.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Result.Failure(validacion.ToErrorMessage(), ErrorType.Validation);

        var (asignacion, error) = await BuscarPropiaAsync(token, dispositivo, ct);
        if (asignacion is null) return error!;
        var pendiente = VerificarPendiente(asignacion);
        if (pendiente.IsFailure) return pendiente;

        var faltantes = await db.EnvioEquipos.AsNoTracking()
            .Where(x => x.EnvioId == asignacion.EnvioId && request.EnvioEquipoIdsFaltantes.Contains(x.EnvioEquipoId))
            .Select(x => x.Equipo.CodigoActivo ?? x.Equipo.NumeroSerie ?? "#" + x.EnvioEquipoId)
            .ToListAsync(ct);
        if (faltantes.Count != request.EnvioEquipoIdsFaltantes.Distinct().Count())
            return Result.Failure("Uno de los equipos indicados no pertenece al envío.", ErrorType.Validation);

        var motivo = request.Motivo.Trim();
        var detalle = faltantes.Count == 0 ? motivo : $"{motivo} Faltan: {string.Join(", ", faltantes)}.";
        var ubicacion = ConUbicacion(dispositivo, request.Latitud, request.Longitud);

        if (asignacion.EntregadoPorChoferInternoId is int anteriorId)
            return await RechazarCambioEnRutaAsync(asignacion.AsignacionChoferId, anteriorId, motivo, detalle, ubicacion, ct);

        var aplicado = await AplicarRechazoAsync(asignacion, motivo, detalle, ubicacion, ct);
        return aplicado.IsFailure ? aplicado : await GuardarAsync(ct);
    }

    public async Task<Result<IReadOnlyList<EquipoParaVerificar>>> ListarEquiposDeMiEnvioAsync(int envioId, CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId)
            return Result<IReadOnlyList<EquipoParaVerificar>>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        var suyo = await db.AsignacionesChofer.AsNoTracking().AnyAsync(x => x.EnvioId == envioId && x.Activa
            && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada && x.ChoferInterno.UsuarioId == usuarioId, ct);
        if (!suyo)
            return Result<IReadOnlyList<EquipoParaVerificar>>.Failure("El envío no existe o no está a tu cargo.", ErrorType.NotFound);
        var equipos = await PorVerificar(envioId).AsNoTracking()
            .OrderBy(x => x.EnvioEquipoId)
            .Select(x => new EquipoParaVerificar(x.EnvioEquipoId, x.Equipo.CodigoActivo, x.Equipo.NumeroSerie,
                x.Equipo.TipoEquipo.Nombre, x.Equipo.Marca, x.Equipo.Modelo))
            .ToListAsync(ct);
        return Result<IReadOnlyList<EquipoParaVerificar>>.Success(equipos);
    }

    public async Task<Result> ReportarIncidenciaAsync(
        int envioId, ReportarIncidenciaRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId)
            return Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);
        if (request.Latitud is < -90m or > 90m || request.Longitud is < -180m or > 180m)
            return Result.Failure("La ubicación no es válida.", ErrorType.Validation);

        // Solo lo que el chofer tiene a su cargo; lo ajeno responde como si no existiera.
        var activa = await db.AsignacionesChofer
            .Include(x => x.ChoferInterno)
            .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.EnvioId == envioId && x.Activa
                && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada
                && x.ChoferInterno.UsuarioId == usuarioId && x.ChoferInterno.Activo, ct);
        if (activa is null) return Result.Failure("El envío no existe o no está a tu cargo.", ErrorType.NotFound);

        var reportado = await IncidenciaEnRuta.ReportarAsync(db, maquina, registro, activa.Envio, activa, request,
            usuarioId, Ahora(), ConUbicacion(dispositivo, request.Latitud, request.Longitud),
            $"el chofer {activa.ChoferInterno.NombreCompleto}", ct);
        return reportado.IsFailure ? reportado : await GuardarAsync(ct);
    }

    /// <summary>
    /// El envío vuelve al estado desde el que se entregó y la entrega queda rechazada. No guarda.
    /// </summary>
    private async Task<Result> AplicarRechazoAsync(
        AsignacionChofer asignacion, string motivo, string detalle, DatosDispositivo ubicacion, CancellationToken ct)
    {
        var usuarioId = usuario.UserId!.Value;
        var fecha = Ahora();
        var origen = await db.EstadosEnvio.AsNoTracking().SingleAsync(x => x.EstadoEnvioId == asignacion.EstadoOrigenId, ct);
        var vuelta = await maquina.AplicarAsync(asignacion.Envio, origen.Codigo, usuarioId, fecha,
            $"El chofer {asignacion.ChoferInterno.NombreCompleto} no recibió el envío: {motivo}", ct);
        if (vuelta.IsFailure) return vuelta;

        asignacion.Resultado = ResultadoAsignacionChoferEnum.Rechazada;
        asignacion.Activa = false;
        asignacion.FechaFin = fecha;
        asignacion.Motivo = motivo;
        // La entrega no ocurrió: el transporte vuelve a no tener fecha de entrega.
        var interno = await db.TransportesInternos.SingleAsync(x => x.TransporteId == asignacion.TransporteId, ct);
        if (!interno.EntregaConfirmada) interno.FechaEntregaTransportacion = null;
        registro.Registrar(asignacion.EnvioId, TiposEventoCustodia.Rechazo, usuarioId, fecha,
            asignacion.AsignacionChoferId, asignacion.ChoferInternoId, ubicacion, detalle);
        return Result.Success();
    }

    /// <summary>
    /// El chofer nuevo no recibió el envío en un cambio de chofer en ruta: lo sigue teniendo el
    /// anterior, así que su asignación vuelve a estar activa.
    /// </summary>
    /// <remarks>
    /// Dos guardados en una transacción: la entrega del nuevo tiene que quedar inactiva en la base
    /// antes de reactivar la del anterior (índice único de asignación activa). Todo se hace dentro
    /// del bloque que la estrategia de reintentos puede repetir, y cada intento parte de cero
    /// leyendo la base: así un reintento no encuentra cambios "ya guardados" que en realidad se
    /// deshicieron, ni da por hecho un rechazo que no quedó.
    /// </remarks>
    private async Task<Result> RechazarCambioEnRutaAsync(
        int asignacionId, int choferAnteriorId, string motivo, string detalle, DatosDispositivo ubicacion, CancellationToken ct)
    {
        try
        {
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                db.ChangeTracker.Clear();
                var asignacion = await db.AsignacionesChofer
                    .Include(x => x.ChoferInterno)
                    .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
                    .SingleAsync(x => x.AsignacionChoferId == asignacionId, ct);
                var pendiente = VerificarPendiente(asignacion);
                if (pendiente.IsFailure) throw new OperacionRevertida(pendiente);
                var aplicado = await AplicarRechazoAsync(asignacion, motivo, detalle, ubicacion, ct);
                if (aplicado.IsFailure) throw new OperacionRevertida(aplicado);
                await db.SaveChangesAsync(ct);

                await EntregasAChofer.ReactivarAnteriorAsync(db, asignacion.EnvioId, choferAnteriorId, ct);
                // Transportación tiene que volver a decidir: sin aviso, solo se enteraba mirando.
                var anterior = await db.ChoferesInternos.AsNoTracking().Where(x => x.ChoferInternoId == choferAnteriorId)
                    .Select(x => x.NombreCompleto).SingleAsync(ct);
                db.Notificaciones.Add(AvisosDeCustodia.CambioRechazado(asignacion.EnvioId, asignacion.Envio.NumeroEnvio,
                    asignacion.ChoferInterno.NombreCompleto, anterior, motivo, Ahora()));
                await db.SaveChangesAsync(ct);
            }, ct);
            return Result.Success();
        }
        catch (OperacionRevertida revertida)
        {
            db.ChangeTracker.Clear();
            return revertida.Resultado;
        }
        // Solo un choque real (otra operación cambió la entrega, o el índice de asignación activa)
        // significa "ya fue procesada". Cualquier otro error de la base no puede decirle al chofer
        // que su rechazo quedó, porque no quedó.
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException
            || (ex.InnerException as Microsoft.Data.SqlClient.SqlException)?.Number is 2601 or 2627)
        {
            db.ChangeTracker.Clear();
            return Result.Failure(YaProcesada, ErrorType.Conflict);
        }
    }

    /// <summary>
    /// La asignación del token, solo si es de este usuario. A cualquier otro se le responde igual
    /// que si el token no existiera —no se confirma que la entrega exista— y el intento queda
    /// registrado aunque la operación falle.
    /// </summary>
    private async Task<(AsignacionChofer? Asignacion, Result? Error)> BuscarPropiaAsync(
        Guid token, DatosDispositivo dispositivo, CancellationToken ct)
    {
        if (usuario.UserId is not Guid usuarioId)
            return (null, Result.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized));

        var asignacion = await db.AsignacionesChofer
            .Include(x => x.ChoferInterno)
            .Include(x => x.Envio).ThenInclude(x => x.EstadoEnvio)
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionOrigen)
            .Include(x => x.Envio).ThenInclude(x => x.UbicacionDestino)
            .FirstOrDefaultAsync(x => x.TokenQr == token, ct);
        if (asignacion is null) return (null, Result.Failure(NoEsTuya, ErrorType.NotFound));

        if (asignacion.ChoferInterno.UsuarioId != usuarioId)
        {
            registro.Registrar(asignacion.EnvioId, TiposEventoCustodia.EscaneoNoAutorizado, usuarioId, Ahora(),
                asignacion.AsignacionChoferId, null, dispositivo,
                $"Intentó abrir la entrega asignada a {asignacion.ChoferInterno.NombreCompleto}.");
            await unitOfWork.SaveChangesAsync(ct);
            return (null, Result.Failure(NoEsTuya, ErrorType.NotFound));
        }
        return (asignacion, null);
    }

    private static Result VerificarPendiente(AsignacionChofer asignacion)
    {
        if (asignacion.Resultado == ResultadoAsignacionChoferEnum.Reemplazada)
            return Result.Failure(Reasignada, ErrorType.Conflict);
        if (!asignacion.ChoferInterno.Activo)
            return Result.Failure("Tu chofer está desactivado en el sistema. Habla con Transportación.", ErrorType.Conflict);
        if (!asignacion.Activa || asignacion.Resultado != ResultadoAsignacionChoferEnum.Pendiente
            || asignacion.Envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.EntregadoAChofer)
            return Result.Failure(YaProcesada, ErrorType.Conflict);
        return Result.Success();
    }

    /// <summary>
    /// Deja al usuario como chofer en UsuariosReferencia la primera vez que entra, para que el
    /// administrador de la flota lo encuentre en la lista y lo vincule.
    /// </summary>
    private async Task RegistrarUsuarioChoferAsync(Guid usuarioId, CancellationToken ct)
    {
        var existente = await db.UsuariosReferencia.FirstOrDefaultAsync(x => x.UsuarioExternoId == usuarioId, ct);
        var nombre = Recortar(usuario.Name ?? usuario.Email ?? "Chofer sin nombre", 150);
        if (existente is null)
        {
            db.UsuariosReferencia.Add(new UsuarioReferencia
            {
                UsuarioExternoId = usuarioId,
                NombreCompleto = nombre,
                Correo = usuario.Email is null ? null : Recortar(usuario.Email, 254),
                EsChofer = true,
                Activo = true,
                FechaUltimaSincronizacion = Ahora(),
                Origen = "AUTHMANAGER"
            });
        }
        else if (!existente.EsChofer)
        {
            existente.EsChofer = true;
            existente.FechaUltimaSincronizacion = Ahora();
        }
        else return;
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Dos pantallas del mismo chofer entrando a la vez: la otra ya lo registró.
            db.ChangeTracker.Clear();
        }
    }

    private async Task<Result> GuardarAsync(CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            // No se sabe si otro la procesó o si solo la tocó la revisión automática (una alerta):
            // decir "ya procesada" podría hacerle creer al chofer que confirmó cuando no.
            return Result.Failure("La entrega cambió mientras guardabas. Actualiza para ver cómo quedó e intenta de nuevo.", ErrorType.Conflict);
        }
    }

    private static DatosDispositivo ConUbicacion(DatosDispositivo d, decimal? latitud, decimal? longitud) =>
        d with { Latitud = latitud ?? d.Latitud, Longitud = longitud ?? d.Longitud };

    private DateTime Ahora() => reloj.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Cuánto sirven el QR y el código de la entrega en la sede (MIN_VENCIMIENTO_CODIGO_SEDE): la
    /// regla vive en <see cref="VigenciaCodigo"/>.
    /// </summary>
    private Task<int> MinutosCodigoSedeAsync(CancellationToken ct) =>
        MinutosCodigoAsync(ParametrosSistemaCodigos.MinVencimientoCodigoSede, ct);

    private Task<int> MinutosCodigoAsync(string parametro, CancellationToken ct) => VigenciaCodigo.MinutosAsync(db, parametro, ct);

    /// <summary>
    /// Lo que el chofer dejó en destino y espera que alguien lo confirme con su QR: en la sede
    /// (Transportación) o en una filial. Las dos guardan el código en las mismas columnas.
    /// </summary>
    private static bool PorConfirmarEnDestino(string estado) =>
        estado is EstadoEnvioCodigos.PendienteRecepcionTransportacion or EstadoEnvioCodigos.PendienteRecepcionFilial;

    /// <summary>
    /// Cuánto vale el código de ese tramo: MIN_VENCIMIENTO_CODIGO_FILIAL en una filial,
    /// MIN_VENCIMIENTO_CODIGO_SEDE en la sede.
    /// </summary>
    private static string ParametroDelCodigo(string estado) => estado == EstadoEnvioCodigos.PendienteRecepcionFilial
        ? ParametrosSistemaCodigos.MinVencimientoCodigoFilial
        : ParametrosSistemaCodigos.MinVencimientoCodigoSede;

    /// <summary>Quién tomó el lote, o el genérico de ese tramo si no quedó el nombre.</summary>
    private static string NombreToma(AsignacionChofer fila, string estado) =>
        !string.IsNullOrWhiteSpace(fila.NombreEscaneoSede) ? fila.NombreEscaneoSede
        : estado == EstadoEnvioCodigos.PendienteRecepcionFilial ? "otra persona de la filial"
        : RecepcionSedeService.NombreToma(fila);

    /// <summary>
    /// Los equipos del envío que el chofer tiene que verificar: los que ya quedaron reportados como
    /// faltantes no se le piden otra vez (no los tiene nadie; están a nombre de quien los perdió).
    /// </summary>
    private IQueryable<EnvioEquipo> PorVerificar(int envioId) => db.EnvioEquipos.Where(x => x.EnvioId == envioId
        && !db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante));

    private static string Recortar(string valor, int largo) => valor.Length <= largo ? valor : valor[..largo];
}
