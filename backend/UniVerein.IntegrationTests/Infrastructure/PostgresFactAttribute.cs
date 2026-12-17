using Xunit;

namespace UniVerein.IntegrationTests.Infrastructure;

public class PostgresFactAttribute : FactAttribute
{
    public const string EnvironmentVariable = "UV_TEST_POSTGRES";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariable)))
            Skip = $"Set {EnvironmentVariable} to the connection string of a PostgreSQL server (user with CREATE DATABASE) to run this test.";
    }
}
