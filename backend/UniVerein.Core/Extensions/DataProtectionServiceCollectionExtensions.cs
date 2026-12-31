using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UniVerein.Api.Security;

namespace UniVerein.Api.Extensions;

public static class DataProtectionServiceCollectionExtensions
{
    public const string ApplicationName = "UniVerein";

    public static IServiceCollection AddUniVereinDataProtection(this IServiceCollection services)
    {
        services.TryAddSingleton<DatabaseXmlRepository>();
        services.TryAddSingleton<PlatformKeyXmlEncryptor>();
        services.AddDataProtection().SetApplicationName(ApplicationName);
        services.AddOptions<KeyManagementOptions>()
            .Configure<DatabaseXmlRepository, PlatformKeyXmlEncryptor>((options, repository, encryptor) =>
            {
                options.XmlRepository ??= repository;
                options.XmlEncryptor ??= encryptor;
            });

        return services;
    }
}
