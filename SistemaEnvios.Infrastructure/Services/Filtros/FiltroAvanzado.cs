using System.Linq.Expressions;
using System.Text.Json;
using SistemaEnvios.Application.Common;

namespace SistemaEnvios.Infrastructure.Services.Filtros;

/// <summary>
/// Traduce el filtro avanzado de las pantallas de listado (reglas, reglas globales y grupos con
/// Y/O) a una condición que se ejecuta en la base de datos. Cada listado declara sus campos.
/// </summary>
/// <remarks>
/// Antes el navegador solo mandaba las reglas "es" del primer nivel y el resto se ignoraba en
/// silencio: "no es", "contiene", los grupos o el "O" devolvían la lista completa como si
/// hubieran filtrado. Los campos y operadores son una lista cerrada: nada de lo que llega se usa
/// como nombre de columna, así que el filtro no abre la puerta a consultar otra cosa.
///
/// Forma (JSON):
/// <code>
/// { "logic": "AND", "rules": [
///   { "type": "rule",   "logic": "AND", "field": "estadoEnvioId", "operator": "equals", "value": "3" },
///   { "type": "global", "logic": "OR",  "operator": "contains", "value": "azua" },
///   { "type": "group",  "logic": "OR",  "rules": [ ... ] } ] }
/// </code>
/// En el primer nivel cada regla trae su propio Y/O con la anterior; el Y pesa más que el O, como
/// en cualquier consulta ("A Y B O C" es "(A Y B) O C"). Un grupo se une con Y a lo anterior y su
/// "logic" es el que combina sus reglas por dentro.
/// </remarks>
public sealed class FiltroAvanzado<T>
{
    private const int ProfundidadMaxima = 4;
    private const int ReglasMaximas = 25;
    private const int LargoMaximoValor = 200;
    private const int LargoMaximoFiltro = 4_000;

    private readonly Dictionary<string, Func<string, string, Expression<Func<T, bool>>>> campos = new(StringComparer.Ordinal);
    private readonly List<Expression<Func<T, string?>>> camposGlobales = [];

    /// <summary>Texto: es, no es, contiene, no contiene, empieza por, termina en, vacío, no vacío.</summary>
    public FiltroAvanzado<T> Texto(string clave, Expression<Func<T, string?>> selector)
    {
        campos[clave] = (operador, valor) => Componer(selector, CondicionTexto(operador, valor));
        return this;
    }

    /// <summary>Lista de opciones por identificador: es / no es. Un null no "es" ninguna opción.</summary>
    public FiltroAvanzado<T> Seleccion(string clave, Expression<Func<T, int?>> selector) =>
        Personalizado(clave, (operador, valor) =>
        {
            var v = Entero(valor);
            var es = Componer(selector, n => n == v);
            return operador switch
            {
                "equals" => es,
                "notEquals" => Negar(es),
                _ => throw OperadorInvalido()
            };
        });

    /// <summary>Número: =, !=, &gt;, &gt;=, &lt;, &lt;=.</summary>
    public FiltroAvanzado<T> Numero(string clave, Expression<Func<T, int>> selector)
    {
        campos[clave] = (operador, valor) =>
        {
            var v = Entero(valor);
            Expression<Func<int, bool>> condicion = operador switch
            {
                "equals" => n => n == v,
                "notEquals" => n => n != v,
                "greaterThan" => n => n > v,
                "greaterOrEqual" => n => n >= v,
                "lessThan" => n => n < v,
                "lessOrEqual" => n => n <= v,
                _ => throw OperadorInvalido()
            };
            return Componer(selector, condicion);
        };
        return this;
    }

    /// <summary>Un campo cuyo significado no es una columna sola. Recibe operador y valor.</summary>
    public FiltroAvanzado<T> Personalizado(string clave, Func<string, string, Expression<Func<T, bool>>> condicion)
    {
        campos[clave] = condicion;
        return this;
    }

    /// <summary>
    /// Dónde busca la regla global ("buscar en todos los campos"): lo que el usuario ve en la
    /// fila, por nombre y no por identificador.
    /// </summary>
    public FiltroAvanzado<T> Global(params Expression<Func<T, string?>>[] selectores)
    {
        camposGlobales.AddRange(selectores);
        return this;
    }

    public Result<Expression<Func<T, bool>>?> Construir(string? filtro)
    {
        if (string.IsNullOrWhiteSpace(filtro))
            return Result<Expression<Func<T, bool>>?>.Success(null);
        if (filtro.Length > LargoMaximoFiltro)
            return Invalido("El filtro es demasiado grande.");

        JsonDocument documento;
        try { documento = JsonDocument.Parse(filtro); }
        catch (JsonException) { return Invalido("El filtro no tiene un formato válido."); }

        using (documento)
        {
            try
            {
                var contador = 0;
                return Result<Expression<Func<T, bool>>?>.Success(Raiz(documento.RootElement, ref contador));
            }
            catch (FiltroInvalidoException ex)
            {
                return Invalido(ex.Message);
            }
        }
    }

    private static Result<Expression<Func<T, bool>>?> Invalido(string mensaje) =>
        Result<Expression<Func<T, bool>>?>.Failure(mensaje, ErrorType.Validation);

    private Expression<Func<T, bool>>? Raiz(JsonElement raiz, ref int contador)
    {
        // Y antes que O: se cortan tramos en cada O y cada tramo se une con Y.
        var tramos = new List<List<Expression<Func<T, bool>>>> { new() };
        foreach (var regla in Reglas(raiz))
        {
            var condicion = Nodo(regla, 1, ref contador);
            if (condicion is null) continue;
            var esGrupo = Texto(regla, "type") == "group";
            if (!esGrupo && EsO(Texto(regla, "logic")) && tramos[^1].Count > 0)
                tramos.Add([]);
            tramos[^1].Add(condicion);
        }
        var partes = tramos.Where(x => x.Count > 0).Select(x => Unir(x, Expression.AndAlso)).ToList();
        return partes.Count == 0 ? null : Unir(partes, Expression.OrElse);
    }

    private Expression<Func<T, bool>>? Grupo(JsonElement grupo, int profundidad, ref int contador)
    {
        if (profundidad > ProfundidadMaxima)
            throw new FiltroInvalidoException("El filtro tiene demasiados grupos anidados.");
        var condiciones = new List<Expression<Func<T, bool>>>();
        foreach (var regla in Reglas(grupo))
            if (Nodo(regla, profundidad + 1, ref contador) is { } condicion)
                condiciones.Add(condicion);
        if (condiciones.Count == 0) return null;
        return Unir(condiciones, EsO(Texto(grupo, "logic")) ? Expression.OrElse : Expression.AndAlso);
    }

    private Expression<Func<T, bool>>? Nodo(JsonElement nodo, int profundidad, ref int contador)
    {
        if (nodo.ValueKind != JsonValueKind.Object)
            throw new FiltroInvalidoException("El filtro no tiene un formato válido.");
        if (++contador > ReglasMaximas)
            throw new FiltroInvalidoException($"El filtro admite hasta {ReglasMaximas} reglas.");

        var operador = Texto(nodo, "operator") ?? "equals";
        var valor = (Texto(nodo, "value") ?? string.Empty).Trim();
        if (valor.Length > LargoMaximoValor)
            throw new FiltroInvalidoException($"Cada valor del filtro admite hasta {LargoMaximoValor} caracteres.");

        return Texto(nodo, "type") switch
        {
            "group" => Grupo(nodo, profundidad, ref contador),
            "global" => valor.Length == 0 ? null : CondicionGlobal(operador, valor),
            _ => Regla(Texto(nodo, "field"), operador, valor)
        };
    }

    /// <summary>
    /// Una regla sin valor no filtra (salvo "vacío" / "no vacío"): es la fila que la pantalla
    /// pone por defecto y nadie llenó.
    /// </summary>
    private Expression<Func<T, bool>>? Regla(string? campo, string operador, string valor)
    {
        if (valor.Length == 0 && operador is not ("empty" or "notEmpty")) return null;
        if (campo is null || !campos.TryGetValue(campo, out var condicion))
            throw new FiltroInvalidoException("El filtro usa un campo que no existe.");
        return condicion(operador, valor);
    }

    private Expression<Func<T, bool>> CondicionGlobal(string operador, string valor)
    {
        if (operador is not ("contains" or "equals")) throw OperadorInvalido();
        if (camposGlobales.Count == 0)
            throw new FiltroInvalidoException("Este listado no admite la búsqueda global.");
        var condicion = CondicionTexto(operador, valor);
        return Unir([.. camposGlobales.Select(s => Componer(s, condicion))], Expression.OrElse);
    }

    private static Expression<Func<string?, bool>> CondicionTexto(string operador, string v) => operador switch
    {
        "equals" => s => s == v,
        "notEquals" => s => s == null || s != v,
        "contains" => s => s != null && s.Contains(v),
        "notContains" => s => s == null || !s.Contains(v),
        "startsWith" => s => s != null && s.StartsWith(v),
        "endsWith" => s => s != null && s.EndsWith(v),
        "empty" => s => s == null || s == "",
        "notEmpty" => s => s != null && s != "",
        _ => throw OperadorInvalido()
    };

    private static int Entero(string valor) =>
        int.TryParse(valor, out var numero)
            ? numero
            : throw new FiltroInvalidoException($"\"{valor}\" no es un valor válido para ese campo.");

    private static FiltroInvalidoException OperadorInvalido() =>
        new("El filtro usa un operador que no aplica a ese campo.");

    private static IEnumerable<JsonElement> Reglas(JsonElement grupo) =>
        grupo.ValueKind == JsonValueKind.Object
        && grupo.TryGetProperty("rules", out var reglas)
        && reglas.ValueKind == JsonValueKind.Array
            ? reglas.EnumerateArray()
            : throw new FiltroInvalidoException("El filtro no tiene un formato válido.");

    private static string? Texto(JsonElement nodo, string propiedad) =>
        nodo.TryGetProperty(propiedad, out var valor)
            ? valor.ValueKind switch
            {
                JsonValueKind.String => valor.GetString(),
                JsonValueKind.Number => valor.GetRawText(),
                JsonValueKind.Null => null,
                _ => throw new FiltroInvalidoException("El filtro no tiene un formato válido.")
            }
            : null;

    private static bool EsO(string? logica) => string.Equals(logica, "OR", StringComparison.OrdinalIgnoreCase);

    /// <summary>Aplica una condición sobre un valor (string, int…) al valor que saca el selector.</summary>
    private static Expression<Func<T, bool>> Componer<TValor>(
        Expression<Func<T, TValor>> selector, Expression<Func<TValor, bool>> condicion)
    {
        var cuerpo = new CambiarParametro(condicion.Parameters[0], selector.Body).Visit(condicion.Body);
        return Expression.Lambda<Func<T, bool>>(cuerpo, selector.Parameters);
    }

    // Las condiciones se escriben como lambdas sueltas, cada una con su propio parámetro; para
    // unirlas hay que reescribirlas sobre uno solo, o EF no las puede traducir.
    private static Expression<Func<T, bool>> Unir(
        IReadOnlyList<Expression<Func<T, bool>>> condiciones,
        Func<Expression, Expression, BinaryExpression> union)
    {
        if (condiciones.Count == 1) return condiciones[0];
        var parametro = Expression.Parameter(typeof(T), "x");
        var cuerpo = condiciones
            .Select(c => new CambiarParametro(c.Parameters[0], parametro).Visit(c.Body))
            .Aggregate((a, b) => union(a, b));
        return Expression.Lambda<Func<T, bool>>(cuerpo, parametro);
    }

    private static Expression<Func<T, bool>> Negar(Expression<Func<T, bool>> condicion) =>
        Expression.Lambda<Func<T, bool>>(Expression.Not(condicion.Body), condicion.Parameters);

    private sealed class CambiarParametro(ParameterExpression anterior, Expression nuevo) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == anterior ? nuevo : node;
    }


}

/// <summary>
/// Un filtro que no se puede aplicar. Se responde como error de validación: ignorarlo devolvería
/// la lista completa como si hubiera filtrado. Los campos personalizados también la lanzan.
/// </summary>
public sealed class FiltroInvalidoException(string mensaje) : Exception(mensaje)
{
    public static FiltroInvalidoException OperadorNoAplica() => new("El filtro usa un operador que no aplica a ese campo.");
    public static FiltroInvalidoException ValorNoValido(string valor) => new($"\"{valor}\" no es un valor válido para ese campo.");
}
