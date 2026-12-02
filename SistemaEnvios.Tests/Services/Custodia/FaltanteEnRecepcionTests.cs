using Microsoft.EntityFrameworkCore;
using SistemaEnvios.Application.Common;
using SistemaEnvios.Application.DTOs.Common;
using SistemaEnvios.Application.DTOs.Tramite;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Validators.Envios;
using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories.Envios;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Tests.Security;

namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>
/// Un equipo que el chofer nuevo reportó como faltante en un cambio de chofer llega a la
/// recepción del destino. La pantalla los marcaba todos "Conforme" por defecto: un clic lo daba
/// por recibido y lo movía al destino, borrando que se perdió en el camino.
/// </summary>
public sealed class FaltanteEnRecepcionTests
{
    [Fact]
    public async Task ListaDeEquipos_MarcaElReportadoComoFaltante()
    {
        var (db, e, envio, faltante, _) = await EscenarioAsync();

        var r = await Equipos(db).ListarPorEnvioAsync(envio.EnvioId, new ParametrosPaginaSimple());

        Assert.True(r.IsSuccess, r.Error);
        Assert.True(r.Value!.Items.Single(x => x.EnvioEquipoId == faltante.EnvioEquipoId).ReportadoFaltante);
        Assert.False(r.Value.Items.Single(x => x.EnvioEquipoId != faltante.EnvioEquipoId).ReportadoFaltante);
        await db.DisposeAsync();
    }

    /// <summary>
    /// En «Recibir envíos» el faltante ni se pide: nadie lo tiene. Mandarlo es un error, y la
    /// recepción lo anota sola como que no llegó (no se puede dar por recibido de un clic).
    /// </summary>
    [Fact]
    public async Task ReportadoFaltante_NoSePide_YQuedaComoQueNoLlego()
    {
        var (db, _, envio, faltante, otro) = await EscenarioAsync();
        var servicio = RecepcionFilialDePrueba.Servicio(db, Filial());

        var conElFaltante = await servicio.RecibirAsync(RecepcionFilialDePrueba.Pedido(ViaRecepcionFilialEnum.SinQr, null,
            RecepcionFilialDePrueba.Motivo, new RecogerEnvioRequest
            {
                EnvioId = envio.EnvioId,
                Equipos =
                [
                    new EquipoRecogidoRequest { EnvioEquipoId = faltante.EnvioEquipoId, Resultado = ResultadoRecogidaEquipoEnum.Recibido },
                    new EquipoRecogidoRequest { EnvioEquipoId = otro.EnvioEquipoId, Resultado = ResultadoRecogidaEquipoEnum.Recibido }
                ]
            }), RecepcionFilialDePrueba.Telefono);
        var r = await RecepcionFilialDePrueba.RecibirSinQrAsync(db, envio.EnvioId, usuario: Filial());

        Assert.Equal(ErrorType.Validation, conElFaltante.ErrorType);
        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var fila = await db.RecepcionEquipos.SingleAsync(x => x.EnvioEquipoId == faltante.EnvioEquipoId);
        Assert.Equal(EstadoRecepcionEquipoEnum.VerificadoConIncidencia, fila.EstadoRecepcionEquipo);
        Assert.Equal("No llegó: se reportó como faltante en el camino.", fila.Observaciones);
        Assert.Equal(EstadoEnvioCodigos.RecibidoEnFilialConIncidencia,
            (await db.Envios.Include(x => x.EstadoEnvio).SingleAsync(x => x.EnvioId == envio.EnvioId)).EstadoEnvio.Codigo);
        await db.DisposeAsync();
    }

    [Fact]
    public async Task Completar_ElFaltanteConIncidencia_NoSeMueveAlDestino()
    {
        var (db, _, envio, faltante, otro) = await EscenarioAsync();

        var r = await RecepcionFilialDePrueba.RecibirSinQrAsync(db, envio.EnvioId, usuario: Filial());

        Assert.True(r.IsSuccess, r.Error);
        db.ChangeTracker.Clear();
        var equipos = await db.EnvioEquipos.Include(x => x.Equipo).Where(x => x.EnvioId == envio.EnvioId).ToListAsync();
        Assert.Equal(envio.UbicacionOrigenId, equipos.Single(x => x.EnvioEquipoId == faltante.EnvioEquipoId).Equipo.UbicacionActualId);
        Assert.Equal(envio.UbicacionDestinoId, equipos.Single(x => x.EnvioEquipoId == otro.EnvioEquipoId).Equipo.UbicacionActualId);
        await db.DisposeAsync();
    }

    /// <summary>Vuelta a la filial, esperando su recepción, con un equipo reportado como faltante.</summary>
    private static async Task<(SistemaEnviosDbContext, EscenarioCustodia, Envio, EnvioEquipo, EnvioEquipo)> EscenarioAsync()
    {
        var db = EscenarioCustodia.CrearContexto();
        var e = await EscenarioCustodia.CrearAsync(db);
        var envio = await e.EnvioAsync(EstadoEnvioCodigos.PendienteRecepcionFilial, DireccionEnvioEnum.HaciaFilial, equipos: 2);
        var lineas = await db.EnvioEquipos.Where(x => x.EnvioId == envio.EnvioId).OrderBy(x => x.EnvioEquipoId).ToListAsync();
        db.Incidencias.Add(new Incidencia
        {
            EnvioId = envio.EnvioId, EnvioEquipoId = lineas[0].EnvioEquipoId, Tipo = TiposIncidencia.Faltante,
            Descripcion = "Faltante detectado en el cambio de chofer.", FechaCreacion = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return (db, e, envio, lineas[0], lineas[1]);
    }

    private static IUserContext Filial() =>
        FakeUserContext.ConRoles(EscenarioCustodia.UsuarioFilial, "Administrador de Filial",
            EscenarioCustodia.FilialExternaId, "Administrador de Filial");

    private static EnvioEquipoService Equipos(SistemaEnviosDbContext db)
    {
        var u = Filial();
        return new EnvioEquipoService(
            new EnvioEquipoRepository(db), new UnitOfWork(db),
            new AgregarEquipoEnvioRequestValidator(), new ActualizarEnvioEquipoRequestValidator(),
            db, u, AlcanceDePrueba.Crear(db, u),
            new CasoEquipoService(db, new UnitOfWork(db), u, AlcanceDePrueba.Crear(db, u)),
            ValidadorTicketDePrueba.QueAcepta());
    }
}
