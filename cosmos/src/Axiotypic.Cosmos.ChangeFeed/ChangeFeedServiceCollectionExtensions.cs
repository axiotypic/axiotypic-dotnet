// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Registers change feed processors.
/// </summary>
public static class ChangeFeedServiceCollectionExtensions
{
    /// <summary>
    /// Adds a hosted service that reads a container's change feed and passes each item to a
    /// <typeparamref name="TProcessor"/>.
    /// </summary>
    /// <remarks>
    /// Register a <see cref="CosmosClient"/> as well. Call this once for each processor, with different
    /// names, to read the same container more than once or to read several containers. A name that
    /// <paramref name="configure"/> sets is ignored. If other configuration changes the name of an enabled processor,
    /// the host does not start.
    /// </remarks>
    /// <typeparam name="TProcessor">The item processor. It is registered as a scoped service whose key is the
    /// processor name, and each batch has a scope of its own.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="processorName">The processor name. It identifies the processor's leases, so a processor
    /// with a new name starts again from its start position. It is also the name of the options and the key
    /// of the processor's services.</param>
    /// <param name="configure">Configures the processor. It must set
    /// <see cref="ChangeFeedHostOptions.Enabled"/> for the processor to run.</param>
    /// <returns>The service collection.</returns>
    /// <exception cref="ArgumentException">There is already a processor named
    /// <paramref name="processorName"/>. The two would share their leases and services.</exception>
    public static IServiceCollection AddCosmosChangeFeedProcessor<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TProcessor>(
        this IServiceCollection services,
        string processorName,
        Action<ChangeFeedHostOptions> configure)
        where TProcessor : class, IChangeFeedItemProcessor
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(processorName);
        ArgumentNullException.ThrowIfNull(configure);

        var registration = new ChangeFeedProcessorRegistration(processorName);

        if (services.Any(service => service.ServiceType == typeof(ChangeFeedProcessorRegistration)
            && registration.Equals(service.ImplementationInstance)))
        {
            throw new ArgumentException(
                $"There is already a change feed processor named '{processorName}'.", nameof(processorName));
        }

        _ = services.AddSingleton(registration);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IChangeFeedMetrics, ChangeFeedMetrics>();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<ChangeFeedHostOptions>, ChangeFeedHostOptionsValidation>());

        _ = services.AddOptions<ChangeFeedHostOptions>(processorName)
            .Configure(options =>
            {
                options.ProcessorName = processorName;
                configure(options);

                // The name is also the key of the processor's services, so the callback cannot change it. The
                // validation refuses a change by a callback that runs after this one.
                options.ProcessorName = processorName;
            })
            .ValidateOnStart();

        services.TryAddKeyedScoped<IChangeFeedItemProcessor, TProcessor>(processorName);
        _ = services.AddKeyedSingleton<ChangeFeedStartupOptions>(processorName);

        _ = services.AddSingleton<IHostedService>(serviceProvider => new ChangeFeedProcessorHost(
            processorName,
            serviceProvider,
            serviceProvider.GetRequiredService<IOptionsMonitor<ChangeFeedHostOptions>>(),
            serviceProvider.GetRequiredKeyedService<ChangeFeedStartupOptions>(processorName),
            serviceProvider.GetRequiredService<IChangeFeedMetrics>(),
            serviceProvider.GetRequiredService<IHostEnvironment>(),
            serviceProvider.GetRequiredService<TimeProvider>(),
            serviceProvider.GetRequiredService<ILogger<ChangeFeedProcessorHost>>()));

        return services;
    }

    internal static CosmosClient GetCosmosClient(this ChangeFeedHostOptions options, IServiceProvider serviceProvider)
    {
        return options.CosmosClientServiceKey is { } key
            ? serviceProvider.GetRequiredKeyedService<CosmosClient>(key)
            : serviceProvider.GetRequiredService<CosmosClient>();
    }

    /// <summary>
    /// Gets whether there is a processor with this name, enabled or not.
    /// </summary>
    internal static bool HasProcessor(this IServiceProvider serviceProvider, string processorName)
    {
        return serviceProvider.GetServices<ChangeFeedProcessorRegistration>()
            .Contains(new ChangeFeedProcessorRegistration(processorName));
    }

    /// <summary>
    /// Gets whether the processor has a quarantine store of its own, without creating the store.
    /// </summary>
    internal static bool HasQuarantineStore(this IServiceProvider serviceProvider, string processorName)
    {
        return serviceProvider.GetService<IServiceProviderIsKeyedService>()
            ?.IsKeyedService(typeof(IChangeFeedQuarantineStore), processorName) is true;
    }

    /// <summary>
    /// Marks a processor name as taken.
    /// </summary>
    private sealed record ChangeFeedProcessorRegistration(string ProcessorName);
}
