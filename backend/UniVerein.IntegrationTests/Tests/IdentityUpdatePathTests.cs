using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class IdentityUpdatePathTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261212154348_MultiTenancyHardening";
    private const string OldPassword = "Old-Password-1";
    private const string RecoveryCode = "ABCD-EFGH-JKLM";
    private const string TotpSecret = "JBSWY3DPEHPK3PXP";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _databaseName = $"uv_update_{Guid.NewGuid():N}";
    private readonly string _serverConnection = Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable) ?? string.Empty;
    private readonly CryptoService _crypto;
    private string _connection = string.Empty;

    public IdentityUpdatePathTests()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["HMAC_KEY"] = "q1vS3HsULznptaiT2P7UeecvyrXEGBctp07Wnc/Rb70=",
            ["CRYPTO_KEY"] = "q1vS3HsULznptaiT2P7UeecvyrXEGBctp07Wnc/Rb70="
        }).Build();
        _crypto = new CryptoService(configuration);
    }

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

    [PostgresFact]
    public async Task Update_KeepsExistingLoginsRecoveryCodesAndDataWorking()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        Guid admin = await InsertUserAsync("Admin", OldPassword, "admin@example.org", "ADMIN", sessionVersion: 3);
        Guid secure = await InsertUserAsync("secure", OldPassword, "secure@example.org", "USER", totp: true);
        await InsertRecoveryCodeAsync(secure, RecoveryCode, used: false);
        await InsertRecoveryCodeAsync(secure, "WXYZ-2345-6789", used: true);
        Guid withoutEmail = await InsertUserAsync("no-email", OldPassword, null, "FINANCIAL_MANAGER");
        Guid sharedFirst = await InsertUserAsync("shared-one", OldPassword, "shared@example.org", "USER");
        Guid sharedSecond = await InsertUserAsync("shared-two", OldPassword, "shared@example.org", "USER");
        await InsertUserAsync("old-name", OldPassword, null, "USER", deleted: true);
        Guid reusedName = await InsertUserAsync("Old-Name", OldPassword, null, "USER");
        long usersBefore = await CountAsync("SELECT count(*) FROM \"Users\"");

        // Act
        Migrate();
        await using PostgresApplicationFactory factory = new(_connection);
        await UserIdentityBackfillService.RunForAllTenantsAsync(factory.Services.GetRequiredService<IServiceScopeFactory>());
        HttpClient client = factory.CreateClient();

        // Assert
        (await CountAsync("SELECT count(*) FROM \"Users\"")).ShouldBe(usersBefore);
        (await CountAsync("SELECT count(*) FROM \"Users\" WHERE security_stamp IS NULL OR normalized_user_name IS NULL")).ShouldBe(0);
        (await ScalarAsync<string>($"SELECT normalized_user_name FROM \"Users\" WHERE id = '{admin}'")).ShouldBe("ADMIN");
        (await ScalarAsync<string?>($"SELECT normalized_email FROM \"Users\" WHERE id = '{admin}'")).ShouldBe(_crypto.Hash("admin@example.org"));
        (await ScalarAsync<string?>($"SELECT normalized_email FROM \"Users\" WHERE id = '{withoutEmail}'")).ShouldBeNull();
        (await CountAsync($"SELECT count(*) FROM \"Users\" WHERE id IN ('{sharedFirst}', '{sharedSecond}') AND normalized_email IS NOT NULL")).ShouldBe(1);
        (await ScalarAsync<string>($"SELECT normalized_user_name FROM \"Users\" WHERE id = '{reusedName}'")).ShouldBe("OLD-NAME");

        string oldHash = await ScalarAsync<string>($"SELECT password_hash FROM \"Users\" WHERE id = '{admin}'");
        UniVereinPasswordHasher.IsLegacyFormat(oldHash).ShouldBeTrue();

        HttpResponseMessage wrongPassword = await LoginAsync(client, "admin", "Wrong-Password-1");
        wrongPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        HttpResponseMessage login = await LoginAsync(client, "admin", OldPassword);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        string token = (await login.Content.ReadFromJsonAsync<LoginApiResult>(Json))!.Token;
        JwtSecurityToken jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        jwt.Claims.Any(c => c.Type == "security_stamp").ShouldBeTrue();
        jwt.Claims.Any(c => c.Type == "tenant_id").ShouldBeTrue();
        jwt.Claims.Any(c => c.Type == "session_version").ShouldBeFalse();

        string newHash = await ScalarAsync<string>($"SELECT password_hash FROM \"Users\" WHERE id = '{admin}'");
        UniVereinPasswordHasher.IsLegacyFormat(newHash).ShouldBeFalse();
        newHash.ShouldStartWith("$argon2id$v=19$");

        (await client.WithBearerToken(token).GetAsync("/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(client, "Admin", OldPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(client, "no-email", OldPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(client, "shared-two", OldPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(client, "old-name", OldPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);

        string stillWorks = await ScalarAsync<string>($"SELECT password_hash FROM \"Users\" WHERE id = '{admin}'");
        stillWorks.ShouldBe(newHash);
    }

    [PostgresFact]
    public async Task Update_KeepsTwoFactorAndOldRecoveryCodesWorking()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        Guid secure = await InsertUserAsync("secure", OldPassword, "secure@example.org", "USER", totp: true);
        await InsertRecoveryCodeAsync(secure, RecoveryCode, used: false);
        await InsertRecoveryCodeAsync(secure, "WXYZ-2345-6789", used: true);
        Migrate();
        await using PostgresApplicationFactory factory = new(_connection);
        await UserIdentityBackfillService.RunForAllTenantsAsync(factory.Services.GetRequiredService<IServiceScopeFactory>());
        HttpClient client = factory.CreateClient();

        // Act
        HttpResponseMessage firstLogin = await LoginAsync(client, "secure", OldPassword);
        string challenge = (await firstLogin.Content.ReadFromJsonAsync<LoginTwoFactorRequiredApiResult>(Json))!.Challenge;
        HttpResponseMessage withCode = await client.PostAsJsonAsync("/auth/login/2fa", new TwoFactorLoginRequest { Challenge = challenge, Code = RecoveryCode });

        HttpResponseMessage secondLogin = await LoginAsync(client, "secure", OldPassword);
        string secondChallenge = (await secondLogin.Content.ReadFromJsonAsync<LoginTwoFactorRequiredApiResult>(Json))!.Challenge;
        HttpResponseMessage again = await client.PostAsJsonAsync("/auth/login/2fa", new TwoFactorLoginRequest { Challenge = secondChallenge, Code = RecoveryCode });
        HttpResponseMessage alreadyUsed = await client.PostAsJsonAsync("/auth/login/2fa", new TwoFactorLoginRequest { Challenge = secondChallenge, Code = "WXYZ-2345-6789" });

        // Assert
        firstLogin.StatusCode.ShouldBe(HttpStatusCode.OK);
        withCode.StatusCode.ShouldBe(HttpStatusCode.OK);
        again.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        alreadyUsed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CountAsync($"SELECT count(*) FROM \"UserRecoveryCodes\" WHERE user_id = '{secure}' AND used_at IS NOT NULL")).ShouldBe(2);
    }

    [PostgresFact]
    public async Task Update_WithTokensOfTheOldVersion_EndsTheSessionsOnce()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        Guid admin = await InsertUserAsync("Admin", OldPassword, "admin@example.org", "ADMIN", sessionVersion: 3);
        Migrate();
        await using PostgresApplicationFactory factory = new(_connection);
        await UserIdentityBackfillService.RunForAllTenantsAsync(factory.Services.GetRequiredService<IServiceScopeFactory>());
        IConfiguration configuration = factory.Services.GetRequiredService<IConfiguration>();
        HttpClient client = factory.CreateClient();
        string oldToken = JwtTestHelper.CreateToken(configuration, admin, "Admin", UniVerein.DAL.Entities.Enums.UserRole.ADMIN, securityStamp: null);

        // Act
        HttpResponseMessage withOldToken = await client.WithBearerToken(oldToken).GetAsync("/auth/me");
        HttpResponseMessage login = await LoginAsync(factory.CreateClient(), "Admin", OldPassword);
        string newToken = (await login.Content.ReadFromJsonAsync<LoginApiResult>(Json))!.Token;
        HttpResponseMessage withNewToken = await factory.CreateClient().WithBearerToken(newToken).GetAsync("/auth/me");

        // Assert
        withOldToken.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        withNewToken.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [PostgresFact]
    public async Task Update_StopsWithAClearMessage_WhenUserNamesOnlyDifferInCase()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        await InsertUserAsync("Anna", OldPassword, null, "USER");
        await InsertUserAsync("anna", OldPassword, null, "USER");

        // Act
        Exception? error = Record.Exception(Migrate);

        // Assert
        error.ShouldNotBeNull();
        error.Message.ShouldContain("UV-91");
        error.Message.ShouldContain("Anna, anna");
        (await CountAsync("SELECT count(*) FROM information_schema.columns WHERE table_name = 'Users' AND column_name = 'normalized_user_name'")).ShouldBe(0);
        (await CountAsync("SELECT count(*) FROM \"Users\"")).ShouldBe(2);
    }

    [PostgresFact]
    public async Task Update_AllowsTheSameUserNameInDifferentTenantsAndAfterADeletion()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        Guid otherTenant = Guid.NewGuid();
        await ExecuteAsync($"INSERT INTO \"Tenants\" (id, created_at, name) VALUES ('{otherTenant}', now(), 'Other')");
        await InsertUserAsync("shared", OldPassword, null, "USER");
        await InsertUserAsync("Shared", OldPassword, null, "USER", tenantId: otherTenant);
        await InsertUserAsync("gone", OldPassword, null, "USER", deleted: true);
        await InsertUserAsync("GONE", OldPassword, null, "USER");

        // Act
        Exception? error = Record.Exception(Migrate);

        // Assert
        error.ShouldBeNull();
        (await CountAsync("SELECT count(*) FROM \"Users\" WHERE normalized_user_name IN ('SHARED', 'GONE')")).ShouldBe(4);
    }

    [PostgresFact]
    public async Task Update_CreatesTheUniqueIndexesPerTenant()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        Migrate();
        Guid first = await InsertUserAsync("first", OldPassword, null, "USER");
        await ExecuteAsync($"UPDATE \"Users\" SET normalized_user_name = 'FIRST' WHERE id = '{first}'");

        // Act
        Exception? duplicate = await Record.ExceptionAsync(() => InsertUserAsync("first", OldPassword, null, "USER", normalizedUserName: "FIRST"));

        // Assert
        duplicate.ShouldNotBeNull();
        duplicate.Message.ShouldContain("IX_Users_tenant_id_normalized_user_name");
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string username, string password)
    {
        return client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = username, Password = password });
    }

    private AppDbContext CreateContext()
    {
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_connection).Options, TimeProvider.System);
    }

    private void MigrateTo(string migration)
    {
        using AppDbContext db = CreateContext();
        db.GetService<IMigrator>().Migrate(migration);
    }

    private void Migrate()
    {
        using AppDbContext db = CreateContext();
        db.Database.Migrate();
    }

    private async Task ExecuteAsync(string sql)
    {
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<long> CountAsync(string sql)
    {
        return await ScalarAsync<long>(sql);
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        object? value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default! : (T)value;
    }

    private async Task<Guid> InsertUserAsync(string username, string password, string? email, string role, int sessionVersion = 0,
        bool totp = false, bool deleted = false, Guid? tenantId = null, string? normalizedUserName = null)
    {
        Guid id = Guid.NewGuid();
        bool newSchema = await CountAsync("SELECT count(*) FROM information_schema.columns WHERE table_name = 'Users' AND column_name = 'normalized_user_name'") > 0;
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(
            "INSERT INTO \"Users\" (id, created_at, deleted_at, tenant_id, username, email, password_hash, role, failed_attempts, totp_secret, totp_enabled, session_version"
            + (newSchema ? ", normalized_user_name, security_stamp" : string.Empty) + ") " +
            "VALUES (@id, now(), @deleted, @tenant, @username, @email, @hash, @role, 0, @secret, @totp, @version"
            + (newSchema ? ", @normalized, 'stamp'" : string.Empty) + ")", connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("deleted", deleted ? DateTimeOffset.UtcNow : DBNull.Value);
        command.Parameters.AddWithValue("tenant", tenantId ?? TenantEntity.DefaultId);
        command.Parameters.AddWithValue("username", username);
        command.Parameters.AddWithValue("email", email == null ? _crypto.Encrypt(string.Empty) : _crypto.Encrypt(email));
        command.Parameters.AddWithValue("hash", CryptoService.HashPassword(password));
        command.Parameters.AddWithValue("role", role);
        command.Parameters.AddWithValue("secret", totp ? _crypto.Encrypt(TotpSecret) : DBNull.Value);
        command.Parameters.AddWithValue("totp", totp);
        command.Parameters.AddWithValue("version", sessionVersion);
        if (newSchema)
            command.Parameters.AddWithValue("normalized", normalizedUserName ?? (object)DBNull.Value);

        await command.ExecuteNonQueryAsync();
        return id;
    }

    private async Task InsertRecoveryCodeAsync(Guid userId, string code, bool used)
    {
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(
            "INSERT INTO \"UserRecoveryCodes\" (id, created_at, tenant_id, user_id, code_hash, used_at) VALUES (@id, now(), @tenant, @user, @hash, @used)", connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("tenant", TenantEntity.DefaultId);
        command.Parameters.AddWithValue("user", userId);
        command.Parameters.AddWithValue("hash", _crypto.Hash(code.Replace("-", string.Empty)));
        command.Parameters.AddWithValue("used", used ? DateTimeOffset.UtcNow : DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }
}
