using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Mempalace.Net.Services;

namespace Mempalace.Net.DependencyInjection;

public static class MempalaceServiceCollectionExtensions
{
    public static IServiceCollection AddMempalace(this IServiceCollection services, IConfiguration configurationSection)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configurationSection);

        services
            .AddOptions<MempalaceOptions>()
            .Bind(configurationSection)
            .ValidateDataAnnotations();

        services.AddSingleton<IMempalaceClient>(static provider =>
        {
            var options = provider.GetRequiredService<IOptions<MempalaceOptions>>().Value;
            return new MempalaceClient(options);
        });
        services.AddSingleton<ILocationCanonicalizer>(static provider =>
        {
            var options = provider.GetRequiredService<IOptions<MempalaceOptions>>().Value;
            return new LocationCanonicalizer(provider.GetRequiredService<IMempalaceClient>(), options);
        });

        return services;
    }

    public static IServiceCollection AddMempalace(this IServiceCollection services, Action<MempalaceOptions> configureOptions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureOptions);

        var options = new MempalaceOptions();
        configureOptions(options);
        options.Validate();

        services.AddSingleton(options);
        services.AddSingleton<IMempalaceClient>(static provider =>
            new MempalaceClient(provider.GetRequiredService<MempalaceOptions>()));
        services.AddSingleton<ILocationCanonicalizer>(static provider =>
            new LocationCanonicalizer(
                provider.GetRequiredService<IMempalaceClient>(),
                provider.GetRequiredService<MempalaceOptions>()));

        return services;
    }
}
