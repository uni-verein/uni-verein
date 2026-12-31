using System.Data.Common;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace UniVerein.Api.Backup;

public record PostgresConnectionSettings(string Host, int? Port, string User, string Database, string? Password)
{
    public const string DefaultHost = "db";

    public static PostgresConnectionSettings From(IConfiguration configuration)
    {
        NpgsqlConnectionStringBuilder builder = new();
        string? connectionString = configuration.GetConnectionString("Default");
        if (!string.IsNullOrWhiteSpace(connectionString) && !connectionString.Contains("Data Source"))
            builder.ConnectionString = connectionString;

        string host = (builder.Host ?? string.Empty).Split(',')[0].Trim();
        return new PostgresConnectionSettings(
            string.IsNullOrEmpty(host) ? DefaultHost : host,
            HasExplicitPort(connectionString) ? builder.Port : null,
            FirstNotEmpty(builder.Username, configuration["ConnectionStrings:DbUser"]),
            FirstNotEmpty(builder.Database, configuration["ConnectionStrings:Database"]),
            string.IsNullOrEmpty(builder.Password) ? configuration["ConnectionStrings:DbPassword"] : builder.Password);
    }

    private static bool HasExplicitPort(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString) || connectionString.Contains("Data Source"))
            return false;

        DbConnectionStringBuilder generic = new() { ConnectionString = connectionString };
        return generic.ContainsKey("Port");
    }

    private static string FirstNotEmpty(string? preferred, string? fallback)
    {
        return !string.IsNullOrWhiteSpace(preferred) ? preferred : fallback ?? string.Empty;
    }
}
