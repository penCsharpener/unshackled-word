using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Infrastructure.AiKeys;

/// <summary>Renders an <see cref="AiSecret"/> that ends up in a log property as <c>***</c>, never its value.</summary>
public sealed class AiSecretDestructuringPolicy : IDestructuringPolicy
{
    public bool TryDestructure(object value, ILogEventPropertyValueFactory propertyValueFactory, [NotNullWhen(true)] out LogEventPropertyValue? result)
    {
        if (value is AiSecret)
        {
            result = new ScalarValue(SecretRedactor.Mask);
            return true;
        }

        result = null;
        return false;
    }
}

public static class AiKeyExtensions
{
    /// <summary>Registers <see cref="AiSecretDestructuringPolicy"/>; call it wherever Serilog is configured.</summary>
    public static LoggerConfiguration ProtectAiSecrets(this LoggerConfiguration logger) =>
        logger.Destructure.With<AiSecretDestructuringPolicy>();

    /// <summary>
    /// Reads and validates the master keys (<see cref="AiKeyOptions.From"/>): an invalid configuration throws here, so the
    /// API does not start; a missing one leaves storage disabled. Registers options, cipher, repository, service, the master key rotation, the run key resolver and the key test.
    /// </summary>
    public static IServiceCollection AddAiKeys(this IServiceCollection services, IConfiguration configuration)
    {
        var options = AiKeyOptions.From(configuration);
        services.AddSingleton(options);
        services.AddSingleton<AiKeyCipher>();
        services.TryAddSingleton(_ => AgentProfiles.From(configuration));
        services.AddScoped<IAiKeyRepository, AiKeyRepository>();
        services.AddScoped<AiKeyService>();
        services.AddScoped<IAiKeyRotationRepository, AiKeyRepository>();
        services.AddScoped<AiKeyRotation>();
        services.AddScoped<IAiKeyResolver, AiKeyResolver>();
        // Key test (roadmap 0032.7); needs IAgentModelLister from AddRepositories.
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<AiKeyProbeLimiter>();
        services.AddScoped<AiKeyProbe>();
        return services;
    }
}
