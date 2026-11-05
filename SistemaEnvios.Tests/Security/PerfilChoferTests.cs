using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Application.Security;
using SistemaEnvios.Domain.Constants;

namespace SistemaEnvios.Tests.Security;

/// <summary>
/// El chofer es el perfil más acotado del sistema: solo ve los envíos asignados a él. Conceder
/// el rol de chofer a quien ya tenía otro nunca puede quitarle alcance.
/// </summary>
public sealed class PerfilChoferTests
{
    [Fact]
    public void Chofer_EsElDeMenorPrecedencia() =>
        Assert.Equal(PerfilAlcance.Filial, new[] { PerfilAlcance.Chofer, PerfilAlcance.Filial }.DeMayorAlcance());

    [Fact]
    public void Chofer_NoEsTecnologia() => Assert.False(PerfilAlcance.Chofer.EsTecnologia());

    [Fact]
    public void Chofer_ValeCinco() => Assert.Equal(5, (int)PerfilAlcance.Chofer);

    [Fact]
    public void EtapasTransportacion_IncluyenLasDeCustodiaDelChofer()
    {
        Assert.Contains(EstadoEnvioCodigos.EntregadoAChofer, EstadoEnvioCodigos.EtapasTransportacion);
        Assert.Contains(EstadoEnvioCodigos.RecibidoPorChofer, EstadoEnvioCodigos.EtapasTransportacion);
        Assert.Contains(EstadoEnvioCodigos.PendienteRecepcionFilial, EstadoEnvioCodigos.EtapasTransportacion);
    }

    [Fact]
    public void PermisosNuevos_TienenSuNombre()
    {
        Assert.Equal("transportes.chofer", PermissionNames.TransportesChofer);
        Assert.Equal("parametros.administrar", PermissionNames.ParametrosAdministrar);
    }

    [Fact]
    public void UsuarioSistema_EsFijo() =>
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-00000000c0de"), UsuarioSistema.Id);
}
