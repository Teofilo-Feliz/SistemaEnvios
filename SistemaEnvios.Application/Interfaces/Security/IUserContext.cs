namespace SistemaEnvios.Application.Interfaces.Security;

public interface IUserContext
{
    bool IsAuthenticated { get; }
    Guid? UserId { get; }
    string? Subject { get; }
    string? Email { get; }
    string? Name { get; }
    string? Position { get; }

    /// <summary>
    /// Código de empleado (claim <c>code</c>), tal como viene del token. Sin normalizar: quien lo
    /// use lo pasa por <c>CodigoEmpleado.Normalizar</c>.
    /// </summary>
    string? EmployeeCode { get; }
    string? Affiliate { get; }
    int? AffiliateId { get; }
    IReadOnlyCollection<string> Roles { get; }
    IReadOnlyCollection<string> Permissions { get; }
}
