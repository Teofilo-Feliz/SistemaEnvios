namespace SistemaEnvios.Api.Security;

/// <summary>
/// Cabeceras que le quitan al navegador el margen de tratar la respuesta como otra cosa: adivinar
/// el tipo de contenido, enmarcarla en una página ajena, cargar recursos desde ella, o mandar la
/// ruta consultada en el Referer hacia afuera.
/// </summary>
/// <remarks>
/// La política de contenido depende de QUÉ devuelve cada respuesta, no del proceso.
///
/// Mientras esto fue solo un API de JSON, "default-src 'none'" era exacto: una respuesta JSON no
/// carga nada, así que prohibirlo todo no rompe nada y cierra la puerta del todo. Al unificar el
/// contenedor, este mismo proceso pasó a servir también el SPA desde wwwroot, y esa cabecera se
/// aplicó al index.html: el navegador descargaba la página y se negaba a ejecutar su propio
/// bundle. El resultado era una pantalla en blanco, sin fallo en ninguna capa —el HTML llegaba
/// con 200, los assets con 200— y con el motivo escrito solo en la consola del navegador.
///
/// En desarrollo no se veía porque ahí el SPA lo sirve Vite en otro puerto y esta cabecera solo
/// alcanzaba a las respuestas de /api.
///
/// Ahora hay dos políticas. /api conserva la estricta, porque sigue devolviendo solo JSON; el
/// resto recibe la del SPA, que abre lo justo para que la aplicación funcione y nada más.
/// </remarks>
public static class CabecerasSeguridad
{
    /// <summary>Para respuestas de JSON: no cargan nada, así que no se les permite nada.</summary>
    private const string CspApi = "default-src 'none'; frame-ancestors 'none'";

    private static readonly (string Nombre, string Valor)[] Base =
    [
        ("X-Content-Type-Options", "nosniff"),
        ("Referrer-Policy", "no-referrer"),
        ("X-Permitted-Cross-Domain-Policies", "none")
    ];

    /// <summary>
    /// Política del SPA. Parte de "none" y abre solo lo que la aplicación usa de verdad.
    /// </summary>
    /// <remarks>
    /// Cada permiso responde a algo concreto:
    ///
    ///   script-src 'self'        el bundle propio. El index.html no lleva scripts en línea, así
    ///                            que NO hace falta 'unsafe-inline', que es lo que de verdad
    ///                            importa: es el permiso que convierte un XSS en ejecución.
    ///   style-src  'unsafe-inline' + fonts.googleapis.com
    ///                            SweetAlert y ApexCharts inyectan &lt;style&gt; al vuelo, y main.css
    ///                            importa la tipografía Inter desde Google.
    ///   img-src    data:         los gráficos exportan imágenes como data URI.
    ///   connect-src emisor       oidc-client-ts pide el documento de descubrimiento y canjea el
    ///                            código contra AuthManager por fetch.
    ///   frame-src  emisor        la renovación silenciosa usa un iframe oculto que navega al
    ///                            emisor y vuelve a /silent-renew de este mismo origen.
    ///   frame-ancestors          'none', salvo los portales de la institución configurados en
    ///                            Seguridad:PortalesQuePuedenEnmarcar (el portal del ERP abre
    ///                            LogiTrack dentro de su página). Ninguna otra página puede
    ///                            enmarcarlo, así que el clickjacking sigue cerrado.
    ///   worker-src blob:         el escáner de QR (qr-scanner) lee la imagen en un worker que
    ///                            crea desde un blob. Sin esta directiva cae en script-src 'self'
    ///                            y el navegador lo bloquea en silencio: en iPhone, sin lector de
    ///                            QR nativo, la cámara abría y nunca leía nada. Solo un script
    ///                            propio puede crear ese blob, y script-src no cambia.
    ///
    /// El emisor entra por parámetro y no fijo: QA y producción usan servidores distintos, y
    /// escribir uno de los dos aquí romperia el otro sin que nada lo delatara hasta desplegarlo.
    /// </remarks>
    public static string PoliticaSpa(string emisor, IReadOnlyCollection<string>? portales = null) =>
        string.Join("; ",
            "default-src 'none'",
            "script-src 'self'",
            "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
            "font-src 'self' data: https://fonts.gstatic.com",
            "img-src 'self' data:",
            $"connect-src 'self' {emisor}",
            $"frame-src 'self' {emisor}",
            "worker-src 'self' blob:",
            "base-uri 'self'",
            "form-action 'self'",
            portales is { Count: > 0 }
                ? "frame-ancestors 'self' " + string.Join(" ", portales)
                : "frame-ancestors 'none'");

    /// <summary>
    /// Valida los portales que pueden enmarcar el SPA y los deja como origen (https://host[:puerto]).
    /// Se admite un comodín de subdominio de la forma https://*.dominio.tld, para dejar pasar todo
    /// el dominio de la institución (https://*.rehabilitacion.org.do). El comodín cubre solo los
    /// subdominios; el dominio sin prefijo va aparte.
    /// Falla al arrancar ante un valor raro: un http, un "*" suelto, un comodín en medio del
    /// nombre o sobre un dominio de primer nivel (https://*.org.do) abrirían el enmarcado a
    /// cualquiera sin que nada lo delatara.
    /// </summary>
    public static string[] OrigenesPortales(IEnumerable<string>? valores) =>
        (valores ?? [])
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => OrigenPortal(v.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private const string PrefijoComodin = "https://*.";

    private static string OrigenPortal(string valor)
    {
        InvalidOperationException Raro() => new(
            $"Seguridad:PortalesQuePuedenEnmarcar tiene '{valor}': debe ser una dirección https completa " +
            "(https://portal.rehabilitacion.org.do) o un dominio entero (https://*.rehabilitacion.org.do).");

        if (valor.StartsWith(PrefijoComodin, StringComparison.OrdinalIgnoreCase))
        {
            // El resto tiene que ser un dominio de verdad, sin otro comodín, ruta ni puerto raro,
            // y de al menos dos partes con nombre (rehabilitacion.org.do sí; org.do no).
            var dominio = valor[PrefijoComodin.Length..].TrimEnd('/');
            if (dominio.Contains('*') ||
                Uri.CheckHostName(dominio) != UriHostNameType.Dns ||
                dominio.Split('.').Length < 3)
                throw Raro();
            return PrefijoComodin + dominio.ToLowerInvariant();
        }

        if (valor.Contains('*') ||
            !Uri.TryCreate(valor, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
            throw Raro();
        return uri.GetLeftPart(UriPartial.Authority);
    }

    /// <param name="politicaSpa">
    /// Política para las respuestas que no son de /api. Nula cuando este proceso no sirve el SPA,
    /// y entonces todo mantiene la política estricta del API.
    /// </param>
    public static void Aplicar(HttpContext contexto, string? politicaSpa = null)
    {
        foreach (var (nombre, valor) in Base)
            if (!contexto.Response.Headers.ContainsKey(nombre))
                contexto.Response.Headers[nombre] = valor;

        // /api sigue devolviendo solo JSON, así que conserva la política cerrada aunque este
        // proceso sirva además el SPA.
        var esApi = contexto.Request.Path.StartsWithSegments("/api");
        var csp = politicaSpa is null || esApi ? CspApi : politicaSpa;
        if (!contexto.Response.Headers.ContainsKey("Content-Security-Policy"))
            contexto.Response.Headers["Content-Security-Policy"] = csp;

        // X-Frame-Options no admite una lista de portales: DENY solo cuando nadie puede enmarcar.
        // Si el portal del ERP puede, manda frame-ancestors (los navegadores actuales ignoran
        // X-Frame-Options cuando está, pero un DENY de más bloquea en los que no).
        if (csp.Contains("frame-ancestors 'none'") && !contexto.Response.Headers.ContainsKey("X-Frame-Options"))
            contexto.Response.Headers["X-Frame-Options"] = "DENY";

        // Solo sobre HTTPS: enviarla por http la ignora el navegador, y en desarrollo dejaría
        // el dominio fijado a HTTPS durante un año en la máquina de quien probó.
        if (contexto.Request.IsHttps && !contexto.Response.Headers.ContainsKey("Strict-Transport-Security"))
            contexto.Response.Headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
    }
}
