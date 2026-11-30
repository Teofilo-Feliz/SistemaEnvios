using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.DTOs.Common;
using FluentValidation;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Incidencias;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure.Services.Incidencias;

public sealed class IncidenciaService : IIncidenciaService
{
    private readonly SistemaEnviosDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<CrearIncidenciaRequest> _validator;
    private readonly IUserContext _userContext;
    private readonly IAlcanceEnvios _alcance;

    public IncidenciaService(
        SistemaEnviosDbContext db,
        IUnitOfWork unitOfWork,
        IValidator<CrearIncidenciaRequest> validator,
        IUserContext userContext,
        IAlcanceEnvios alcance)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _validator = validator;
        _userContext = userContext;
        _alcance = alcance;
    }

    public async Task<Result<int>> RegistrarAsync(CrearIncidenciaRequest request, CancellationToken cancellationToken = default)
    {
        var validation = await _validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<int>.Failure(validation.ToErrorMessage(), ErrorType.Validation);
        }

        if (_userContext.UserId is not Guid usuarioId)
            return Result<int>.Failure("No fue posible identificar al usuario autenticado.", ErrorType.Unauthorized);

        var envio = await _db.Envios
            .Include(x => x.EstadoEnvio)
            .FirstOrDefaultAsync(x => x.EnvioId == request.EnvioId, cancellationToken);

        if (envio is null)
        {
            return Result<int>.Failure("El envío no existe.", ErrorType.NotFound);
        }

        var enAlcanceEnvio = await _alcance.VerificarAsync(envio.EnvioId, cancellationToken);
        if (enAlcanceEnvio.IsFailure) return Result<int>.Failure(enAlcanceEnvio.Error!, enAlcanceEnvio.ErrorType);
        // Transportación ve, solo para consulta, lo que Trámite recogió con faltantes: ya no es de su tramo.
        if (await _alcance.ResolverPerfilAsync(cancellationToken) == PerfilAlcance.Transportacion
            && !EstadoEnvioCodigos.EtapasTransportacion.Contains(envio.EstadoEnvio.Codigo))
            return Result<int>.Failure("El envío ya salió del tramo de Transportación: solo puede consultarlo.", ErrorType.Forbidden);

        if (envio.EstadoEnvio.EsFinal)
            return Result<int>.Failure("El envío está finalizado y no admite nuevas incidencias.", ErrorType.Conflict);

        if (request.EnvioEquipoId.HasValue)
        {
            var equipoPerteneceAlEnvio = await _db.EnvioEquipos.AnyAsync(
                x => x.EnvioEquipoId == request.EnvioEquipoId && x.EnvioId == request.EnvioId,
                cancellationToken);

            if (!equipoPerteneceAlEnvio)
            {
                return Result<int>.Failure("El equipo no pertenece al envío.", ErrorType.Validation);
            }
        }

        // La de un equipo exige un tipo activo "por equipo"; la general puede ir sin tipo, pero si lo
        // trae tiene que estar activo en el catálogo.
        string? tipo = null;
        if (request.EnvioEquipoId.HasValue || !string.IsNullOrWhiteSpace(request.Tipo))
        {
            var ambito = request.EnvioEquipoId.HasValue ? AmbitosIncidencia.Equipo : null;
            var catalogo = await CatalogoTiposIncidencia.BuscarActivoAsync(_db, request.Tipo, ambito, cancellationToken);
            if (catalogo is null)
                return Result<int>.Failure(
                    request.EnvioEquipoId.HasValue
                        ? "Seleccione el tipo de incidencia del equipo."
                        : "El tipo de incidencia no existe o está inactivo.",
                    ErrorType.Validation);
            tipo = catalogo.Codigo;
        }

        if (request.TransporteId.HasValue)
        {
            var transportePerteneceAlEnvio = await _db.Transportes.AnyAsync(
                x => x.TransporteId == request.TransporteId && x.EnvioId == request.EnvioId,
                cancellationToken);

            if (!transportePerteneceAlEnvio)
            {
                return Result<int>.Failure("El transporte no pertenece al envío.", ErrorType.Validation);
            }
        }

        var incidencia = new Incidencia
        {
            EnvioId = request.EnvioId,
            EnvioEquipoId = request.EnvioEquipoId,
            TransporteId = request.TransporteId,
            Tipo = tipo,
            Descripcion = request.Descripcion.Trim(),
            UsuarioCreacionId = usuarioId,
            FechaCreacion = DateTime.UtcNow
        };

        _db.Incidencias.Add(incidencia);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<int>.Success(incidencia.IncidenciaId);
    }

    public async Task<Result<IncidenciaResponse>> ObtenerAsync(int incidenciaId, CancellationToken cancellationToken = default)
    {
        var incidencia = await _db.Incidencias.AsNoTracking().Where(x => x.IncidenciaId == incidenciaId)
            .Select(x => new IncidenciaResponse(x.IncidenciaId, x.EnvioId, x.EnvioEquipoId, x.TransporteId,
                x.Descripcion, x.FechaCreacion, x.UsuarioCreacionId, x.Tipo)).FirstOrDefaultAsync(cancellationToken);
        return incidencia is null ? Result<IncidenciaResponse>.Failure("La incidencia no existe.", ErrorType.NotFound) : Result<IncidenciaResponse>.Success(incidencia);
    }

    public async Task<Result<PaginaResponse<IncidenciaResponse>>> ListarPorEnvioAsync(int envioId, ParametrosPaginaSimple request, CancellationToken cancellationToken = default)
    {
        if (!await _db.Envios.AnyAsync(x => x.EnvioId == envioId, cancellationToken))
            return Result<PaginaResponse<IncidenciaResponse>>.Failure("El envío no existe.", ErrorType.NotFound);

        var enAlcance = await _alcance.VerificarAsync(envioId, cancellationToken);
        if (enAlcance.IsFailure) return Result<PaginaResponse<IncidenciaResponse>>.Failure(enAlcance.Error!, enAlcance.ErrorType);

        var pagina = await _db.Incidencias.AsNoTracking().Where(x => x.EnvioId == envioId)
            .OrderByDescending(x => x.FechaCreacion).ThenByDescending(x => x.IncidenciaId)
            .PaginarAsync(request, x => new IncidenciaResponse(x.IncidenciaId, x.EnvioId, x.EnvioEquipoId, x.TransporteId,
                x.Descripcion, x.FechaCreacion, x.UsuarioCreacionId, x.Tipo), cancellationToken);
        return Result<PaginaResponse<IncidenciaResponse>>.Success(pagina);
    }

    /// <summary>
    /// El alcance se aplica sobre el envío al que cuelga la incidencia: reutiliza el mismo filtro
    /// de envíos, así una regla de alcance nueva no hay que copiarla aquí.
    /// </summary>
    public async Task<Result<PaginaResponse<IncidenciaListadoResponse>>> ListarAsync(ConsultarIncidenciasRequest request, CancellationToken cancellationToken = default)
    {
        var mapeada = await _alcance.VerificarFilialMapeadaAsync(cancellationToken);
        if (mapeada.IsFailure)
            return Result<PaginaResponse<IncidenciaListadoResponse>>.Failure(mapeada.Error!, mapeada.ErrorType);

        var enviosVisibles = await _alcance.FiltrarAsync(_db.Envios.AsNoTracking(), cancellationToken);
        var query = _db.Incidencias.AsNoTracking()
            .Where(x => enviosVisibles.Any(e => e.EnvioId == x.EnvioId));

        if (request.EnvioId.HasValue) query = query.Where(x => x.EnvioId == request.EnvioId);
        if (!string.IsNullOrWhiteSpace(request.Tipo))
        {
            var tipo = request.Tipo.Trim();
            query = query.Where(x => x.Tipo == tipo);
        }
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var termino = request.Search.Trim();
            query = query.Where(x => x.Descripcion.Contains(termino) || x.Envio.NumeroEnvio.Contains(termino));
        }

        var pagina = await query.OrderByDescending(x => x.FechaCreacion).ThenByDescending(x => x.IncidenciaId)
            .PaginarAsync(request, x => new IncidenciaListadoResponse(x.IncidenciaId, x.EnvioId, x.Envio.NumeroEnvio,
                x.EnvioEquipoId, x.TransporteId, x.Descripcion, x.FechaCreacion, x.UsuarioCreacionId, x.Tipo), cancellationToken);
        return Result<PaginaResponse<IncidenciaListadoResponse>>.Success(pagina);
    }
}
