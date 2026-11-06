namespace SistemaEnvios.Tests.Services.Custodia;

/// <summary>Reloj que solo avanza cuando la prueba lo dice.</summary>
internal sealed class RelojDePrueba(DateTime inicio) : TimeProvider
{
    public DateTime Ahora { get; private set; } = DateTime.SpecifyKind(inicio, DateTimeKind.Utc);

    public void Avanzar(TimeSpan tiempo) => Ahora += tiempo;

    public override DateTimeOffset GetUtcNow() => new(Ahora, TimeSpan.Zero);
}
