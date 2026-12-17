using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Moq;
using Npgsql;
using Shouldly;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Identity;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class UserStoreConstraintTests : IAsyncLifetime
{
    private readonly string _databaseName = $"uv_store_{Guid.NewGuid():N}";
    private readonly string _serverConnection = Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable) ?? string.Empty;
    private string _connection = string.Empty;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        await using NpgsqlConnection server = new(_serverConnection);
        await server.OpenAsync();
        await using NpgsqlCommand create = new($"CREATE DATABASE \"{_databaseName}\"", server);
        await create.ExecuteNonQueryAsync();
        _connection = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _databaseName, Pooling = false }.ToString();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        NpgsqlConnection.ClearAllPools();
        await using NpgsqlConnection server = new(_serverConnection);
        await server.OpenAsync();
        await using NpgsqlCommand drop = new($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", server);
        await drop.ExecuteNonQueryAsync();
    }

    [Fact]
    public void UniqueViolation_IsOnlyTheUniqueConstraintOfPostgres()
    {
        // Arrange
        DbUpdateException unique = new("x", new PostgresException("x", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation));
        DbUpdateException serialization = new("x", new PostgresException("x", "ERROR", "ERROR", PostgresErrorCodes.SerializationFailure));
        DbUpdateException other = new("x", new InvalidOperationException());

        // Assert
        UniqueViolation.IsCauseOf(unique).ShouldBeTrue();
        UniqueViolation.IsCauseOf(serialization).ShouldBeFalse();
        UniqueViolation.IsCauseOf(other).ShouldBeFalse();
        UniqueViolation.IsCauseOf(new DbUpdateException("x")).ShouldBeFalse();
    }

    [PostgresFact]
    public async Task CreateAsync_ReportsADuplicateOnlyForAUniqueViolation()
    {
        // Arrange
        await using AppDbContext db = CreateContext();
        await db.Database.MigrateAsync();
        UserStore store = new(db, new Mock<IUserDataProtector>().Object);
        await store.CreateAsync(NewUser("first", "FIRST"), default);

        // Act
        IdentityResult duplicate = await store.CreateAsync(NewUser("second", "FIRST"), default);
        Func<Task> tooLong = () => store.CreateAsync(NewUser(new string('x', 60), "TOO-LONG"), default);

        // Assert
        duplicate.Succeeded.ShouldBeFalse();
        duplicate.Errors.Single().Code.ShouldBe("DuplicateUserName");
        await tooLong.ShouldThrowAsync<DbUpdateException>();
    }

    private AppDbContext CreateContext()
    {
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_connection).Options, TimeProvider.System);
    }

    private static UserEntity NewUser(string userName, string normalizedUserName)
    {
        return new UserEntity { UserName = userName, NormalizedUserName = normalizedUserName, PasswordHash = "hash" };
    }
}
