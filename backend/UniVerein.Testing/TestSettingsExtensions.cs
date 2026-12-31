using Microsoft.Extensions.Configuration;

namespace UniVerein.Testing;

public static class TestSettingsExtensions
{
    private const string ResourceName = "UniVerein.Testing.appsettings.Testing.json";

    public static IConfigurationBuilder AddUniVereinTestSettings(this IConfigurationBuilder configuration)
    {
        Stream stream = typeof(TestSettingsExtensions).Assembly.GetManifestResourceStream(ResourceName)
                        ?? throw new InvalidOperationException($"The embedded resource {ResourceName} is missing.");
        return configuration.AddJsonStream(stream);
    }
}
