using UniVerein.Api.Models.Enums;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Shouldly;
using UniVerein.DAL.Entities.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class UsersControllerTests : IntegrationTestBase
{
    private const string TooLongPassword = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private const string ValidPassword = "Valid-Password-123";
    private const string CurrentPassword = "current-password-123";

    private readonly JsonSerializerOptions _jsonSerializerOptions;
    private readonly CryptoService _cryptoService;

    public UsersControllerTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
        _jsonSerializerOptions = new()
        {
            Converters = { new JsonStringEnumConverter() }
        };
        _cryptoService = GetService<CryptoService>();
    }

    public override async Task InitializeAsync()
    {
        await WithDbContext(async db =>
        {
            db.Users.RemoveRange(db.Users.AsQueryable());
            await db.ForceSaveChangesAsync();
        });
    }

    public override async Task DisposeAsync()
    {
        await WithDbContext(async db =>
        {
            db.Users.RemoveRange(db.Users.AsQueryable());
            await db.ForceSaveChangesAsync();
        });
    }

    [Fact]
    public async Task GetUsers_Unauthorized()
    {
        // Arrange
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync("/users");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.ADMIN)]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    public async Task GetUsers_WithExpiredToken_Unauthorized(UserRole role)
    {
        // Arrange
        IConfiguration configuration = Factory.Services.GetRequiredService<IConfiguration>();
        string expiredToken = JwtTestHelper.CreateToken(
            configuration,
            userId: Guid.NewGuid(),
            username: "expired",
            role: role,
            lifetime: TimeSpan.FromMinutes(-5));

        HttpClient client = CreateClient().WithBearerToken(expiredToken);

        // Act
        HttpResponseMessage response = await client.GetAsync("/users");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    public async Task GetUsers_Forbidden(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);

        // Act
        HttpResponseMessage response = await client.GetAsync("/users");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetUsers_Authorized()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response = await client.GetAsync("/users");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetUsers_Success()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        List<UserEntity> users = new();
        foreach (int index in Enumerable.Range(0, 5))
            users.Add(await CreateUserEntity(username: index.ToString()));

        // Act
        HttpResponseMessage response = await client.GetAsync("/users");
        UserResults? results = await response.Content.ReadFromJsonAsync<UserResults>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        results.ShouldNotBeNull();
        results.Total.ShouldBe(6); // the 5 created users and the acting admin
        foreach (UserEntity user in users)
        {
            UserResult? result = results.Items.FirstOrDefault(x => x.Id == user.Id);
            result.ShouldNotBeNull();
            CompareUser(user, result);
        }

        results.Items.Where(x => x.Id != UserId).Select(x => int.Parse(x.Username)).ToArray()
            .ShouldBeEquivalentTo(Enumerable.Range(0, 5).ToArray());
    }

    [Fact]
    public async Task GetAccountUsers_Unauthorized()
    {
        // Arrange
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync("/users/account");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.ADMIN)]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    public async Task GetAccountUsers_WithExpiredToken_Unauthorized(UserRole role)
    {
        // Arrange
        IConfiguration configuration = Factory.Services.GetRequiredService<IConfiguration>();
        string expiredToken = JwtTestHelper.CreateToken(
            configuration,
            userId: Guid.NewGuid(),
            username: "expired",
            role: role,
            lifetime: TimeSpan.FromMinutes(-5));

        HttpClient client = CreateClient().WithBearerToken(expiredToken);

        // Act
        HttpResponseMessage response = await client.GetAsync("/users/account");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    [InlineData(UserRole.ADMIN)]
    public async Task GetAccountUsers_UserDoesNotExist_Unauthorized(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        await DeleteActorUserPermanently();

        // Act
        HttpResponseMessage response = await client.GetAsync("/users/account");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    [InlineData(UserRole.ADMIN)]
    public async Task GetAccountUsers_Authorized(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        await CreateUserEntity(id: UserId);

        // Act
        HttpResponseMessage response = await client.GetAsync("/users/account");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    [InlineData(UserRole.ADMIN)]
    public async Task GetAccountUsers_Success(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        UserEntity user = await CreateUserEntity(id: UserId);

        // Act
        HttpResponseMessage response = await client.GetAsync("/users/account");
        UserResult? result = await response.Content.ReadFromJsonAsync<UserResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        CompareUser(user, result);
    }

    // ---------------------------------------------------------------
    // CREATE /api/users
    // ---------------------------------------------------------------

    [Fact]
    public async Task CreateUser_WithoutToken_Unauthorized()
    {
        // Arrange
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage response = await client.PostAsJsonAsync("/users", CreateUserRequest());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    public async Task CreateUser_Forbidden(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);

        // Act
        HttpResponseMessage response = await client.PostAsJsonAsync("/users", CreateUserRequest());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("testtesttesttesttesttesttesttesttesttesttesttesttest")]
    public async Task CreateUser_UsernameIncorrect_BadRequest(string username)
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserRequest user = CreateUserRequest(username);

        // Act
        HttpResponseMessage response = await client.PostAsJsonAsync("/users", user);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.BadRequest);
        result.MoreInfo.ShouldBe("Username length must be greater than 0 or less 51 characters.");
    }

    [Theory]
    [InlineData("testtest")]
    [InlineData("Short-Pw-1!")]
    [InlineData("no-uppercase-1!")]
    [InlineData("NO-LOWERCASE-1!")]
    [InlineData("No-Digits-Here!")]
    [InlineData("NoSpecial1Chars")]
    [InlineData(TooLongPassword)]
    public async Task CreateUser_PasswordIncorrect_BadRequest(string password)
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserRequest user = CreateUserRequest(password: password);

        // Act
        HttpResponseMessage response = await client.PostAsJsonAsync("/users", user);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.BadRequest);
        result.MoreInfo.ShouldBe(UniVereinPasswordValidator.Message);
    }

    [Fact]
    public async Task CreateUser_MailIncorrect_BadRequest()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserRequest user = CreateUserRequest(mail: "testtesttesttesttesttesttesttesttesttesttesttesttest");

        // Act
        HttpResponseMessage response = await client.PostAsJsonAsync("/users", user);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.BadRequest);
        result.MoreInfo.ShouldBe("Email length must be less 50 characters.");
    }

    [Fact]
    public async Task CreateUser_WithDuplicateUsername_Conflict()
    {
        HttpClient client = CreateAdminClient();
        UserEntity userEntity = await CreateUserEntity();
        UserRequest userRequest = CreateUserRequest(userEntity.Username);

        // Act
        HttpResponseMessage response = await client.PostAsJsonAsync("/users", userRequest);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.Conflict);
        result.MoreInfo.ShouldBe("User with same name already exists. Try a other name.");
    }

    [Fact]
    public async Task CreateUser_Success()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserRequest request = CreateUserRequest();

        // Act
        HttpResponseMessage response = await client.PostAsJsonAsync("/users", request);
        UserResult? result = await response.Content.ReadFromJsonAsync<UserResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        result.ShouldNotBeNull();
        result.Username.ShouldBe(request.Username);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FirstOrDefaultAsync(u => u.Username == result.Username);
            user.ShouldNotBeNull();
            CompareUser(user, result);
        });
    }

    // ---------------------------------------------------------------
    // UPDATE /api/members/{id}
    // ---------------------------------------------------------------

    [Fact]
    public async Task UpdateUser_WithoutToken_Unauthorized()
    {
        // Arrange
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage response =
            await client.PatchAsJsonAsync($"/users/{Guid.NewGuid()}", CreateUpdateUserRequest());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    public async Task UpdateUser_Forbidden(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);

        // Act
        HttpResponseMessage response =
            await client.PatchAsJsonAsync($"/users/{Guid.NewGuid()}", CreateUpdateUserRequest());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task UpdateUser_NotFound()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response =
            await client.PatchAsJsonAsync($"/users/{Guid.NewGuid()}", CreateUpdateUserRequest());
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.NotFound);
        result.ErrorMessage.ShouldBe("User not found.");
    }

    [Fact]
    public async Task UpdateUser_UsernameToLong_BadRequest()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserEntity userEntity = await CreateUserEntity();
        UserUpdateRequest request = CreateUpdateUserRequest("testtesttesttesttesttesttesttesttesttesttesttesttest");

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{userEntity.Id}", request);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.BadRequest);
        result.MoreInfo.ShouldBe("Username length must be greater than 0 or less 51 characters.");
    }

    [Fact]
    public async Task UpdateUser_MailToLong_BadRequest()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserEntity userEntity = await CreateUserEntity();
        UserUpdateRequest request =
            CreateUpdateUserRequest(mail: "testtesttesttesttesttesttesttesttesttesttesttesttest");

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{userEntity.Id}", request);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.BadRequest);
        result.MoreInfo.ShouldBe("Email length must be less 51 characters.");
    }

    [Fact]
    public async Task UpdateUser_WithDuplicateUsername_Conflict()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserEntity firstUserEntity = await CreateUserEntity();
        UserEntity testUser = await CreateUserEntity();
        UserUpdateRequest request = CreateUpdateUserRequest(firstUserEntity.Username);

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{testUser.Id}", request);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.Conflict);
        result.MoreInfo.ShouldBe("User with same name already exists. Try a other name.");
    }

    [Theory]
    [InlineData("testtest")]
    [InlineData("Short-Pw-1!")]
    [InlineData("no-uppercase-1!")]
    [InlineData("NO-LOWERCASE-1!")]
    [InlineData("No-Digits-Here!")]
    [InlineData("NoSpecial1Chars")]
    [InlineData(TooLongPassword)]
    public async Task UpdateUser_PasswordIncorrect_BadRequest(string password)
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserEntity userEntity = await CreateUserEntity();
        UserUpdateRequest request = CreateUpdateUserRequest(password: password);

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{userEntity.Id}", request);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.BadRequest);
        result.MoreInfo.ShouldBe(UniVereinPasswordValidator.Message);
    }

    [Fact]
    public async Task UpdateUser_Success()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserEntity userEntity = await CreateUserEntity();
        UserUpdateRequest request = CreateUpdateUserRequest();

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{userEntity.Id}", request);
        UserResult? result = await response.Content.ReadFromJsonAsync<UserResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        result.Username.ShouldBe(request.Username);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FirstOrDefaultAsync(u => u.Username == result.Username);
            user.ShouldNotBeNull();
            CompareUser(user, result);
        });
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    public async Task UpdateUser_OwnRoleAsAdmin_Forbidden(UserRole requestedRole)
    {
        // Arrange
        (HttpClient client, Guid adminId) = await CreateUserAndClientAsync(UserRole.ADMIN, "self-role");
        UserUpdateRequest request = new() { Role = requestedRole };

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{adminId}", request);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.Forbidden);

        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(adminId);
            user.ShouldNotBeNull();
            user.Role.ShouldBe(UserRole.ADMIN);
            user.Username.ShouldBe("self-role");
        });
    }

    [Fact]
    public async Task UpdateUser_OwnAccountWithUnchangedRole_UpdatesOtherFields()
    {
        // Arrange
        HttpClient client = CreateAdminClient();
        await CreateUserEntity(id: UserId, role: UserRole.ADMIN);
        UserUpdateRequest request = CreateUpdateUserRequest(username: "self-all-fields", password: "New-Password-123",
            mail: "self-new@gmail.com");
        request.Role = UserRole.ADMIN;

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{UserId}", request);
        UserResult? result = await response.Content.ReadFromJsonAsync<UserResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        result.Username.ShouldBe("self-all-fields");
        result.Email.ShouldBe("self-new@gmail.com");
        result.Role.ShouldBe(UserRole.ADMIN);

        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(UserId);
            user.ShouldNotBeNull();
            user.Username.ShouldBe("self-all-fields");
            user.Role.ShouldBe(UserRole.ADMIN);
            PasswordCheck.Verify("New-Password-123", user.PasswordHash!).ShouldBeTrue();
        });
    }

    [Fact]
    public async Task UpdateUser_OwnUsernameWithoutRoleChange_Success()
    {
        // Arrange
        (HttpClient client, Guid adminId) = await CreateUserAndClientAsync(UserRole.ADMIN, "self-update");
        UserUpdateRequest request = new() { Username = "self-update-renamed" };

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{adminId}", request);
        UserResult? result = await response.Content.ReadFromJsonAsync<UserResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        result.Username.ShouldBe("self-update-renamed");
        result.Role.ShouldBe(UserRole.ADMIN);
    }

    [Fact]
    public async Task UpdateUser_OtherAdminRole_Success()
    {
        // Arrange
        HttpClient client = CreateAdminClient();
        UserEntity otherAdmin = await CreateUserEntity(role: UserRole.ADMIN);
        UserUpdateRequest request = CreateUpdateUserRequest();

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{otherAdmin.Id}", request);
        UserResult? result = await response.Content.ReadFromJsonAsync<UserResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        result.Role.ShouldBe(UserRole.USER);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(otherAdmin.Id);
            user.ShouldNotBeNull();
            user.Role.ShouldBe(UserRole.USER);
        });
    }

    // ---------------------------------------------------------------
    // UPDATE /api/users/account
    // ---------------------------------------------------------------

    [Fact]
    public async Task UpdateAccountUser_WithoutToken_Unauthorized()
    {
        // Arrange
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/account", CreateUpdateUserRequest());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    [InlineData(UserRole.ADMIN)]
    public async Task UpdateAccountUser_UserDoesNotExist_Unauthorized(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        await DeleteActorUserPermanently();

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync("/users/account", CreateUpdateUserRequest());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_OfSoftDeletedUser_Unauthorized()
    {
        // Arrange
        (HttpClient deletedUserClient, Guid deletedUserId) = await CreateUserAndClientAsync(UserRole.ADMIN, "to-be-deleted");
        HttpClient admin = CreateClient(UserRole.ADMIN);
        MemberEntity member = await CreateMemberForTokenTests();

        // Act
        HttpResponseMessage beforeDelete = await deletedUserClient.GetAsync("/users/account");
        HttpResponseMessage deleteResponse = await admin.DeleteAsync($"/users/{deletedUserId}");
        HttpResponseMessage afterDeleteRead = await deletedUserClient.GetAsync("/users/account");
        HttpResponseMessage afterDeleteMutation = await deletedUserClient.DeleteAsync($"/members/{member.Id}");

        // Assert
        beforeDelete.StatusCode.ShouldBe(HttpStatusCode.OK);
        deleteResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        afterDeleteRead.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        afterDeleteMutation.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await WithDbContext(async db =>
        {
            MemberEntity? dbMember = await db.Members.IgnoreQueryFilters().FirstOrDefaultAsync(m => m.Id == member.Id);
            dbMember.ShouldNotBeNull();
            dbMember.DeletedAt.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Token_WithRoleThatDiffersFromDatabase_Unauthorized()
    {
        // Arrange
        (HttpClient client, Guid userId) = await CreateUserAndClientAsync(UserRole.ADMIN, "demoted-admin");

        // Act
        HttpResponseMessage beforeDemotion = await client.GetAsync("/users/account");
        await WithDbContext(async db =>
        {
            UserEntity user = await db.Users.SingleAsync(u => u.Id == userId);
            user.Role = UserRole.USER;
            await db.SaveChangesAsync();
        });
        HttpResponseMessage afterDemotion = await client.GetAsync("/users/account");

        // Assert
        beforeDemotion.StatusCode.ShouldBe(HttpStatusCode.OK);
        afterDemotion.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    [InlineData(UserRole.ADMIN)]
    public async Task UpdateAccountUser_UsernameToLong_BadRequest(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        await CreateUserEntity(id: UserId);
        UserUpdateRequest request = CreateUpdateUserRequest("testtesttesttesttesttesttesttesttesttesttesttesttest");

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync("/users/account", request);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.BadRequest);
        result.MoreInfo.ShouldBe("Username length must be greater than 0 or less 51 characters.");
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    [InlineData(UserRole.ADMIN)]
    public async Task UpdateAccountUser_WithDuplicateUsername_Conflict(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        UserEntity firstUserEntity = await CreateUserEntity();
        await CreateUserEntity(id: UserId);
        UserUpdateRequest request = CreateUpdateUserRequest(firstUserEntity.Username);

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync("/users/account", request);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.Conflict);
        result.MoreInfo.ShouldBe("User with same name already exists. Try a other name.");
    }

    [Theory]
    [InlineData(UserRole.USER, "testtest")]
    [InlineData(UserRole.USER, "NoSpecial1Chars")]
    [InlineData(UserRole.USER, TooLongPassword)]
    [InlineData(UserRole.FINANCIAL_MANAGER, "testtest")]
    [InlineData(UserRole.FINANCIAL_MANAGER, TooLongPassword)]
    [InlineData(UserRole.ADMIN, "testtest")]
    [InlineData(UserRole.ADMIN, TooLongPassword)]
    public async Task UpdateAccountUser_PasswordIncorrect_BadRequest(UserRole role, string password)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        await CreateUserEntity(id: UserId);
        UserUpdateRequest request = CreateUpdateUserRequest(password: password);

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/account", request);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.BadRequest);
        result.MoreInfo.ShouldBe(UniVereinPasswordValidator.Message);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    [InlineData(UserRole.ADMIN)]
    public async Task UpdateAccountUser_Success(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        await CreateUserEntity(id: UserId);
        UserUpdateRequest request = CreateUpdateUserRequest();

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/account", request);
        UserResult? result = await response.Content.ReadFromJsonAsync<UserResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        result.Username.ShouldBe(request.Username);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FirstOrDefaultAsync(u => u.Username == result.Username);
            user.ShouldNotBeNull();
            CompareUser(user, result);
        });
    }

    [Fact]
    public async Task UpdateAccountUser_RoleShouldBeNotChanged_Success()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        await CreateUserEntity(id: UserId, role: UserRole.ADMIN);
        UserUpdateRequest request = CreateUpdateUserRequest();

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/account", request);
        UserResult? result = await response.Content.ReadFromJsonAsync<UserResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        result.Username.ShouldBe(request.Username);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FirstOrDefaultAsync(u => u.Username == result.Username);
            user.ShouldNotBeNull();
            user.Role.ShouldNotBe((UserRole)request.Role!);
            user.Role.ShouldBe(UserRole.ADMIN);
            CompareUser(user, result);
        });
    }

    [Theory]
    [InlineData(UserRole.USER, null)]
    [InlineData(UserRole.USER, "")]
    [InlineData(UserRole.USER, "wrong-password-123")]
    [InlineData(UserRole.FINANCIAL_MANAGER, null)]
    [InlineData(UserRole.FINANCIAL_MANAGER, "wrong-password-123")]
    [InlineData(UserRole.ADMIN, null)]
    [InlineData(UserRole.ADMIN, "wrong-password-123")]
    public async Task UpdateAccountUser_CurrentPasswordMissingOrWrong_BadRequest(UserRole role, string? currentPassword)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        UserEntity userEntity = await CreateUserEntity(id: UserId);
        UserUpdateRequest request = CreateUpdateUserRequest(currentPassword: currentPassword);

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync("/users/account", request);
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        result.ShouldNotBeNull();
        result.MoreInfo.ShouldBe("Current password is incorrect.");
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(UserId);
            user.ShouldNotBeNull();
            user.PasswordHash.ShouldBe(userEntity.PasswordHash);
            user.Username.ShouldBe(userEntity.Username);
            user.FailedAttempts.ShouldBe(1);
        });
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    [InlineData(UserRole.ADMIN)]
    public async Task UpdateAccountUser_CorrectCurrentPassword_ChangesPassword(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        await CreateUserEntity(id: UserId);
        UserUpdateRequest request = CreateUpdateUserRequest(password: "New-Password-123");

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync("/users/account", request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(UserId);
            user.ShouldNotBeNull();
            PasswordCheck.Verify("New-Password-123", user.PasswordHash!).ShouldBeTrue();
            user.FailedAttempts.ShouldBe(0);
        });
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    [InlineData(UserRole.ADMIN)]
    public async Task UpdateAccountUser_WithoutPasswordChange_NoCurrentPasswordRequired(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);
        UserEntity userEntity = await CreateUserEntity(id: UserId);
        UserUpdateRequest request = new() { Username = "renamed-without-password" };

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync("/users/account", request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(UserId);
            user.ShouldNotBeNull();
            user.Username.ShouldBe("renamed-without-password");
            user.PasswordHash.ShouldBe(userEntity.PasswordHash);
        });
    }

    [Fact]
    public async Task UpdateAccountUser_TooManyWrongCurrentPasswords_Forbidden()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.USER);
        await CreateUserEntity(id: UserId);
        UserUpdateRequest wrongRequest = CreateUpdateUserRequest(currentPassword: "wrong-password-123");

        for (int i = 0; i < 3; i++)
            (await client.PatchAsJsonAsync("/users/account", wrongRequest)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Act
        HttpResponseMessage response =
            await client.PatchAsJsonAsync("/users/account", CreateUpdateUserRequest(password: "New-Password-123"));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(UserId);
            user.ShouldNotBeNull();
            PasswordCheck.Verify(CurrentPassword, user.PasswordHash!).ShouldBeTrue();
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-password-123")]
    public async Task UpdateAccountUser_EmailChangeWithoutCorrectCurrentPassword_BadRequest(string? currentPassword)
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.USER);
        UserEntity userEntity = await CreateUserEntity(id: UserId);
        UserUpdateRequest request = new() { Email = "attacker@example.com", CurrentPassword = currentPassword };

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync("/users/account", request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(UserId);
            user.ShouldNotBeNull();
            user.Email.ShouldBe(userEntity.Email);
        });
    }

    [Fact]
    public async Task UpdateAccountUser_EmailChangeWithCorrectCurrentPassword_ChangesEmail()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.USER);
        UserEntity userEntity = await CreateUserEntity(id: UserId);
        UserUpdateRequest request = new() { Email = "new-address@example.com", CurrentPassword = CurrentPassword };

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync("/users/account", request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(UserId);
            user.ShouldNotBeNull();
            user.Email.ShouldNotBe(userEntity.Email);
        });
    }

    [Fact]
    public async Task UpdateAccountUser_UnchangedEmail_NeedsNoCurrentPassword()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.USER);
        UserEntity userEntity = await CreateUserEntity(id: UserId);
        string currentEmail = _cryptoService.Decrypt(userEntity.Email)!;
        UserUpdateRequest request = new() { Username = "renamed-same-mail", Email = currentEmail };

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync("/users/account", request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UpdateUser_AsAdminOtherUsersEmailWithoutCurrentPassword_ChangesEmail()
    {
        // Arrange
        HttpClient client = CreateAdminClient();
        UserEntity userEntity = await CreateUserEntity();
        UserUpdateRequest request = new() { Email = "changed-by-admin@example.com" };

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{userEntity.Id}", request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UpdateUser_AsAdminWithoutCurrentPassword_ChangesPassword()
    {
        // Arrange
        HttpClient client = CreateAdminClient();
        UserEntity userEntity = await CreateUserEntity();
        UserUpdateRequest request = CreateUpdateUserRequest(password: "Admin-Reset-123", currentPassword: null);

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{userEntity.Id}", request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(userEntity.Id);
            user.ShouldNotBeNull();
            PasswordCheck.Verify("Admin-Reset-123", user.PasswordHash!).ShouldBeTrue();
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-password-123")]
    public async Task UpdateUser_AsAdminOwnAccountCurrentPasswordMissingOrWrong_BadRequest(string? currentPassword)
    {
        // Arrange
        HttpClient client = CreateAdminClient();
        UserEntity userEntity = await CreateUserEntity(id: UserId, role: UserRole.ADMIN);
        UserUpdateRequest request = CreateUpdateUserRequest(password: "New-Password-123", currentPassword: currentPassword);
        request.Role = null;

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{UserId}", request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(UserId);
            user.ShouldNotBeNull();
            user.PasswordHash.ShouldBe(userEntity.PasswordHash);
            user.FailedAttempts.ShouldBe(1);
        });
    }

    [Fact]
    public async Task UpdateUser_AsAdminOwnAccountCorrectCurrentPassword_ChangesPassword()
    {
        // Arrange
        HttpClient client = CreateAdminClient();
        await CreateUserEntity(id: UserId, role: UserRole.ADMIN);
        UserUpdateRequest request = CreateUpdateUserRequest(password: "New-Password-123");
        request.Role = null;

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{UserId}", request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(UserId);
            user.ShouldNotBeNull();
            PasswordCheck.Verify("New-Password-123", user.PasswordHash!).ShouldBeTrue();
        });
    }

    // ---------------------------------------------------------------
    // DELETE /api/members/{id}
    // ---------------------------------------------------------------

    [Fact]
    public async Task DeleteUser_WithoutToken_Unauthorized()
    {
        // Arrange
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage response = await client.DeleteAsync($"/users/{Guid.NewGuid()}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    public async Task DeleteUser_Forbidden(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);

        // Act
        HttpResponseMessage response = await client.DeleteAsync($"/users/{Guid.NewGuid()}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeleteUser_NotFound()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response = await client.DeleteAsync($"/users/{Guid.NewGuid()}");
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.NotFound);
        result.ErrorMessage.ShouldBe("User not found.");
    }

    [Fact]
    public async Task DeleteUser_AsAdmin_ReturnsNoOk()
    {
        HttpClient client = CreateAdminClient();
        UserEntity userEntity = await CreateUserEntity();

        // Act
        HttpResponseMessage response = await client.DeleteAsync($"/users/{userEntity.Id}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteUser_SelfAsAdmin_Forbidden()
    {
        // Arrange
        (HttpClient client, Guid adminId) = await CreateUserAndClientAsync(UserRole.ADMIN, "self-admin");

        // Act
        HttpResponseMessage response = await client.DeleteAsync($"/users/{adminId}");
        ErrorDetailsResult? result =
            await response.Content.ReadFromJsonAsync<ErrorDetailsResult>(_jsonSerializerOptions);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe((int)HttpStatusCode.Forbidden);

        await WithDbContext(async db =>
        {
            UserEntity? user = await db.Users.FindAsync(adminId);
            user.ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task CreateUser_WritesAuditLogWithoutPassword()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserRequest request = CreateUserRequest();

        // Act
        HttpResponseMessage response = await client.PostAsJsonAsync("/users", request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        await WithDbContext(async db =>
        {
            AuditLogEntity? auditLog = await db.AuditLogs.FirstOrDefaultAsync(l =>
                l.Entity == nameof(UserEntity) && l.Data.Contains(request.Username!));
            auditLog.ShouldNotBeNull();
            auditLog!.Action.ShouldBe(nameof(AuditLogActions.CREATE));
            auditLog.Data.ShouldNotContain(request.Password!);
        });
    }

    [Fact]
    public async Task UpdateUser_RoleChange_WritesAuditLog()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        UserEntity userEntity = await CreateUserEntity(role: UserRole.USER);

        // Act
        HttpResponseMessage response = await client.PatchAsJsonAsync($"/users/{userEntity.Id}",
            new UserUpdateRequest { Role = UserRole.FINANCIAL_MANAGER });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await WithDbContext(async db =>
        {
            AuditLogEntity? auditLog = await db.AuditLogs.FirstOrDefaultAsync(l =>
                l.Entity == nameof(UserEntity) && l.Data.Contains(userEntity.Id.ToString()));
            auditLog.ShouldNotBeNull();
            auditLog!.Action.ShouldBe(nameof(AuditLogActions.UPDATE));
            auditLog.Data.ShouldContain("role");
            auditLog.Data.ShouldContain(nameof(UserRole.FINANCIAL_MANAGER));
        });
    }

    [Fact]
    public async Task DeleteUser_WritesAuditLog()
    {
        // Arrange
        HttpClient client = CreateAdminClient();
        UserEntity userEntity = await CreateUserEntity();

        // Act
        HttpResponseMessage response = await client.DeleteAsync($"/users/{userEntity.Id}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await WithDbContext(async db =>
        {
            AuditLogEntity? auditLog = await db.AuditLogs.FirstOrDefaultAsync(l =>
                l.Entity == nameof(UserEntity) && l.Data.Contains(userEntity.Id.ToString()));
            auditLog.ShouldNotBeNull();
            auditLog!.Action.ShouldBe(nameof(AuditLogActions.SOFT_DELETE));
        });
    }

    // ---------------------------------------------------------------
    // Helper functions
    // ---------------------------------------------------------------

    private async Task DeleteActorUserPermanently()
    {
        await WithDbContext(async db =>
        {
            db.Users.RemoveRange(db.Users.IgnoreQueryFilters().Where(u => u.Id == UserId));
            await db.ForceSaveChangesAsync();
        });
    }

    private async Task<MemberEntity> CreateMemberForTokenTests()
    {
        Guid memberId = Guid.NewGuid();
        MemberEntity member = new()
        {
            Id = memberId,
            MandateId = memberId.ToString(),
            Gender = Gender.MALE,
            FirstName = Guid.NewGuid().ToString(),
            LastName = Guid.NewGuid().ToString(),
            BirthdayEncrypted = _cryptoService.Encrypt(DateTimeOffset.UtcNow),
            StreetEncrypted = _cryptoService.Encrypt("street"),
            PostalCode = "24103",
            City = "Kiel",
            CountryCode = "DE",
            EmailEncrypted = _cryptoService.Encrypt("token-test@test.de"),
            EmailHash = _cryptoService.Hash("token-test@test.de"),
            PhoneEncrypted = _cryptoService.Encrypt("01512345678"),
            BulkMail = BulkMail.ALLOWED,
            StartOfStudies = DateTimeOffset.UtcNow,
            AcademicDegree = AcademicDegree.BA,
            CourseOfStudy = "IT",
            TaskWithinTheClub = TaskWithinTheClub.MEMBER,
            MemberCategoryId = Guid.Parse(TestCategoryIds.Alumni),
            EntryDate = DateTimeOffset.UtcNow
        };

        await WithDbContext(async db =>
        {
            await db.Members.AddAsync(member);
            await db.SaveChangesAsync();
        });

        return member;
    }

    private async Task<UserEntity> CreateUserEntity(Guid? id = null, string? username = null, UserRole? role = null)
    {
        UserEntity userEntity = new()
        {
            Id = id ?? Guid.NewGuid(),
            Username = username ?? Guid.NewGuid().ToString(),
            PasswordHash = CryptoService.HashPassword(CurrentPassword),
            Email = _cryptoService.Encrypt("test@gmail.com"),
            Role = role ?? UserRole.USER,
        };

        await WithDbContext(async db =>
        {
            UserEntity? existing = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == userEntity.Id);
            if (existing == null)
            {
                await db.Users.AddAsync(userEntity);
            }
            else
            {
                existing.Username = userEntity.Username;
                existing.PasswordHash = userEntity.PasswordHash;
                existing.Email = userEntity.Email;
                existing.DeletedAt = null;
                if (role != null)
                    existing.Role = userEntity.Role;
                userEntity.Role = existing.Role;
            }

            await db.SaveChangesAsync();
        });

        return userEntity;
    }

    private void CompareUser(UserEntity entity, UserResult result)
    {
        entity.Id.ShouldBe(result.Id);
        entity.Username.ShouldBe(result.Username);
        entity.Role.ShouldBe(result.Role);
        _cryptoService.Decrypt(entity.Email).ShouldBe(result.Email);
    }

    private UserRequest CreateUserRequest(string? username = null, string? password = null, string? mail = null)
    {
        return new UserRequest()
        {
            Username = username ?? Guid.NewGuid().ToString(),
            Password = password ?? ValidPassword,
            Email = mail ?? "test@gmail.com",
            Role = UserRole.USER
        };
    }

    private UserUpdateRequest CreateUpdateUserRequest(string? username = null, string? password = null,
        string? mail = null, string? currentPassword = CurrentPassword)
    {
        return new UserUpdateRequest()
        {
            Username = username ?? Guid.NewGuid().ToString(),
            Password = password ?? ValidPassword,
            CurrentPassword = currentPassword,
            Email = mail ?? "test2@gmail.com",
            Role = UserRole.USER
        };
    }
}