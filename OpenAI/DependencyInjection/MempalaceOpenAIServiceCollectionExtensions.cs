using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Mempalace.Net.OpenAI.Services;

namespace Mempalace.Net.OpenAI.DependencyInjection;

public static class MempalaceOpenAIServiceCollectionExtensions
{
    public static IServiceCollection AddMempalaceOpenAI(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IMempalaceOpenAIClient>(static provider =>
        {
            var options = provider.GetRequiredService<IOptions<MempalaceOptions>>().Value;
            return new MempalaceOpenAIClient(options);
        });

        services.AddSingleton<IManualMemoryChatClient, ManualMemoryChatClient>();
        services.AddSingleton<IMemoryAwareChatClient, MemoryAwareChatClient>();
        return services;
    }

    public static IServiceCollection AddMempalaceOpenAI(this IServiceCollection services, Action<MempalaceOptions> configureOptions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureOptions);

        var options = new MempalaceOptions();
        configureOptions(options);
        options.Validate();

        services.AddSingleton(options);
        services.AddSingleton<IMempalaceOpenAIClient>(static provider =>
            new MempalaceOpenAIClient(provider.GetRequiredService<MempalaceOptions>()));
        services.AddSingleton<IManualMemoryChatClient, ManualMemoryChatClient>();
        services.AddSingleton<IMemoryAwareChatClient, MemoryAwareChatClient>();
        return services;
    }
}
