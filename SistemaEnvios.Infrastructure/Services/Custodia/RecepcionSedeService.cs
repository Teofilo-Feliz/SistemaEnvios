using FluentValidation;
using Microsoft.EntityFrameworkCore;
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
/// Transportación confirma lo que el chofer dice haber dejado en la sede: lo ve en su bandeja, o lo
/// abre leyendo el QR del chofer o escribiendo su código corto. Mientras no confirme, el envío sigue
/// en PENDIENTE_RECEPCION_TRANSPORTACION y la asignación del chofer, activa.
/// </summary>
public sealed class RecepcionSedeService(
    SistemaEnviosDbContext db,
    IUnitOfWork unitOfWork,
    IUserContext usuario,
    IAlcanceEnvios alcance,
    MaquinaEstados maquina,
    RegistroCustodia registro,
    TimeProvider reloj,
    IValidator<RecibirEnSedeRequest> validarRecepcion,
    IOptions<RecepcionSedeOpciones> opciones) : IRecepcionSedeService
{
    private const string SinUsuario = "No fue posible identificar al usuario autenticado.";
    private const string SoloTransportacion = "Solo Transportación puede recibir lo que entrega el chofer en la sede.";
    private const string SinLoteConToken = "No hay una entrega pendiente con ese QR.";
    private const string SinLoteConCodigo = "No hay una entrega pendiente con ese código.";
    private const string CodigoAmbiguo = "Ese código coincide con más de una entrega: recíbela desde la bandeja.";
    private const string EntregaPropia = "No puedes confirmar una entrega tuya.";
    private const string QrVencido = "El código venció: recíbelo desde la bandeja.";
    private const string NoVieneALaSede = "no viene hacia la sede";
    private const string SinMarcarPorElChofer = "el chofer todavía no lo marcó como entregado (recíbelo en nombre del chofer)";
    private const string NoPorConfirmar = "no está por confirmar en la sede";
    private const string NoEnTransitoConChofer = "no está en tránsito hacia la sede con un chofer a cargo";
    private const string YaMarcadoPorElChofer = "el chofer ya lo marcó como entregado (recíbelo desde la bandeja)";
    private const string FaltanEquipos = "faltan equipos por verificar";
    private const string EquiposNoCoinciden = "los equipos indicados no son los del envío";
    private const string CambioAlGuardar = "Los envíos cambiaron mientras guardabas. Actualiza para ver cómo quedaron e intenta de nuevo.";
    private const string SinLoteDelEnvio = "No hay una entrega pendiente en la sede para ese envío.";
    private const string NoTomada = "Esta entrega no está tomada.";
    private const string PrefijoObservacion = "Recibido en Transportación por ";
    private const int LargoNombre = 200;

    public async Task<Result<PendientesSedeResponse>> ObtenerPendientesAsync(CancellationToken ct = default)
    {
        var permitido = await VerificarPerfilAsync(ct);
        if (permitido.IsFailure) return Result<PendientesSedeResponse>.Failure(permitido.Error!, permitido.ErrorType);

        // Sin token ni código: la bandeja no da el código de ningún chofer (lo muestra él).
        var porConfirmar = await LotesAsync(PorConfirmar(), conCodigo: false, ct);

        // El respaldo "en nombre del chofer": lo que todavía viene en camino hacia la sede con un
        // chofer que ya lo tiene a su cargo. Sin asignación confirmada no hay en nombre de quién recibir.
        var enRuta = await db.AsignacionesChofer.AsNoTracking()
            .Where(x => x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada
                && x.Envio.Direccion == DireccionEnvioEnum.HaciaTecnologia
                && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.EnTransito)
            .OrderBy(x => x.FechaConfirmacion ?? x.FechaEntrega).ThenBy(x => x.EnvioId)
            .Select(x => new
            {
                x.EnvioId,
                x.Envio.NumeroEnvio,
                Filial = x.Envio.UbicacionOrigen.Nombre,
                Chofer = x.ChoferInterno.NombreCompleto
            })
            .ToListAsync(ct);
        var equipos = await EquiposAsync([.. enRuta.Select(x => x.EnvioId)], ct);
        var enTransito = enRuta
            .Select(x => new EnvioSedeEnRutaResponse(x.EnvioId, x.NumeroEnvio, x.Filial, x.Chofer, [.. equipos[x.EnvioId]]))
            .ToList();

        return Result<PendientesSedeResponse>.Success(new PendientesSedeResponse(porConfirmar, enTransito));
    }

    public async Task<Result<LoteSedeResponse>> ObtenerLotePorTokenAsync(
        Guid token, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var permitido = await VerificarPerfilAsync(ct);
        if (permitido.IsFailure)
        {
            // Con el permiso pero sin el perfil: el intento queda en el historial del lote (si existe).
            if (permitido.ErrorType == ErrorType.Forbidden)
                await RegistrarSinPerfilAsync(PorConfirmar().Where(x => x.TokenEntregaSede == token), dispositivo, ct);
            return Result<LoteSedeResponse>.Failure(permitido.Error!, permitido.ErrorType);
        }

        // Un QR vencido se muestra igual (Vencido = true): la pantalla le dice que lo reciba desde
        // la bandeja. Uno ya confirmado o que nunca existió no tiene nada que mostrar.
        var lotes = await LotesAsync(PorConfirmar().Where(x => x.TokenEntregaSede == token), conCodigo: true, ct);
        if (lotes.Count == 0) return Result<LoteSedeResponse>.Failure(SinLoteConToken, ErrorType.NotFound);
        return await TomarAsync(lotes[0], SinLoteConToken, dispositivo, ct);
    }

    public async Task<Result<LoteSedeResponse>> ObtenerLotePorCodigoAsync(
        string codigo, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var normalizado = Normalizar(codigo);
        var permitido = await VerificarPerfilAsync(ct);
        if (permitido.IsFailure)
        {
            if (permitido.ErrorType == ErrorType.Forbidden && normalizado.Length > 0)
                await RegistrarSinPerfilAsync(PorConfirmar().Where(x => x.CodigoEntregaSede == normalizado), dispositivo, ct);
            return Result<LoteSedeResponse>.Failure(permitido.Error!, permitido.ErrorType);
        }
        if (normalizado.Length == 0) return Result<LoteSedeResponse>.Failure(SinLoteConCodigo, ErrorType.NotFound);

        var lotes = await LotesAsync(PorConfirmar().Where(x => x.CodigoEntregaSede == normalizado), conCodigo: true, ct);
        if (lotes.Count == 0) return Result<LoteSedeResponse>.Failure(SinLoteConCodigo, ErrorType.NotFound);
        // El generador no repite códigos entre lotes vivos; si aun así pasara, no se adivina cuál era.
        if (lotes.Select(x => x.Token).Distinct().Count() > 1)
            return Result<LoteSedeResponse>.Failure(CodigoAmbiguo, ErrorType.Conflict);
        return await TomarAsync(lotes[0], SinLoteConCodigo, dispositivo, ct);
    }

    public async Task<Result> RegistrarIntentoNoAutorizadoAsync(
        Guid? token, string? codigo, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        var normalizado = Normalizar(codigo);
        if (token is Guid t)
            await RegistrarSinPerfilAsync(PorConfirmar().Where(x => x.TokenEntregaSede == t), dispositivo, ct);
        else if (normalizado.Length > 0)
            await RegistrarSinPerfilAsync(PorConfirmar().Where(x => x.CodigoEntregaSede == normalizado), dispositivo, ct);
        // El mismo mensaje de siempre: no dice si el lote existe.
        return Result.Failure(SoloTransportacion, ErrorType.Forbidden);
    }

    public async Task<Result> LiberarPorEnvioAsync(int envioId, CancellationToken ct = default)
    {
        if (usuario.UserId is not Guid usuarioId) return Result.Failure(SinUsuario, ErrorType.Unauthorized);

        var token = await PorConfirmar().Where(x => x.EnvioId == envioId && x.TokenEntregaSede != null)
            .Select(x => x.TokenEntregaSede).FirstOrDefaultAsync(ct);
        var filas = token is Guid t ? await FilasDelLoteAsync(t, ct) : [];
        if (filas.Count == 0) return Result.Failure(SinLoteDelEnvio, ErrorType.NotFound);
        // Una toma de un código ya vencido terminó sola: no hay nada que liberar.
        var minutos = await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoSede, ct);
        var ahora = Ahora();
        var toma = filas.FirstOrDefault(x => TomaVigente(x, minutos, ahora));
        if (toma is null) return Result.Failure(NoTomada, ErrorType.Conflict);

        // El código no cambia: el chofer vuelve a mostrar el mismo QR en su siguiente consulta.
        var observacion = $"Liberado por {NombreUsuario()}; {NombreToma(toma)} ya no puede confirmar.";
        foreach (var fila in filas)
        {
            BorrarToma(fila);
            registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoLiberado, usuarioId, ahora,
                fila.AsignacionChoferId, fila.ChoferInternoId, null, observacion);
        }
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Lo confirmaron o lo tomaron otra vez mientras tanto.
            db.ChangeTracker.Clear();
            return Result.Failure(CambioAlGuardar, ErrorType.Conflict);
        }
        return Result.Success();
    }

    /// <summary>
    /// QR de un solo uso: el primer escaneo (o código escrito) de alguien de Transportación toma el
    /// lote en todas sus filas. Quien lo tomó puede reabrirlo; cualquier otra persona recibe
    /// "Ya lo está recibiendo {nombre}.". El chofer del lote no lo toma (y queda registrado), y un
    /// lote vencido se muestra sin tomarlo.
    /// </summary>
    private async Task<Result<LoteSedeResponse>> TomarAsync(LoteSedeResponse lote, string sinLote, DatosDispositivo dispositivo, CancellationToken ct)
    {
        static Result<LoteSedeResponse> Fallo(string error, ErrorType tipo) => Result<LoteSedeResponse>.Failure(error, tipo);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        var token = lote.Token!.Value;
        var filas = await FilasDelLoteAsync(token, ct);
        if (filas.Count == 0) return Fallo(sinLote, ErrorType.NotFound);

        // Nadie se confirma a sí mismo (RecepcionSedeOpciones lo apaga solo en Development).
        if (!opciones.Value.PermitirConfirmarEntregaPropia && filas.Any(x => x.ChoferInterno.UsuarioId == usuarioId))
        {
            var cuando = Ahora();
            foreach (var fila in filas)
                registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoNoAutorizado, usuarioId, cuando,
                    fila.AsignacionChoferId, null, dispositivo, "Intentó recibir su propia entrega.");
            await unitOfWork.SaveChangesAsync(ct);
            return Fallo(EntregaPropia, ErrorType.Forbidden);
        }
        // Vencido no se confirma por QR ni por código: se muestra (para que lo reciba desde la
        // bandeja) sin tomarlo.
        if (lote.Vencido) return Result<LoteSedeResponse>.Success(lote);

        for (var intento = 0; ; intento++)
        {
            var ajena = filas.FirstOrDefault(x => x.EscaneoSedePorUsuarioId is Guid quien && quien != usuarioId);
            if (ajena is not null) return Fallo(EscaneoQr.YaLoEstaRecibiendo(NombreToma(ajena)), ErrorType.Conflict);

            // Lo que falte por tomar (todo, la primera vez; nada si quien lo tomó vuelve a abrirlo).
            var sinTomar = filas.Where(x => x.EscaneoSedePorUsuarioId is null).ToList();
            if (sinTomar.Count == 0) break;
            var fecha = Ahora();
            var nombre = NombreUsuario();
            foreach (var fila in sinTomar)
            {
                fila.EscaneoSedePorUsuarioId = usuarioId;
                fila.NombreEscaneoSede = nombre;
                fila.FechaEscaneoSede = fecha;
                registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoSede, usuarioId, fecha,
                    fila.AsignacionChoferId, fila.ChoferInternoId, dispositivo, $"Escaneado en la sede por {nombre}.");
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
        return Result<LoteSedeResponse>.Success(lote with { EscaneadoPor = propia.NombreEscaneoSede, FechaEscaneo = propia.FechaEscaneoSede });
    }

    /// <summary>
    /// Alguien con el permiso de confirmar pero sin el perfil (o sin el permiso, desde el
    /// controlador) abrió el lote: queda ESCANEO_NO_AUTORIZADO en cada envío. Si no existe, nada.
    /// </summary>
    private async Task RegistrarSinPerfilAsync(IQueryable<AsignacionChofer> asignaciones, DatosDispositivo dispositivo, CancellationToken ct)
    {
        var filas = await asignaciones
            .Select(x => new { x.EnvioId, x.AsignacionChoferId, Chofer = x.ChoferInterno.NombreCompleto })
            .ToListAsync(ct);
        if (filas.Count == 0) return;
        var fecha = Ahora();
        foreach (var fila in filas)
            registro.Registrar(fila.EnvioId, TiposEventoCustodia.EscaneoNoAutorizado, usuario.UserId, fecha,
                fila.AsignacionChoferId, null, dispositivo,
                $"Intentó recibir en la sede la entrega de {fila.Chofer} sin ser de Transportación.");
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Las filas del lote que siguen por confirmar, con seguimiento para tomarlas o soltarlas.</summary>
    private Task<List<AsignacionChofer>> FilasDelLoteAsync(Guid token, CancellationToken ct) => db.AsignacionesChofer
        .Include(x => x.ChoferInterno)
        .Where(x => x.TokenEntregaSede == token && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada
            && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionTransportacion)
        .ToListAsync(ct);

    /// <summary>La toma se borra en todas las filas del lote a la vez: al confirmar, al renovar con liberar y al liberar.</summary>
    internal static void BorrarToma(AsignacionChofer fila)
    {
        fila.EscaneoSedePorUsuarioId = null;
        fila.NombreEscaneoSede = null;
        fila.FechaEscaneoSede = null;
    }

    /// <summary>
    /// La toma cuenta solo mientras el código del lote sigue vigente: si nadie la libera, termina
    /// con la vigencia normal del código. Vencida, las columnas quedan pero se ignoran (la próxima
    /// renovación las borra).
    /// </summary>
    internal static bool TomaVigente(AsignacionChofer fila, int minutos, DateTime ahora) =>
        fila.EscaneoSedePorUsuarioId is not null
        && VigenciaCodigo.Vigente(VigenciaCodigo.Vence(fila.VenceCodigoEntregaSede, fila.FechaCodigoEntregaSede, minutos), ahora);

    internal static string NombreToma(AsignacionChofer fila) =>
        string.IsNullOrWhiteSpace(fila.NombreEscaneoSede) ? "otra persona de Transportación" : fila.NombreEscaneoSede;

    /// <summary>
    /// Se escribe a mano: el teléfono del chofer lo muestra en dos grupos ("USJ 9EY") y se copia con
    /// ese espacio, o con un guion, o en minúsculas. Ninguno de esos caracteres está en el alfabeto.
    /// </summary>
    private static string Normalizar(string? codigo) =>
        new string([.. (codigo ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-')]).ToUpperInvariant();

    public async Task<Result<RecibirEnSedeResponse>> RecibirAsync(
        RecibirEnSedeRequest request, DatosDispositivo dispositivo, CancellationToken ct = default)
    {
        static Result<RecibirEnSedeResponse> Fallo(string error, ErrorType tipo) => Result<RecibirEnSedeResponse>.Failure(error, tipo);
        // El validador no revisa los elementos nulos de las listas: aquí no se lanza, se rechaza.
        if (request?.Envios is null || request.Envios.Any(x => x?.Equipos is null || x.Equipos.Any(e => e is null)))
            return Fallo("La solicitud de recepción no es válida.", ErrorType.Validation);
        var validacion = await validarRecepcion.ValidateAsync(request, ct);
        if (!validacion.IsValid) return Fallo(validacion.ToErrorMessage(), ErrorType.Validation);
        if (request.Envios.Select(x => x.EnvioId).Distinct().Count() != request.Envios.Count)
            return Fallo("Cada envío solo puede ir una vez en el lote.", ErrorType.Validation);
        if (usuario.UserId is not Guid usuarioId) return Fallo(SinUsuario, ErrorType.Unauthorized);
        var permitido = await VerificarPerfilAsync(ct);
        if (permitido.IsFailure) return Fallo(permitido.Error!, permitido.ErrorType);

        var ids = request.Envios.Select(x => x.EnvioId).ToList();
        var envios = await db.Envios
            .Include(x => x.EstadoEnvio)
            .Where(x => ids.Contains(x.EnvioId))
            .ToDictionaryAsync(x => x.EnvioId, ct);
        // El chofer que tiene cada envío a su cargo: su asignación activa y confirmada.
        var asignaciones = await db.AsignacionesChofer
            .Include(x => x.ChoferInterno)
            .Where(x => ids.Contains(x.EnvioId) && x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada)
            .ToDictionaryAsync(x => x.EnvioId, ct);
        // Con QR, el lote entero de ese token (aunque no se pidan todos sus envíos).
        var loteDelQr = request.Via == ViaRecepcionSedeEnum.Qr
            ? await PorConfirmar().Where(x => x.TokenEntregaSede == request.Token)
                .Select(x => new LoteQr(x.FechaCodigoEntregaSede, x.VenceCodigoEntregaSede, x.ChoferInterno.UsuarioId,
                    x.EscaneoSedePorUsuarioId, x.NombreEscaneoSede))
                .ToListAsync(ct)
            : [];

        // Nadie se confirma a sí mismo: ni el chofer que además es de Transportación. Solo en
        // Development se puede apagar, para probar con un único usuario chofer (RecepcionSedeOpciones).
        if (!opciones.Value.PermitirConfirmarEntregaPropia
            && (asignaciones.Values.Any(x => x.ChoferInterno.UsuarioId == usuarioId) || loteDelQr.Any(x => x.UsuarioChofer == usuarioId)))
            return Fallo(EntregaPropia, ErrorType.Forbidden);
        // Un QR que nunca existió o que ya se usó: no hay nada que confirmar con él.
        // Salvo que otro de Transportación ya lo confirmara: entonces se dice quién.
        if (request.Via == ViaRecepcionSedeEnum.Qr && loteDelQr.Count == 0)
        {
            foreach (var id in ids)
            {
                if (!envios.TryGetValue(id, out var envio) || envio.EstadoEnvio.Codigo != EstadoEnvioCodigos.RecibidoPorTransportacion)
                    continue;
                var confirmo = await db.EventosCustodia.AsNoTracking()
                    .Where(x => x.EnvioId == id && x.Tipo == TiposEventoCustodia.RecepcionTransportacion)
                    .OrderByDescending(x => x.Fecha)
                    .Select(x => new Confirmacion(x.EnvioId, x.UsuarioId, x.Observaciones, x.Fecha))
                    .FirstOrDefaultAsync(ct);
                if (confirmo is not null)
                    return Fallo(YaLoConfirmo(envio.NumeroEnvio, await QuienConfirmoAsync(confirmo, ct)), ErrorType.Conflict);
            }
            return Fallo(SinLoteConToken, ErrorType.NotFound);
        }
        // El vencimiento que el código guardó al generarse (las filas de antes, con el valor vigente).
        var minutos = await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoSede, ct);
        var ahora = Ahora();
        // QR de un solo uso: si otra persona tomó el lote (o, desde la PC, alguno de los envíos
        // pedidos), solo ella lo confirma. Quien lo tomó sí puede terminar por cualquier vía. La toma
        // termina con la vigencia del código: vencido, cuenta como sin tomar.
        var tomadoPorOtro = loteDelQr
            .Where(x => VigenciaCodigo.Vigente(VigenciaCodigo.Vence(x.Vence, x.Desde, minutos), ahora))
            .Select(x => (Quien: x.TomadoPor, Nombre: x.NombreToma))
            .Concat(asignaciones.Values.Where(x => TomaVigente(x, minutos, ahora))
                .Select(x => (Quien: x.EscaneoSedePorUsuarioId, Nombre: x.NombreEscaneoSede)))
            .FirstOrDefault(x => x.Quien is Guid quien && quien != usuarioId);
        if (tomadoPorOtro.Quien is not null)
            return Fallo(EscaneoQr.YaLoEstaRecibiendo(string.IsNullOrWhiteSpace(tomadoPorOtro.Nombre)
                ? "otra persona de Transportación" : tomadoPorOtro.Nombre), ErrorType.Conflict);
        if (loteDelQr.Count > 0
            && !VigenciaCodigo.Vigente(loteDelQr.Min(x => VigenciaCodigo.Vence(x.Vence, x.Desde, minutos)), ahora))
            return Fallo(QrVencido, ErrorType.Conflict);

        var porVerificar = (await PorVerificar(ids).Select(x => new { x.EnvioId, x.EnvioEquipoId }).ToListAsync(ct))
            .ToLookup(x => x.EnvioId, x => x.EnvioEquipoId);
        var confirmaciones = await db.EventosCustodia.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Tipo == TiposEventoCustodia.RecepcionTransportacion)
            .Select(x => new Confirmacion(x.EnvioId, x.UsuarioId, x.Observaciones, x.Fecha))
            .ToListAsync(ct);
        var esperado = request.Via == ViaRecepcionSedeEnum.EnNombreDelChofer
            ? EstadoEnvioCodigos.EnTransito
            : EstadoEnvioCodigos.PendienteRecepcionTransportacion;

        // Todo o nada: se revisa el lote entero antes de tocar nada, y el mensaje dice cuál falló.
        foreach (var pedido in request.Envios)
        {
            envios.TryGetValue(pedido.EnvioId, out var envio);
            asignaciones.TryGetValue(pedido.EnvioId, out var asignacion);
            var nombre = envio?.NumeroEnvio ?? $"#{pedido.EnvioId}";
            string Mensaje(string motivo) => $"El envío {nombre} no puede recibirse: {motivo}.";

            if (envio is null || envio.Direccion != DireccionEnvioEnum.HaciaTecnologia)
                return Fallo(Mensaje(NoVieneALaSede), ErrorType.Conflict);
            var estado = envio.EstadoEnvio.Codigo;
            if (estado != esperado || asignacion is null)
            {
                // Otro de Transportación se adelantó: se dice quién, no "no está por confirmar".
                var confirmo = confirmaciones.Where(x => x.EnvioId == envio.EnvioId).MaxBy(x => x.Fecha);
                if (confirmo is not null && estado is not (EstadoEnvioCodigos.EnTransito or EstadoEnvioCodigos.PendienteRecepcionTransportacion))
                    return Fallo(YaLoConfirmo(nombre, await QuienConfirmoAsync(confirmo, ct)), ErrorType.Conflict);
                var motivo = request.Via == ViaRecepcionSedeEnum.EnNombreDelChofer
                    ? (estado == EstadoEnvioCodigos.PendienteRecepcionTransportacion && asignacion is not null ? YaMarcadoPorElChofer : NoEnTransitoConChofer)
                    : estado == EstadoEnvioCodigos.EnTransito && asignacion is not null ? SinMarcarPorElChofer
                    : NoPorConfirmar;
                return Fallo(Mensaje(motivo), ErrorType.Conflict);
            }
            if (request.Via == ViaRecepcionSedeEnum.Qr && asignacion.TokenEntregaSede != request.Token)
                return Fallo($"El envío {nombre} no es de la entrega de ese QR.", ErrorType.Validation);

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
        var recibidos = new List<string>();
        // Los lotes (tokens) de lo que se confirma, antes de borrarlos de las filas confirmadas.
        var tokensDelLote = request.Envios
            .Select(x => asignaciones[x.EnvioId].TokenEntregaSede)
            .OfType<Guid>()
            .Distinct()
            .ToList();
        foreach (var pedido in request.Envios)
        {
            var envio = envios[pedido.EnvioId];
            var asignacion = asignaciones[pedido.EnvioId];
            var chofer = asignacion.ChoferInterno.NombreCompleto;
            var observacion = PrefijoObservacion + quienRecibe + request.Via switch
            {
                ViaRecepcionSedeEnum.Qr => " (con QR).",
                ViaRecepcionSedeEnum.Bandeja => " (desde la bandeja).",
                _ => $" (en nombre del chofer {chofer}: {porQue})."
            };

            var paso = await maquina.AplicarAsync(envio, EstadoEnvioCodigos.RecibidoPorTransportacion, usuarioId, fecha, observacion, ct);
            if (paso.IsFailure)
            {
                db.ChangeTracker.Clear();
                return Fallo(paso.Error!, paso.ErrorType);
            }
            // Se toca el envío (como RecepcionService.TocarEnvio; AplicarAsync ya lo hace, se deja
            // explícito): otra confirmación a la vez cambia su RowVersion y choca al guardar.
            envio.FechaModificacion = fecha;
            envio.UsuarioModificacionId = usuarioId;

            // Recién aquí se cierra el tramo del chofer. FechaEntregaDestino solo se llena si el
            // chofer no marcó la entrega (en su nombre): si la marcó, dice cuándo lo dejó de verdad.
            asignacion.Resultado = ResultadoAsignacionChoferEnum.Finalizada;
            asignacion.Activa = false;
            asignacion.FechaFin = fecha;
            asignacion.FechaEntregaDestino ??= fecha;
            asignacion.TokenEntregaSede = null;
            asignacion.CodigoEntregaSede = null;
            asignacion.FechaCodigoEntregaSede = null;
            asignacion.VenceCodigoEntregaSede = null;
            BorrarToma(asignacion);
            registro.Registrar(envio.EnvioId, TiposEventoCustodia.RecepcionTransportacion, usuarioId, fecha,
                asignacion.AsignacionChoferId, asignacion.ChoferInternoId, ubicacion, observacion);

            var problemas = pedido.Equipos.Where(x => x.Resultado != ResultadoRecogidaEquipoEnum.Recibido).ToList();
            foreach (var equipo in problemas)
                db.Incidencias.Add(IncidenciaDeRecepcion(envio.EnvioId, equipo, chofer, usuarioId, fecha));
            if (problemas.Count > 0)
                db.Notificaciones.Add(AvisosDeCustodia.ProblemaEnRecepcionSede(envio, chofer, ResumenProblemasEquipo.Texto(problemas), fecha));
            // Aunque falten todos: el envío sigue su camino con la incidencia. Trámite lo recoge (sin
            // equipos que verificar) y lo lleva a Tecnología, que lo cierra con incidencia.
            db.Notificaciones.Add(AvisosDeCustodia.DisponibleParaTramite(envio, fecha));
            recibidos.Add(envio.NumeroEnvio);
        }

        // La toma se borra en todo el lote, también en lo que queda pendiente ("No llegó, dejar
        // pendiente"): quien lo tomó ya terminó, y lo que queda vuelve a Esperando con el mismo
        // código. Arriba ya se rechazó si otra persona lo tenía tomado; aquí solo queda la toma
        // propia o una vencida.
        var confirmados = ids.ToHashSet();
        foreach (var token in tokensDelLote)
            foreach (var fila in await FilasDelLoteAsync(token, ct))
                if (!confirmados.Contains(fila.EnvioId)
                    && (fila.EscaneoSedePorUsuarioId == usuarioId || !TomaVigente(fila, minutos, ahora)))
                    BorrarToma(fila);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Otro de Transportación confirmó alguno entre la revisión y el guardado.
            db.ChangeTracker.Clear();
            return Fallo(await ChoqueAlGuardarAsync(ids, ct), ErrorType.Conflict);
        }
        return Result<RecibirEnSedeResponse>.Success(new RecibirEnSedeResponse(recibidos));
    }

    private static string YaLoConfirmo(string numeroEnvio, string quien) => $"El envío {numeroEnvio} ya lo confirmó {quien}.";

    /// <summary>
    /// Quién confirmó, según el último evento RECEPCION_TRANSPORTACION: su nombre en
    /// UsuariosReferencia o, si no está, el que quedó escrito en la observación.
    /// </summary>
    private Task<string> QuienConfirmoAsync(Confirmacion confirmacion, CancellationToken ct) =>
        QuienConfirmoAsync(db, confirmacion.UsuarioId, confirmacion.Observaciones, ct);

    /// <summary>
    /// Lo mismo, para quien no tiene el servicio a mano (el estado del QR que consulta el chofer).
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
            : "otra persona de Transportación";
    }

    private async Task<string> ChoqueAlGuardarAsync(List<int> ids, CancellationToken ct)
    {
        var ultima = await db.EventosCustodia.AsNoTracking()
            .Where(x => ids.Contains(x.EnvioId) && x.Tipo == TiposEventoCustodia.RecepcionTransportacion)
            .OrderByDescending(x => x.Fecha)
            .Select(x => new Confirmacion(x.EnvioId, x.UsuarioId, x.Observaciones, x.Fecha))
            .FirstOrDefaultAsync(ct);
        if (ultima is null) return CambioAlGuardar;
        var numero = await db.Envios.AsNoTracking().Where(x => x.EnvioId == ultima.EnvioId).Select(x => x.NumeroEnvio).FirstAsync(ct);
        return YaLoConfirmo(numero, await QuienConfirmoAsync(ultima, ct));
    }

    /// <remarks>
    /// Del equipo y no del tramo: CK_Incidencias_UnSoloAlcance no admite las dos cosas. Que la
    /// cadena se rompió en el tramo del chofer lo dicen la descripción y el evento de la recepción,
    /// que lleva su asignación. El comentario se guarda recortado, igual que lo mide el validador.
    /// </remarks>
    private static Incidencia IncidenciaDeRecepcion(int envioId, EquipoRecogidoRequest equipo, string chofer, Guid usuarioId, DateTime fecha)
    {
        var (tipo, que) = equipo.Resultado switch
        {
            ResultadoRecogidaEquipoEnum.Falta => (TiposIncidencia.Faltante, "Falta"),
            ResultadoRecogidaEquipoEnum.Incompleto => (TiposIncidencia.Incompleto, "Incompleto"),
            _ => (TiposIncidencia.Dano, "Dañado")
        };
        return new Incidencia
        {
            EnvioId = envioId,
            EnvioEquipoId = equipo.EnvioEquipoId,
            Tipo = tipo,
            Descripcion = $"{que} al recibir en Transportación del chofer {chofer}: {equipo.Comentario!.Trim()}",
            FechaCreacion = fecha,
            UsuarioCreacionId = usuarioId
        };
    }

    private string NombreUsuario()
    {
        var nombre = (string.IsNullOrWhiteSpace(usuario.Name) ? usuario.Email : usuario.Name)?.Trim();
        if (string.IsNullOrWhiteSpace(nombre)) nombre = "Usuario de Transportación";
        return nombre.Length <= LargoNombre ? nombre : nombre[..LargoNombre];
    }

    private DateTime Ahora() => reloj.GetUtcNow().UtcDateTime;

    private sealed record LoteQr(DateTime? Desde, DateTime? Vence, Guid? UsuarioChofer, Guid? TomadoPor, string? NombreToma);

    private sealed record Confirmacion(int EnvioId, Guid? UsuarioId, string? Observaciones, DateTime Fecha);

    /// <summary>
    /// Los equipos que Transportación tiene que verificar: los que ya quedaron reportados como
    /// faltantes en un tramo anterior no se le piden (no los tiene nadie), como al chofer.
    /// </summary>
    private IQueryable<EnvioEquipo> PorVerificar(List<int> envioIds) => db.EnvioEquipos.AsNoTracking()
        .Where(x => envioIds.Contains(x.EnvioId)
            && !db.Incidencias.Any(i => i.EnvioEquipoId == x.EnvioEquipoId && i.Tipo == TiposIncidencia.Faltante));

    /// <summary>Solo Transportación, o Global (superadministrador) como en todo el sistema.</summary>
    private async Task<Result> VerificarPerfilAsync(CancellationToken ct)
    {
        if (usuario.UserId is null) return Result.Failure(SinUsuario, ErrorType.Unauthorized);
        var perfil = await alcance.ResolverPerfilAsync(ct);
        return perfil is PerfilAlcance.Transportacion or PerfilAlcance.Global
            ? Result.Success()
            : Result.Failure(SoloTransportacion, ErrorType.Forbidden);
    }

    /// <summary>
    /// Lo que el chofer dejó en la sede y Transportación aún no confirma: el chofer sigue a cargo
    /// (asignación activa y confirmada) y el envío espera en PENDIENTE_RECEPCION_TRANSPORTACION.
    /// </summary>
    private IQueryable<AsignacionChofer> PorConfirmar() => db.AsignacionesChofer.AsNoTracking()
        .Where(x => x.Activa && x.Resultado == ResultadoAsignacionChoferEnum.Confirmada
            && x.Envio.EstadoEnvio.Codigo == EstadoEnvioCodigos.PendienteRecepcionTransportacion);

    /// <summary>Las asignaciones agrupadas en lotes (un token por lote), del más viejo al más nuevo.</summary>
    /// <param name="conCodigo">
    /// Si la respuesta lleva el token y el código: solo cuando quien consulta ya los tiene (por token o
    /// por código). La bandeja no los da: el código lo muestra el chofer.
    /// </param>
    private async Task<List<LoteSedeResponse>> LotesAsync(IQueryable<AsignacionChofer> asignaciones, bool conCodigo, CancellationToken ct)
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
                Filial = x.Envio.UbicacionOrigen.Nombre,
                EntregadoEn = x.FechaEntregaDestino ?? x.FechaCodigoEntregaSede ?? x.FechaEntrega
            })
            .ToListAsync(ct);
        if (filas.Count == 0) return [];

        var equipos = await EquiposAsync([.. filas.Select(x => x.EnvioId)], ct);
        var minutos = await VigenciaCodigo.MinutosAsync(db, ParametrosSistemaCodigos.MinVencimientoCodigoSede, ct);
        var ahora = reloj.GetUtcNow().UtcDateTime;

        return filas
            .GroupBy(x => (x.TokenEntregaSede, x.ChoferInternoId))
            .Select(g =>
            {
                // Todas las del lote comparten el vencimiento; el más próximo, por si alguna quedara distinta.
                var vence = g.Min(x => VigenciaCodigo.Vence(x.VenceCodigoEntregaSede, x.FechaCodigoEntregaSede, minutos));
                var vencido = !VigenciaCodigo.Vigente(vence, ahora);
                var envios = g.OrderBy(x => x.NumeroEnvio)
                    .Select(x => new EnvioSedeResponse(x.EnvioId, x.NumeroEnvio, x.Filial, x.EntregadoEn, [.. equipos[x.EnvioId]]))
                    .ToList();
                // Quién lo tomó (QR de un solo uso): todas las filas del lote lo dicen a la vez.
                // Vencido el código, la toma terminó: se ignora.
                var toma = vencido ? null : g.FirstOrDefault(x => x.EscaneoSedePorUsuarioId is not null);
                return new LoteSedeResponse(
                    conCodigo ? g.Key.TokenEntregaSede : null,
                    conCodigo ? g.Select(x => x.CodigoEntregaSede).FirstOrDefault(x => x is not null) : null,
                    g.First().Chofer, g.Min(x => x.EntregadoEn), vencido, envios,
                    g.Key.TokenEntregaSede is not null,
                    toma?.NombreEscaneoSede, toma?.FechaEscaneoSede);
            })
            .OrderBy(x => x.EntregadoEn).ThenBy(x => x.Chofer)
            .ToList();
    }

    /// <summary>Los equipos de cada envío por verificar: Transportación informa cada uno al confirmar.</summary>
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
}
