using SistemaEnvios.Domain.Constants;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Domain.Enums;
using SistemaEnvios.Infrastructure.Services.Dashboard;

namespace SistemaEnvios.Tests.Services;

/// <summary>
/// Las pestañas y el selector del Dashboard general: antes guardaban la opción y la pantalla no
/// la usaba. Solo achican lo que el alcance ya deja ver.
/// </summary>
public sealed class FiltroTableroTests
{
    private static readonly Guid Yo = Guid.NewGuid();
    private static readonly Guid Otro = Guid.NewGuid();

    private static Envio Envio(int id, Guid solicitante, DireccionEnvioEnum direccion, string estado,
        bool conIncidencia = false, bool conChofer = false) => new()
    {
        EnvioId = id,
        UsuarioSolicitanteId = solicitante,
        Direccion = direccion,
        EstadoEnvio = new EstadoEnvio { Codigo = estado },
        Incidencias = conIncidencia ? [new Incidencia { Descripcion = "x" }] : [],
        AsignacionesChofer = conChofer ? [new AsignacionChofer()] : [],
    };

    private static IQueryable<Envio> Envios() => new[]
    {
        Envio(1, Yo, DireccionEnvioEnum.HaciaTecnologia, EstadoEnvioCodigos.EnFilial),
        Envio(2, Otro, DireccionEnvioEnum.HaciaTecnologia, EstadoEnvioCodigos.EnTransito),
        Envio(3, Yo, DireccionEnvioEnum.HaciaFilial, EstadoEnvioCodigos.RecibidoEnFilial, conIncidencia: true, conChofer: true),
        Envio(4, Otro, DireccionEnvioEnum.HaciaFilial, EstadoEnvioCodigos.EnPreparacionTecnologia),
    }.AsQueryable();

    private static int[] Ids(string? vista, string? modulo, Guid? usuario) =>
        [.. FiltroTablero.Aplicar(Envios(), vista, modulo, usuario).Select(x => x.EnvioId).OrderBy(x => x)];

    [Fact]
    public void SinVistaNiModulo_DejaTodoLoDelAlcance() =>
        Assert.Equal([1, 2, 3, 4], Ids(null, null, Yo));

    [Fact]
    public void VistaPersonal_DejaSoloLosQueSolicitoElUsuario() =>
        Assert.Equal([1, 3], Ids("personal", null, Yo));

    [Fact]
    public void VistaPersonalSinUsuario_NoDejaNada() =>
        Assert.Empty(Ids("personal", null, null));

    [Fact]
    public void ModuloTecnologia_DejaLosQueVanHaciaTecnologia() =>
        Assert.Equal([1, 2], Ids(null, "tecnologia", Yo));

    [Fact]
    public void ModuloTransportes_DejaLosQuePasaronPorTransportacion() =>
        Assert.Equal([2, 3], Ids(null, "transportes", Yo));

    [Fact]
    public void ModuloIncidencias_DejaLosQueTienenIncidencia() =>
        Assert.Equal([3], Ids(null, "incidencias", Yo));

    [Fact]
    public void VistaYModuloSeCombinan() =>
        Assert.Equal([1], Ids("personal", "tecnologia", Yo));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("otro")]
    [InlineData("equipos")]
    public void ModuloDesconocidoOEquipos_NoFiltraEnvios(string? modulo) =>
        Assert.Equal([1, 2, 3, 4], Ids(null, modulo, Yo));
}
