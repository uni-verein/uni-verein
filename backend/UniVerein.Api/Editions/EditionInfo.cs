using System;
using Microsoft.Extensions.Configuration;
using UniVerein.Api.Extensions;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Editions;

public class EditionInfo : IEditionInfo
{
    public const string ConfigKey = "Edition";

    public EditionInfo(Edition edition)
    {
        Edition = edition;
    }

    public Edition Edition { get; }

    public static EditionInfo FromConfiguration(IConfiguration configuration)
    {
        string? value = configuration[ConfigKey]?.Trim();
        Edition? configured = null;
        if (!string.IsNullOrEmpty(value))
        {
            if (!Enum.TryParse(value, ignoreCase: true, out Edition parsed) || !Enum.IsDefined(parsed))
                throw new InvalidOperationException(
                    $"The configuration {ConfigKey} must be STANDALONE or DEMO, but is '{value}'.");

            configured = parsed;
        }

        if (configured == Edition.MANAGED)
            throw new InvalidOperationException(
                $"The configuration {ConfigKey} cannot select the edition Managed. The edition Managed is set in code by the host that provides it.");

        if (configured == Edition.DEMO || DemoMode.IsEnabled(configuration))
            return new EditionInfo(Edition.DEMO);

        return new EditionInfo(Edition.STANDALONE);
    }
}
