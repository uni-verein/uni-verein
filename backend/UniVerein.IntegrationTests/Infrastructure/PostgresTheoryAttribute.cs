using Xunit;

namespace UniVerein.IntegrationTests.Infrastructure;

public class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable)))
            Skip = $"Set {PostgresFactAttribute.EnvironmentVariable} to the connection string of a PostgreSQL server (user with CREATE DATABASE) to run this test.";
    }
}
