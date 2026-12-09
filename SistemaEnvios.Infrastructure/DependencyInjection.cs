using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SistemaEnvios.Domain.Entities;
using SistemaEnvios.Infrastructure.Persistence;
using SistemaEnvios.Infrastructure.Repositories;
using SistemaEnvios.Infrastructure.Repositories.Envios;
using SistemaEnvios.Infrastructure.Services.Casos;
using SistemaEnvios.Infrastructure.Services.Custodia;
using SistemaEnvios.Infrastructure.Services.Envios;
using SistemaEnvios.Infrastructure.Services.Transportes;
using SistemaEnvios.Infrastructure.Services.Recepciones;
using SistemaEnvios.Infrastructure.Services.Incidencias;
using SistemaEnvios.Infrastructure.Services.Estados;
using SistemaEnvios.Infrastructure.Services.Equipos;
using SistemaEnvios.Infrastructure.Services.TiposEquipos;
using SistemaEnvios.Infrastructure.Services.Ubicaciones;
using SistemaEnvios.Infrastructure.Services.Dashboard;
using SistemaEnvios.Infrastructure.Services.Notificaciones;
using FluentValidation;
using SistemaEnvios.Application.Validators.Envios;
using SistemaEnvios.Application.Validators.Transportes;
using SistemaEnvios.Application.Validators.Recepciones;
using SistemaEnvios.Application.Validators.Incidencias;
using SistemaEnvios.Application.Interfaces.Repositories;
using SistemaEnvios.Application.Interfaces.Security;
using SistemaEnvios.Infrastructure.Security;
using SistemaEnvios.Application.Interfaces.Services;
using SistemaEnvios.Application.Interfaces.Services.Dashboard;
using SistemaEnvios.Application.Interfaces.Services.Seguridad;
using SistemaEnvios.Infrastructure.Services.Seguridad;
using SistemaEnvios.Infrastructure.Integrations.Glpi;
using SistemaEnvios.Application.Interfaces.Services.Configuracion;
using SistemaEnvios.Infrastructure.Services.Configuracion;

namespace SistemaEnvios.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SistemaEnvios");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Debe configurar la cadena de conexión 'ConnectionStrings:SistemaEnvios'.");
        }

        // Interceptores del contexto: cada uno se registra como IInterceptor y aquí se agregan todos.
        // Singletons sin estado, porque el pool arma las opciones una sola vez con el proveedor raíz.
        services.AddSingleton<IInterceptor, SelloNombreEstadoInterceptor>();
        // Reparte cada aviso de la campana según Configuración → Notificaciones. Su configuración va
        // en la caché compartida (singleton), que TiposAvisoService invalida al guardar.
        services.AddMemoryCache();
        services.AddSingleton<IInterceptor, RepartoAvisosInterceptor>();
        services.AddDbContextPool<SistemaEnviosDbContext>((proveedor, options) => options
            .UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(3))
            .AddInterceptors(proveedor.GetServices<IInterceptor>()));
        services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
        services.AddScoped<IEnvioEquipoRepository, EnvioEquipoRepository>();
        services.AddScoped<ICasoEquipoService, CasoEquipoService>();
        services.AddScoped<IEnvioService, EnvioService>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IAlcanceEnvios, AlcanceEnvios>();
        services.AddScoped<IEnvioEquipoService, EnvioEquipoService>();
        services.AddScoped<ITransporteService, TransporteService>();
        services.AddScoped<ICatalogoTransporteService, CatalogoTransporteService>();
        services.AddScoped<IVehiculoService, VehiculoService>();
        services.AddScoped<IPlanDiaService, PlanDiaService>();
        services.AddScoped<IRecepcionService, RecepcionService>();
        services.AddScoped<IIncidenciaService, IncidenciaService>();
        services.AddScoped<IEstadoEnvioService, EstadoEnvioService>();
        services.AddScoped<ITransicionEstadoEnvioService, TransicionEstadoEnvioService>();
        services.AddScoped<IHistorialEstadoEnvioService, HistorialEstadoEnvioService>();
        services.AddScoped<IEquipoService, EquipoService>();
        services.AddScoped<IInventarioEquipoService, InventarioEquipoService>();
        services.AddScoped<ITipoEquipoService, TipoEquipoService>();
        services.AddScoped<IUbicacionService, UbicacionService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<INotificacionService, NotificacionService>();
        services.AddScoped<IPerfilUsuarioService, PerfilUsuarioService>();
        // Custodia por chofer.
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<MaquinaEstados>();
        services.AddScoped<RegistroCustodia>();
        services.AddScoped<IEntregaChoferService, EntregaChoferService>();
        services.AddScoped<IChoferService, ChoferService>();
        services.AddScoped<IVinculoChoferService, VinculoChoferService>();
        services.AddScoped<ITramiteService, TramiteService>();
        services.Configure<RecepcionSedeOpciones>(configuration.GetSection(RecepcionSedeOpciones.Seccion));
        services.AddScoped<IRecepcionSedeService, RecepcionSedeService>();
        // La filial confirma la entrega del chofer como la sede (mismas opciones: nadie se confirma a sí mismo).
        services.AddScoped<IRecepcionFilialService, RecepcionFilialService>();
        services.Configure<RecepcionTramiteOpciones>(configuration.GetSection(RecepcionTramiteOpciones.Seccion));
        services.AddScoped<IRecepcionTramiteService, RecepcionTramiteService>();
        services.AddScoped<IParametrosSistemaService, ParametrosSistemaService>();
        // Días laborables y feriados de las alertas en horas (caché compartida de un minuto).
        services.AddScoped<ICalendarioLaboralService, CalendarioLaboralService>();
        services.AddScoped<ProcesadorAlertasCustodia>();
        services.AddScoped<IMonitorCustodiaService, MonitorCustodiaService>();
        // Módulo de Configuración (perfil Global).
        services.AddScoped<IConfiguracionService, ConfiguracionService>();
        services.AddScoped<ITipoIncidenciaService, TipoIncidenciaService>();
        services.AddScoped<IDiaFeriadoService, DiaFeriadoService>();
        services.AddScoped<IParentescoService, ParentescoService>();
        services.AddScoped<INombresEstadosService, NombresEstadosService>();
        services.AddScoped<ITiemposEtapaService, TiemposEtapaService>();
        services.AddScoped<SemaforoEtapaService>();
        services.AddScoped<ITiposAvisoService, TiposAvisoService>();
        services.AddScoped<ProcesadorRevalidacionGlpi>();
        // Límites y reglas que leen los validadores y la interfaz (por petición: ver IReglasOperacion).
        services.AddScoped<IReglasOperacion, ReglasOperacion>();
        services.AddValidatorsFromAssemblyContaining<CrearEnvioRequestValidator>();
        services.AddGlpi(configuration);
        return services;
    }
}
