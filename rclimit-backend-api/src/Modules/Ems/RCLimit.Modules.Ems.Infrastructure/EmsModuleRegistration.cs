using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Application.Policies;
using RCLimit.Modules.Ems.Contracts;
using RCLimit.Modules.Ems.Infrastructure.ModuleApis;
using RCLimit.Modules.Ems.Infrastructure.Persistence;
using RCLimit.Modules.Ems.Infrastructure.Workers;

namespace RCLimit.Modules.Ems.Infrastructure;

public static class EmsModuleRegistration
{
    public static IServiceCollection AddEmsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("EmsConnection")
            ?? configuration.GetConnectionString("DefaultConnection");

        services.AddDbContext<EmsDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddScoped<IEmsDbContext>(sp => sp.GetRequiredService<EmsDbContext>());
        services.AddScoped<IEmsModuleApi, EmsModuleApi>();
        services.AddScoped<ITimeEntryPolicy, AllowAllTimeEntryPolicy>();

        services.AddMediatR(cfg =>
            cfg.RegisterServicesFromAssembly(typeof(IEmsDbContext).Assembly));

        services.AddHostedService<TimeEntryAutoCloseWorker>();

        return services;
    }
}
