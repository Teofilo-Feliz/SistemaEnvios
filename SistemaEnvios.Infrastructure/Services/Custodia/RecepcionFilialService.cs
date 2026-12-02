using FluentValidation;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Custodia;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;

namespace SistemaEnvios.Infrastructure.Services.Custodia;

/// <summary>
/// La filial de destino confirma lo que el chofer dice haberle dejado, como Transportación en la sede
/// (<see cref="RecepcionSedeService"/>): lo abre leyendo el QR del teléfono del chofer o escribiendo su
/// código corto y lo verifica equipo por equipo. Sin QR ni código, solo con motivo. Mientras no
/// confirme, el envío sigue en PENDIENTE_RECEPCION_FILIAL y el chofer responde por él.
/// </summary>
/// <remarks>
/// El token, el código, su vencimiento y la toma se guardan en las mismas columnas de
/// AsignacionesChofer que usa la sede (<c>TokenEntregaSede</c>, <c>CodigoEntregaSede</c>…): una
/// asignación es de un solo tramo (hacia la sede o hacia una filial) y el estado del envío dice cuál.
/// Los códigos comparten así su índice: dos lotes vivos nunca tienen el mismo.
/// </remarks>
public sealed class RecepcionFilialService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    RegistroCustodia registro,
    TimeProvider reloj,
    ICasoEquipoService casos,
    IValidator<RecibirEnFilialRequest> validarRecepcion,
    IOptions<RecepcionSedeOpciones> opciones,
    ILogger<RecepcionFilialService> log) : IRecepcionFilialService
{
    private const string SinUsuario = "No fue posible identificar al usuario autenticado.";
    private const string SoloFilial = "Solo la filial de destino puede recibir lo que entrega el chofer.";
    private const string SinLoteConToken = "No hay una entrega pendiente con ese QR.";
    private const string SinLoteConCodigo = "No hay una entrega pendiente con ese código.";
    private const string CodigoAmbiguo = "Ese código coincide con más de una entrega: escanea el QR del chofer.";
    private const string EntregaPropia = "No puedes confirmar una entrega tuya.";
    private const string QrVencido = "El código venció: pídele al chofer que genere otro, o recíbelo sin código indicando el motivo.";
    private const string FaltanEquipos = "faltan equipos por verificar";
    private const string EquiposNoCoinciden = "los equipos indicados no son los del envío";
    private const string NoLlegoFaltante = "No llegó: se reportó como faltante en el camino.";
    private const string CambioAlGuardar = "Los envíos cambiaron mientras guardabas. Actualiza para ver cómo quedaron e intenta de nuevo.";
    private const string SinLoteDelEnvio = "No hay una entrega pendiente en la filial para ese envío.";
    private const string NoTomada = "Esta entrega no está tomada.";
    private const string OtraPersona = "otra persona de la filial";
    internal const string PrefijoObservacion = "Recibido en la filial por ";
    private const int LargoNombre = 200;

    /// <summary>
    /// Lo que dice la recepción de siempre (RecepcionService) de un envío que el chofer trae a la
    /// filial: se recibe aquí, con su QR, su código o un motivo.
    /// </summary>
    internal const string RecibirloDelChofer = "Este envío lo trae un chofer: recíbelo en «Recibir envíos», con su QR, su código o indicando el motivo.";

    public async Task<Result<PendientesFilialResponse>> ObtenerPendientesAsync(CancellationToken ct = default)
    {
        var perfil = await VerificarPerfilAsync(ct);
        if (perfil.IsFailure) return Result<PendientesFilialResponse>.Failure(perfil.Error!, perfil.ErrorType);

        // Sin token ni código: la bandeja no da el código de ningún chofer (lo muestra él).
        var porConfirmar = await LotesAsync(DeMiFilial(PorConfirmar(), perfil.Value), conCodigo: false, ct);

        // Lo que viene en camino: si llegó y el chofer no marcó la entrega, se recibe sin código con
        // motivo. También lo que no trae chofer interno (sin asignación): la filial lo tiene delante.
        var enCamino = db.Envios.AsNoTracking()
            .Where(x => x.Direccion == DireccionEnvioEnum.HaciaFilial && x.EstadoEnvio.Codigo == EstadoEnvioCodigos.EnTransito);
        if (perfil.Value != PerfilAlcance.Global)
            enCamino = enCamino.Where(x => x.UbicacionDestino.FilialExternaId == usuario.AffiliateId);
        var enRuta = await enCamino
            .OrderBy(x => x.NumeroEnvio)
            .Select(x => new
            {
                x.EnvioId,
                x.NumeroEnvio,
                Chofer = x.AsignacionesChofer
                    .Where(a => a.Activa && a.Resultado == ResultadoAsignacionChoferEnum.Confirmada)
                    .Select(a => a.ChoferInterno.NombreCompleto)
                    .FirstOrDefault()
            })
            .ToListAsync(ct);
        var ids = enRuta.Select(x => x.EnvioId).ToList();
        var equipos = await EquiposAsync(ids, ct);
        var faltantes = await FaltantesPreviosAsync(ids, ct);
        var enTransito = enRuta
            .Select(x => new EnvioFilialResponse(x.EnvioId, x.NumeroEnvio, x.Chofer, null, [.. equipos[x.EnvioId]],
                faltantes[x.EnvioId].Count()))
            .ToList();

        return Result<PendientesFilialResponse>.Success(new PendientesFilialResponse(porConfirmar, enTransito));
    }

    public async Task<Result<LoteFilialResponse>> ObtenerLotePorTokenAsync(
        Guid token, DatosDispositivo dispositivo, CancellationToken ct = default) =>
        await AbrirLoteAsync(PorConfirmar().Where(x => x.TokenEntregaSede == token), SinLoteConToken, dispositivo, ct);

    public async Task<Result<LoteFilialResponse>> ObtenerLotePorCodigoAsync(
        string codigo, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var normalizado = Normalizar(codigo);
        if (normalizado.Length == 0)
        {
            var perfil = await VerificarPerfilAsync(ct);
            return Result<LoteFilialResponse>.Failure(perfil.IsFailure ? perfil.Error! : SinLoteConCodigo,
                perfil.IsFailure ? perfil.ErrorType : ErrorType.NotFound);
        }
        return await AbrirLoteAsync(PorConfirmar().Where(x => x.CodigoEntregaSede == normalizado), SinLoteConCodigo, dispositivo, ct);
    }

    public async Task<Result> RegistrarIntentoNoAutorizadoAsync(
        Guid? token, string? codigo, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var normalizado = Normalizar(codigo);
        if (token is Guid t)
            await RegistrarNoAutorizadoAsync(PorConfirmar().Where(x => x.TokenEntregaSede == t), SinPermiso, dispositivo, ct);
        else if (normalizado.Length > 0)
            await RegistrarNoAutorizadoAsync(PorConfirmar().Where(x => x.CodigoEntregaSede == normalizado), SinPermiso, dispositivo, ct);
        // El mismo mensaje de siempre: no dice si el lote existe.
        return Result.Failure(SoloFilial, ErrorType.Forbidden);
    }

    public async Task<Result> LiberarPorEnvioAsync(int envioId, CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId) return Result.Failure(SinUsuario, ErrorType.Unauthorized);

        var token = await PorConfirmar().Where(x => x.EnvioId == envioId && x.TokenEntregaSede != null)
            .Select(x => x.TokenEntregaSede).FirstOrDefaultAsync(ct);
        var filas = token is Guid t ? await FilasDelLoteAsync(t, ct) : [];
        if (filas.Count == 0) return Result.Failure(SinLoteDelEnvio, ErrorType.NotFound);
        var minutos = await MinutosCodigoAsync(ct);
        var ahora = Ahora();
        var toma = filas.FirstOrDefault(x => RecepcionSedeService.TomaVigente(x, minutos, ahora));
        if (toma is null) return Result.Failure(NoTomada, ErrorType.Conflict);

        // El código no cambia: el chofer vuelve a mostrar el mismo QR en su siguiente consulta.
        var observacion = $"Liberado por {NombreUsuario()}; {NombreToma(toma)} ya no puede confirmar.";
        foreach (var fila in filas)
        {
            RecepcionSedeService.BorrarToma(fila);
            registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoLiberado, usuarioId, ahora,
                fila.AsignacionChoferId, fila.ChoferInternoId, null, observacion);
        }
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return Result.Failure(CambioAlGuardar, ErrorType.Conflict);
        }
        return Result.Success();
    }

    /// <summary>
    /// Abre el lote del QR o del código. Sin el perfil, o de otra filial, no lo toma: el intento queda
    /// registrado y se responde Forbidden con el mensaje de siempre (no dice de qué filial es).
    /// </summary>
    private async Task<Result<LoteFilialResponse>> AbrirLoteAsync(
        IQueryable<AsignacionChofer> delLote, string sinLote, DatosDispositivo dispositivo, CancellationToken ct)
    {
        static Result<LoteFilialResponse> Fallo(string error, ErrorType tipo) => Result<LoteFilialResponse>.Failure(error, tipo);
        var perfil = await VerificarPerfilAsync(ct);
        if (perfil.IsFailure)
        {
            if (perfil.ErrorType == ErrorType.Forbidden) await RegistrarNoAutorizadoAsync(delLote, SinPermiso, dispositivo, ct);
            return Fallo(perfil.Error!, perfil.ErrorType);
        }

        var lotes = await LotesAsync(delLote, conCodigo: true, ct);
        if (lotes.Count == 0) return Fallo(sinLote, ErrorType.NotFound);
        // El generador no repite códigos entre lotes vivos; si aun así pasara, no se adivina cuál era.
        if (lotes.Select(x => x.Token).Distinct().Count() > 1) return Fallo(CodigoAmbiguo, ErrorType.Conflict);
        if (perfil.Value == PerfilAlcance.Filial
            && await delLote.AnyAsync(x => x.Envio.UbicacionDestino.FilialExternaId != usuario.AffiliateId, ct))
        {
            await RegistrarNoAutorizadoAsync(delLote, OtraFilial, dispositivo, ct);
            return Fallo(SoloFilial, ErrorType.Forbidden);
        }
        return await TomarAsync(lotes[0], sinLote, dispositivo, ct);
    }

    private const string SinPermiso = "sin ser de la filial de destino";
    private const string OtraFilial = "desde otra filial";

    /// <summary>
    /// QR de un solo uso: el primer escaneo (o código escrito) de alguien de la filial toma el lote en
    /// todas sus filas. Quien lo tomó puede reabrirlo; cualquier otra persona recibe "Ya lo está
    /// recibiendo {nombre}.". El chofer del lote no lo toma (y queda registrado), y un lote vencido se
    /// muestra sin tomarlo.
    /// </summary>
    private async Task<Result<LoteFilialResponse>> TomarAsync(LoteFilialResponse lote, string sinLote, DatosDispositivo dispositivo, CancellationToken ct)
    {
        static Result<LoteFilialResponse> Fallo(string error, ErrorType tipo) => Result<LoteFilialResponse>.Failure(error, tipo);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        var token = lote.Token!.Value;
        var filas = await FilasDelLoteAsync(token, ct);
        if (filas.Count == 0) return Fallo(sinLote, ErrorType.NotFound);

        if (!opciones.Value.PermitirConfirmarEntregaPropia && filas.Any(x => x.ChoferInterno.UsuarioId == usuarioId))
        {
            var cuando = Ahora();
            foreach (var fila in filas)
                registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoNoAutorizado, usuarioId, cuando,
                    fila.AsignacionChoferId, null, dispositivo, "Intentó recibir en la filial su propia entrega.");
            await unitOfWork.SaveChangesAsync(ct);
            return Fallo(EntregaPropia, ErrorType.Forbidden);
        }
        // Vencido no se toma: se muestra para que el chofer genere otro o la filial reciba con motivo.
        if (lote.Vencido) return Result<LoteFilialResponse>.Success(lote);

        for (var intento = 0; ; intento++)
        {
            var ajena = filas.FirstOrDefault(x => x.EscaneoSedePorUsuarioId is Guid quien && quien != usuarioId);
            if (ajena is not null) return Fallo(EscaneoQr.YaLoEstaRecibiendo(NombreToma(ajena)), ErrorType.Conflict);

            var sinTomar = filas.Where(x => x.EscaneoSedePorUsuarioId is null).ToList();
            if (sinTomar.Count == 0) break;
            var fecha = Ahora();
            var nombre = NombreUsuario();
            foreach (var fila in sinTomar)
            {
                fila.EscaneoSedePorUsuarioId = usuarioId;
                fila.NombreEscaneoSede = nombre;
                fila.FechaEscaneoSede = fecha;
                registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoFilial, usuarioId, fecha,
                    fila.AsignacionChoferId, fila.ChoferInternoId, dispositivo, $"Escaneado en {lote.Filial} por {nombre}.");
            }
            try
            {
                await unitOfWork.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Otra persona lo tomó (o lo confirmó) a la vez: se relee y se vuelve a mirar una vez.
                db.ChangeTracker.Clear();
                if (intento > 0) return Fallo(CambioAlGuardar, ErrorType.Conflict);
                filas = await FilasDelLoteAsync(token, ct);
                if (filas.Count == 0) return Fallo(sinLote, ErrorType.NotFound);
            }
        }

        var propia = filas.First(x => x.EscaneoSedePorUsuarioId == usuarioId);
        return Result<LoteFilialResponse>.Success(lote with { EscaneadoPor = propia.NombreEscaneoSede, FechaEscaneo = propia.FechaEscaneoSede });
    }

    /// <summary>
    /// Alguien sin permiso, sin el perfil o de otra filial abrió el lote: queda ESCANEO_NO_AUTORIZADO
    /// en cada envío. Si el lote no existe, nada.
    /// </summary>
    private async Task RegistrarNoAutorizadoAsync(IQueryable<AsignacionChofer> asignaciones, string como, DatosDispositivo dispositivo, CancellationToken ct)
    {
        var filas = await asignaciones
            .Select(x => new { x.EnvioId, x.AsignacionChoferId, Chofer = x.ChoferInterno.NombreCompleto, Filial = x.Envio.UbicacionDestino.Nombre })
            .ToListAsync(ct);
        if (filas.Count == 0) return;
        var fecha = Ahora();
        foreach (var fila in filas)
            registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoNoAutorizado, usuario.UserId, fecha,
                fila.AsignacionChoferId, null, dispositivo,
                $"Intentó recibir la entrega de {fila.Chofer} para {fila.Filial} {como}.");
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<Result<RecibirEnFilialResponse>> RecibirAsync(
        RecibirEnFilialRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        static Result<RecibirEnFilialResponse> Fallo(string error, ErrorType tipo) => Result<RecibirEnFilialResponse>.Failure(error, tipo);
        // El validador no revisa los elementos nulos de las listas: aquí no se lanza, se rechaza.
        if (request?.Envios is null || request.Envios.Any(x => x?.Equipos is null || x.Equipos.Any(e => e is null)))
            return Fallo("La solicitud de recepción no es válida.", ErrorType.Validation);
        var validacion = await validarRecepcion.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Fallo(validacion.ToErrorMessage(), ErrorType.Validation);
        if (request.Envios.Select(x => x.EnvioId).Distinct().Count() != request.Envios.Count)
            return Fallo("Cada envío solo puede ir una vez en el lote.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        var perfil = await VerificarPerfilAsync(ct);
        if (perfil.IsFailure) return Fallo(perfil.Error!, perfil.ErrorType);
        var conCodigo = request.Via is ViaRecepcionFilialEnum.Qr or ViaRecepcionFilialEnum.Codigo;

        var ids = request.Envios.Select(x => x.EnvioId).ToList();
        var envios = await db.Envios
            .Include(x => x.EstadoEnvio)
            .Include(x => x.UbicacionDestino)
            .Where(x => ids.Contains(x.EnvioId))
            .ToDictionaryAsync(x => x.EnvioId, ct);
        // El chofer que tiene cada envío a su cargo, si viene con uno: su asignación activa y confirmada.
        var asignaciones = await db.AsignacionesChofer
            .Include(x => x.ChoferInterno)
            .Where(x => ids.Contains(x.EnvioId) && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada)
            .ToDictionaryAsync(x => x.EnvioId, ct);
        // Con QR o código, el lote entero de ese token (aunque no se pidan todos sus envíos).
        var loteDelQr = conCodigo
            ? await PorConfirmar().Where(x => x.TokenEntregaSede == request.Token)
                .Select(x => new LoteQr(x.FechaCodigoEntregaSede, x.VenceCodigoEntregaSede, x.ChoferInterno.UsuarioId,
                    x.EscaneoSedePorUsuarioId, x.NombreEscaneoSede, x.Envio.UbicacionDestino.FilialExternaId))
                .ToListAsync(ct)
            : [];

        // Nadie se confirma a sí mismo: ni el chofer que además es de la filial.
        if (!opciones.Value.PermitirConfirmarEntregaPropia
            && (asignaciones.Values.Any(x => x.ChoferInterno.UsuarioId == usuarioId) || loteDelQr.Any(x => x.UsuarioChofer == usuarioId)))
            return Fallo(EntregaPropia, ErrorType.Forbidden);
        if (perfil.Value == PerfilAlcance.Filial && loteDelQr.Any(x => x.FilialExternaId != usuario.AffiliateId))
            return Fallo(SoloFilial, ErrorType.Forbidden);

        var confirmaciones = await db.EventosCustodia.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Tipo == TiposEventoCustodia.RecepcionFilial)
            .Select(x => new Confirmacion(x.EnvioId, x.UsuarioId, x.Observaciones, x.Fecha))
            .ToListAsync(ct);

        // Un QR que nunca existió o que ya se usó: no hay nada que confirmar con él. Salvo que otra
        // persona de la filial ya lo confirmara: entonces se dice quién.
        if (conCodigo && loteDelQr.Count == 0)
        {
            foreach (var id in ids)
            {
                var confirmo = confirmaciones.Where(x => x.EnvioId == id).MaxBy(x => x.Fecha);
                if (confirmo is not null && envios.TryGetValue(id, out var envio) && !PorRecibir(envio.EstadoEnvio.Codigo))
                    return Fallo(YaLoConfirmo(envio.NumeroEnvio, await QuienConfirmoAsync(db, confirmo.UsuarioId, confirmo.Observaciones, ct)), ErrorType.Conflict);
            }
            return Fallo(request.Via == ViaRecepcionFilialEnum.Qr ? SinLoteConToken : SinLoteConCodigo, ErrorType.NotFound);
        }

        var minutos = await MinutosCodigoAsync(ct);
        var ahora = Ahora();
        // QR de un solo uso: si otra persona tomó el lote (o, sin código, alguno de los envíos
        // pedidos), solo ella lo confirma. La toma termina con la vigencia del código.
        var tomadoPorOtro = loteDelQr
            .Where(x => VigenciaCodigo.Vigente(VigenciaCodigo.Vence(x.Vence, x.Desde, minutos), ahora))
            .Select(x => (Quien: x.TomadoPor, Nombre: x.NombreToma))
            .Concat(asignaciones.Values.Where(x => RecepcionSedeService.TomaVigente(x, minutos, ahora))
                .Select(x => (Quien: x.EscaneoSedePorUsuarioId, Nombre: x.NombreEscaneoSede)))
            .FirstOrDefault(x => x.Quien is Guid quien && quien != usuarioId);
        if (tomadoPorOtro.Quien is not null)
            return Fallo(EscaneoQr.YaLoEstaRecibiendo(string.IsNullOrWhiteSpace(tomadoPorOtro.Nombre) ? OtraPersona : tomadoPorOtro.Nombre),
                ErrorType.Conflict);
        if (loteDelQr.Count > 0
            && !VigenciaCodigo.Vigente(loteDelQr.Min(x => VigenciaCodigo.Vence(x.Vence, x.Desde, minutos)), ahora))
            return Fallo(QrVencido, ErrorType.Conflict);

        var porVerificar = (await PorVerificar(ids).Select(x => new { x.EnvioId, x.EnvioEquipoId }).ToListAsync(ct))
            .ToLookup(x => x.EnvioId, x => x.EnvioEquipoId);

        // Todo o nada: se revisa el lote entero antes de tocar nada, y el mensaje dice cuál falló.
        foreach (var pedido in request.Envios)
        {
            envios.TryGetValue(pedido.EnvioId, out var envio);
            asignaciones.TryGetValue(pedido.EnvioId, out var asignacion);
            // De otra filial no se dice ni el número: solo el identificador que mandó.
            var ajeno = envio is null || envio.Direccion != DireccionEnvioEnum.HaciaFilial
                || (perfil.Value == PerfilAlcance.Filial && envio.UbicacionDestino.FilialExternaId != usuario.AffiliateId);
            var nombre = ajeno ? $"#{pedido.EnvioId}" : envio!.NumeroEnvio;
            string Mensaje(string motivo) => $"El envío {nombre} no puede recibirse: {motivo}.";

            if (ajeno) return Fallo(Mensaje("no viene hacia tu filial"), ErrorType.Conflict);
            var estado = envio!.EstadoEnvio.Codigo;
            var esperado = conCodigo
                ? estado == EstadoEnvioCodigos.PendienteRecepcionFilial && asignacion is not null
                : PorRecibir(estado);
            if (!esperado)
            {
                // Otra persona se adelantó: se dice quién, no "no está por recibir".
                var confirmo = confirmaciones.Where(x => x.EnvioId == envio.EnvioId).MaxBy(x => x.Fecha);
                if (confirmo is not null && !PorRecibir(estado))
                    return Fallo(YaLoConfirmo(nombre, await QuienConfirmoAsync(db, confirmo.UsuarioId, confirmo.Observaciones, ct)), ErrorType.Conflict);
                return Fallo(Mensaje(conCodigo && estado == EstadoEnvioCodigos.EnTransito
                    ? "el chofer todavía no marcó la entrega (recíbelo sin código, indicando el motivo)"
                    : "no está por recibir en la filial"), ErrorType.Conflict);
            }
            if (conCodigo && asignacion!.TokenEntregaSede != request.Token)
                return Fallo($"El envío {nombre} no es de la entrega de ese código.", ErrorType.Validation);

            // Lo que ya quedó como faltante en un tramo anterior no lo tiene nadie: no se pide.
            var delEnvio = porVerificar[envio.EnvioId].ToHashSet();
            var pedidos = pedido.Equipos.Select(x => x.EnvioEquipoId).ToList();
            if (pedidos.Any(x => !delEnvio.Contains(x)) || pedidos.Distinct().Count() != pedidos.Count)
                return Fallo(Mensaje(EquiposNoCoinciden), ErrorType.Validation);
            if (pedidos.Count != delEnvio.Count)
                return Fallo(Mensaje(FaltanEquipos), ErrorType.Validation);
        }

        var fecha = Ahora();
        var quienRecibe = NombreUsuario();
        var ubicacion = dispositivo with { Latitud = request.Latitud ?? dispositivo.Latitud, Longitud = request.Longitud ?? dispositivo.Longitud };
        // Recortado, igual que lo mide el validador: cabe en la observación y en el evento.
        var porQue = request.Motivo?.Trim();
        var faltantesPrevios = await FaltantesPreviosAsync(ids, ct);
        var tokensDelLote = request.Envios
            .Select(x => asignaciones.GetValueOrDefault(x.EnvioId)?.TokenEntregaSede)
            .OfType<Guid>()
            .Distinct()
            .ToList();

        var recibidos = new List<string>();
        try
        {
            // Por envío hay que guardar antes de cerrar: el cierre lee de la base (si quedó con
            // incidencia, qué equipos no llegaron) y la recepción nueva aún no tiene id. Todo el lote
            // va en una transacción: si uno falla, ninguno queda recibido.
            await EntregasAChofer.EnTransaccionAsync(db, async () =>
            {
                foreach (var pedido in request.Envios)
                {
                    var envio = envios[pedido.EnvioId];
                    var asignacion = asignaciones.GetValueOrDefault(pedido.EnvioId);
                    var chofer = asignacion?.ChoferInterno.NombreCompleto;
                    var filial = envio.UbicacionDestino.Nombre;
                    var observacion = PrefijoObservacion + quienRecibe + request.Via switch
                    {
                        ViaRecepcionFilialEnum.Qr => " (con QR).",
                        ViaRecepcionFilialEnum.Codigo => " (con código).",
                        _ => $" (sin el código del chofer: {porQue})."
                    };

                    var recepcion = await RecepcionAbiertaAsync(envio, usuarioId, fecha, ct);
                    VerificarEquipos(recepcion, pedido, faltantesPrevios[envio.EnvioId], usuarioId, fecha);
                    var problemas = pedido.Equipos.Where(x => x.Resultado != ResultadoRecogidaEquipoEnum.Recibido).ToList();
                    foreach (var equipo in problemas)
                        db.Incidencias.Add(IncidenciaDeRecepcion(envio.EnvioId, equipo, filial, chofer, usuarioId, fecha));

                    // Se toca el envío: otra confirmación a la vez cambia su RowVersion y choca al guardar.
                    envio.FechaModificacion = fecha;
                    envio.UsuarioModificacionId = usuarioId;
                    await db.SaveChangesAsync(ct);

                    // El QR y el código ya no sirven; la toma, tampoco. El cierre termina el tramo del
                    // chofer sobre esta misma asignación (ya rastreada).
                    if (asignacion is not null)
                    {
                        asignacion.TokenEntregaSede = null;
                        asignacion.CodigoEntregaSede = null;
                        asignacion.FechaCodigoEntregaSede = null;
                        asignacion.VenceCodigoEntregaSede = null;
                        RecepcionSedeService.BorrarToma(asignacion);
                    }
                    var cierre = await Recepciones.CierreRecepcion.AplicarAsync(db, recepcion, usuarioId, fecha, observacion, casos, ct,
                        new Recepciones.ProblemasAlRecibir(chofer, problemas.Count > 0 ? ResumenProblemasEquipo.Texto(problemas) : null));
                    if (cierre.IsFailure)
                        throw new OperacionRevertida(Result.Failure($"El envío {envio.NumeroEnvio}: {cierre.Error}", cierre.ErrorType));
                    registro.Registrar(envio.EnvioId, TiposEventoCustodia.RecepcionFilial, usuarioId, fecha,
                        asignacion?.AsignacionChoferId, asignacion?.ChoferInternoId, ubicacion, observacion);
                    await db.SaveChangesAsync(ct);
                    recibidos.Add(envio.NumeroEnvio);
                }

                // La toma se borra en todo el lote, también en lo que queda pendiente ("No llegó,
                // dejar pendiente"): quien lo tomó ya terminó, y lo que queda vuelve a Esperando con
                // el mismo código. Arriba ya se rechazó si otra persona lo tenía tomado.
                var confirmados = ids.ToHashSet();
                foreach (var token in tokensDelLote)
                    foreach (var fila in await FilasDelLoteAsync(token, ct))
                        if (!confirmados.Contains(fila.EnvioId)
                            && (fila.EscaneoSedePorUsuarioId == usuarioId || !RecepcionSedeService.TomaVigente(fila, minutos, ahora)))
                            RecepcionSedeService.BorrarToma(fila);
                await db.SaveChangesAsync(ct);
            }, ct);
        }
        catch (OperacionRevertida revertida)
        {
            db.ChangeTracker.Clear();
            return Fallo(revertida.Resultado.Error!, revertida.Resultado.ErrorType);
        }
        catch (ConfirmadoMientrasTanto)
        {
            db.ChangeTracker.Clear();
            return Fallo(await ChoqueAlGuardarAsync(ids, ct), ErrorType.Conflict);
        }
        // Solo un choque real dice "otro lo confirmó": la RowVersion del envío o de la asignación, o
        // el índice único de la recepción por envío. Cualquier otro error sigue al manejador general.
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || (ex.InnerException as SqlException)?.Number is 2601 or 2627)
        {
            log.LogWarning(ex, "Choque al confirmar la recepción en la filial de los envíos {Envios}.", ids);
            db.ChangeTracker.Clear();
            return Fallo(await ChoqueAlGuardarAsync(ids, ct), ErrorType.Conflict);
        }
        return Result<RecibirEnFilialResponse>.Success(new RecibirEnFilialResponse(recibidos));
    }

    /// <summary>Lo que se recibe en la filial: lo que el chofer marcó (por confirmar) o lo que sigue en camino.</summary>
    private static bool PorRecibir(string estado) =>
        estado is EstadoEnvioCodigos.PendienteRecepcionFilial or EstadoEnvioCodigos.EnTransito;

    /// <summary>
    /// La recepción abierta del envío (empezada en la pantalla de siempre antes de esta versión), que
    /// se continúa; si no hay, una nueva a nombre de quien confirma.
    /// </summary>
    private async Task<Recepcion> RecepcionAbiertaAsync(Envio envio, Guid usuarioId, DateTime fecha, CancellationToken ct)
    {
        var recepcion = await db.Recepciones.Include(x => x.Equipos)
            .FirstOrDefaultAsync(x => x.EnvioId == envio.EnvioId, ct);
        if (recepcion is not null)
        {
            // Pasó la revisión, así que otra persona la completó en el medio.
            if (recepcion.EstadoRecepcion is EstadoRecepcionEnum.Completada or EstadoRecepcionEnum.CompletadaConIncidencia)
                throw new ConfirmadoMientrasTanto();
            recepcion.Envio = envio;
            return recepcion;
        }
        recepcion = new Recepcion
        {
            Envio = envio,
            EnvioId = envio.EnvioId,
            UsuarioQueAsignoId = usuarioId,
            EstadoRecepcion = EstadoRecepcionEnum.Pendiente,
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        };
        db.Recepciones.Add(recepcion);
        return recepcion;
    }

    /// <summary>
    /// Anota cada equipo en la recepción: lo pedido según lo que vio la filial, y lo ya reportado como
    /// faltante con incidencia (no llegó). Lo que la recepción abierta ya tenía verificado se respeta.
    /// </summary>
    private static void VerificarEquipos(Recepcion recepcion, RecogerEnvioRequest pedido, IEnumerable<int> faltantes, Guid usuarioId, DateTime fecha)
    {
        void Anotar(int envioEquipoId, EstadoRecepcionEquipoEnum estado, string? observaciones)
        {
            var fila = recepcion.Equipos.FirstOrDefault(x => x.EnvioEquipoId == envioEquipoId);
            if (fila is not null && fila.EstadoRecepcionEquipo != EstadoRecepcionEquipoEnum.Pendiente) return;
            if (fila is null)
            {
                fila = new RecepcionEquipo { EnvioEquipoId = envioEquipoId, FechaCreacion = fecha, UsuarioCreacionId = usuarioId };
                recepcion.Equipos.Add(fila);
            }
            else
            {
                fila.FechaModificacion = fecha;
                fila.UsuarioModificacionId = usuarioId;
            }
            fila.EstadoRecepcionEquipo = estado;
            fila.FechaVerificacion = fecha;
            fila.Observaciones = observaciones;
        }

        foreach (var equipo in pedido.Equipos)
            Anotar(equipo.EnvioEquipoId,
                equipo.Resultado == ResultadoRecogidaEquipoEnum.Recibido ? EstadoRecepcionEquipoEnum.Verificado : EstadoRecepcionEquipoEnum.VerificadoConIncidencia,
                equipo.Resultado == ResultadoRecogidaEquipoEnum.Recibido ? null : equipo.Comentario!.Trim());
        foreach (var envioEquipoId in faltantes)
            Anotar(envioEquipoId, EstadoRecepcionEquipoEnum.VerificadoConIncidencia, NoLlegoFaltante);

        recepcion.EstadoRecepcion = EstadoRecepcionEnum.EnProceso;
        if (recepcion.RecepcionId != 0)
        {
            recepcion.FechaModificacion = fecha;
            recepcion.UsuarioModificacionId = usuarioId;
        }
    }

    /// <remarks>
    /// Del equipo y no del tramo: CK_Incidencias_UnSoloAlcance no admite las dos cosas. Que la cadena
    /// se rompió en el tramo del chofer lo dicen la descripción y el evento de la recepción, que lleva
    /// su asignación. El comentario se guarda recortado, igual que lo mide el validador.
    /// </remarks>
    private static Incidencia IncidenciaDeRecepcion(int envioId, EquipoRecogidoRequest equipo, string filial, string? chofer, Guid usuarioId, DateTime fecha)
    {
        var (tipo, que) = equipo.Resultado switch
        {
            ResultadoRecogidaEquipoEnum.Falta => (TiposIncidencia.Faltante, "Falta"),
            ResultadoRecogidaEquipoEnum.Incompleto => (TiposIncidencia.Incompleto, "Incompleto"),
            _ => (TiposIncidencia.Dano, "Dañado")
        };
        var deQuien = chofer is null ? "" : $" del chofer {chofer}";
        return new Incidencia
        {
            EnvioId = envioId,
            EnvioEquipoId = equipo.EnvioEquipoId,
            Tipo = tipo,
            Descripcion = $"{que} al recibir en {filial}{deQuien}: {equipo.Comentario!.Trim()}",
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        };
    }

    private static string YaLoConfirmo(string numeroEnvio, string quien) => $"El envío {numeroEnvio} ya lo recibió {quien}.";

    /// <summary>
    /// Quién confirmó, según el último RECEPCION_FILIAL: su nombre en UsuariosReferencia o, si no está,
    /// el que quedó escrito en la observación. También lo usa el estado del QR que consulta el chofer.
    /// </summary>
    internal static async Task<string> QuienConfirmoAsync(
        SistemaEnviosDbContext db, Guid? usuarioId, string? observaciones, CancellationToken ct)
    {
        var nombre = usuarioId is Guid id
            ? await db.UsuariosReferencia.AsNoTracking().Where(x => x.UsuarioExternoId == id)
                .Select(x => x.NombreCompleto).FirstOrDefaultAsync(ct)
            : null;
        if (!string.IsNullOrWhiteSpace(nombre)) return nombre.Trim();
        var observacion = observaciones ?? "";
        var fin = observacion.IndexOf(" (", StringComparison.Ordinal);
        return observacion.StartsWith(PrefijoObservacion, StringComparison.Ordinal) && fin > PrefijoObservacion.Length
            ? observacion[PrefijoObservacion.Length..fin]
            : OtraPersona;
    }

    private async Task<string> ChoqueAlGuardarAsync(List<int> ids, CancellationToken ct)
    {
        var ultima = await db.EventosCustodia.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Tipo == TiposEventoCustodia.RecepcionFilial)
            .OrderByDescending(x => x.Fecha)
            .Select(x => new Confirmacion(x.EnvioId, x.UsuarioId, x.Observaciones, x.Fecha))
            .FirstOrDefaultAsync(ct);
        if (ultima is null) return CambioAlGuardar;
        var numero = await db.Envios.AsNoTracking().Where(x => x.EnvioId == ultima.EnvioId).Select(x => x.NumeroEnvio).FirstAsync(ct);
        return YaLoConfirmo(numero, await QuienConfirmoAsync(db, ultima.UsuarioId, ultima.Observaciones, ct));
    }

    /// <summary>Solo el perfil Filial (con su filial asociada a una ubicación) o Global.</summary>
    private async Task<Result<PerfilAlcance>> VerificarPerfilAsync(CancellationToken ct)
    {
        if (usuario.UserId is null) return Result<PerfilAlcance>.Failure(SinUsuario, ErrorType.Unauthorized);
        var perfil = await alcance.ResolverPerfilAsync(ct);
        if (perfil == PerfilAlcance.Global) return Result<PerfilAlcance>.Success(perfil);
        if (perfil != PerfilAlcance.Filial) return Result<PerfilAlcance>.Failure(SoloFilial, ErrorType.Forbidden);
        var mapeada = await alcance.VerificarFilialMapeadaAsync(ct);
        return mapeada.IsFailure
            ? Result<PerfilAlcance>.Failure(mapeada.Error!, mapeada.ErrorType)
            : Result<PerfilAlcance>.Success(perfil);
    }

    /// <summary>Lo de la filial del usuario; Global, todo.</summary>
    private IQueryable<AsignacionChofer> DeMiFilial(IQueryable<AsignacionChofer> asignaciones, PerfilAlcance perfil) =>
        perfil == PerfilAlcance.Global
            ? asignaciones
            : asignaciones.Where(x => x.Envio.UbicacionDestino.FilialExternaId == usuario.AffiliateId);

    /// <summary>
    /// Lo que el chofer dejó en una filial y la filial aún no confirma: el chofer sigue a cargo
    /// (asignación activa y confirmada) y el envío espera en PENDIENTE_RECEPCION_FILIAL.
    /// </summary>
    private IQueryable<AsignacionChofer> PorConfirmar() => db.AsignacionesChofer.AsNoTracking()
        .Where(x => x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada
            && x.Envio.Direccion == DireccionEnvioEnum.HaciaFilial
            && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionFilial);

    /// <summary>Las filas del lote que siguen por confirmar, con seguimiento para tomarlas o soltarlas.</summary>
    private Task<List<AsignacionChofer>> FilasDelLoteAsync(Guid token, CancellationToken ct) => db.AsignacionesChofer
        .Include(x => x.ChoferInterno)
        .Where(x => x.TokenEntregaSede == token && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada
            && x.Envio.Direccion == DireccionEnvioEnum.HaciaFilial
            && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionFilial)
        .ToListAsync(ct);

    /// <summary>Las asignaciones agrupadas en lotes (un token por lote), del más viejo al más nuevo.</summary>
    /// <param name="conCodigo">Si la respuesta lleva el token y el código: solo cuando quien consulta ya los tiene.</param>
    private async Task<List<LoteFilialResponse>> LotesAsync(IQueryable<AsignacionChofer> asignaciones, bool conCodigo, CancellationToken ct)
    {
        var filas = await asignaciones
            .Select(x => new
            {
                x.TokenEntregaSede,
                x.CodigoEntregaSede,
                x.FechaCodigoEntregaSede,
                x.VenceCodigoEntregaSede,
                x.ChoferInternoId,
                x.EscaneoSedePorUsuarioId,
                x.NombreEscaneoSede,
                x.FechaEscaneoSede,
                Chofer = x.ChoferInterno.NombreCompleto,
                x.EnvioId,
                x.Envio.NumeroEnvio,
                x.Envio.UbicacionDestinoId,
                Filial = x.Envio.UbicacionDestino.Nombre,
                EntregadoEn = x.FechaEntregaDestino ?? x.FechaCodigoEntregaSede ?? x.FechaEntrega
            })
            .ToListAsync(ct);
        if (filas.Count == 0) return [];

        var ids = filas.Select(x => x.EnvioId).ToList();
        var equipos = await EquiposAsync(ids, ct);
        var faltantes = await FaltantesPreviosAsync(ids, ct);
        var minutos = await MinutosCodigoAsync(ct);
        var ahora = Ahora();

        return filas
            .GroupBy(x => (x.TokenEntregaSede, x.ChoferInternoId, x.UbicacionDestinoId))
            .Select(g =>
            {
                var vence = g.Min(x => VigenciaCodigo.Vence(x.VenceCodigoEntregaSede, x.FechaCodigoEntregaSede, minutos));
                var vencido = g.Key.TokenEntregaSede is not null && !VigenciaCodigo.Vigente(vence, ahora);
                var envios = g.OrderBy(x => x.NumeroEnvio)
                    .Select(x => new EnvioFilialResponse(x.EnvioId, x.NumeroEnvio, x.Chofer, x.EntregadoEn,
                        [.. equipos[x.EnvioId]], faltantes[x.EnvioId].Count()))
                    .ToList();
                // Vencido el código, la toma terminó: se ignora.
                var toma = vencido ? null : g.FirstOrDefault(x => x.EscaneoSedePorUsuarioId is not null);
                return new LoteFilialResponse(
                    conCodigo ? g.Key.TokenEntregaSede : null,
                    conCodigo ? g.Select(x => x.CodigoEntregaSede).FirstOrDefault(x => x is not null) : null,
                    g.First().Chofer, g.First().Filial, g.Min(x => x.EntregadoEn), vencido, envios,
                    g.Key.TokenEntregaSede is not null,
                    toma?.NombreEscaneoSede, toma?.FechaEscaneoSede);
            })
            .OrderBy(x => x.EntregadoEn).ThenBy(x => x.Chofer)
            .ToList();
    }

    /// <summary>
    /// Los equipos que la filial tiene que verificar: ni los ya reportados como faltantes (no los
    /// tiene nadie) ni los que una recepción abierta de antes ya verificó.
    /// </summary>
    private IQueryable<EnvioEquipo> PorVerificar(List<int> envioIds) => db.EnvioEquipos.AsNoTracking()
        .Where(x => envioIds.Contains(x.EnvioId)
            && !db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante)
            && !db.RecepcionEquipos.Any(r => r.EnvioEquipoId == x.EnvioEquipoId
                && r.EstadoRecepcionEquipo != EstadoRecepcionEquipoEnum.Pendiente
                && r.Recepcion.EstadoRecepcion != EstadoRecepcionEnum.Completada
                && r.Recepcion.EstadoRecepcion != EstadoRecepcionEnum.CompletadaConIncidencia));

    private async Task<ILookup<int, EquipoSedeResponse>> EquiposAsync(List<int> envioIds, CancellationToken ct) =>
        (await PorVerificar(envioIds)
            .OrderBy(x => x.EnvioEquipoId)
            .Select(x => new
            {
                x.EnvioId,
                Equipo = new EquipoSedeResponse(x.EnvioEquipoId, x.Equipo.TipoEquipo.Nombre, x.Equipo.NumeroSerie, x.Equipo.CodigoActivo)
            })
            .ToListAsync(ct))
        .ToLookup(x => x.EnvioId, x => x.Equipo);

    /// <summary>Los equipos de cada envío ya reportados como faltantes en un tramo anterior.</summary>
    private async Task<ILookup<int, int>> FaltantesPreviosAsync(List<int> envioIds, CancellationToken ct) =>
        (await db.EnvioEquipos.AsNoTracking()
            .Where(x => envioIds.Contains(x.EnvioId)
                && db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante))
            .Select(x => new { x.EnvioId, x.EnvioEquipoId })
            .ToListAsync(ct))
        .ToLookup(x => x.EnvioId, x => x.EnvioEquipoId);

    private static string NombreToma(AsignacionChofer fila) =>
        string.IsNullOrWhiteSpace(fila.NombreEscaneoSede) ? OtraPersona : fila.NombreEscaneoSede;

    /// <summary>Como lo copia quien lo lee del teléfono del chofer: con espacio, guion o en minúsculas.</summary>
    private static string Normalizar(string? codigo) =>
        new string([.. (codigo ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-')]).ToUpperInvariant();

    private string NombreUsuario()
    {
        var nombre = (string.IsNullOrWhiteSpace(usuario.Name) ? usuario.Email : usuario.Name)?.Trim();
        if (string.IsNullOrWhiteSpace(nombre)) nombre = "Usuario de la filial";
        return nombre.Length <= LargoNombre ? nombre : nombre[..LargoNombre];
    }

    private DateTime Ahora() => reloj.GetUtcNow().UtcDateTime;

    /// <summary>MIN_VENCIMIENTO_CODIGO_FILIAL: la regla vive en <see cref="VigenciaCodigo"/>.</summary>
    private Task<int> MinutosCodigoAsync(CancellationToken ct) =>
        VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoFilial, ct);

    private sealed record LoteQr(DateTime? Desde, DateTime? Vence, Guid? UsuarioChofer, Guid? TomadoPor, string? NombreToma, int? FilialExternaId);

    private sealed record Confirmacion(int EnvioId, Guid? UsuarioId, string? Observaciones, DateTime Fecha);

    private sealed class ConfirmadoMientrasTanto : Exception;
}
