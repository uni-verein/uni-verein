using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using UniVerein.Api.Models;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Services;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class NumberingConcurrencyTests : IAsyncLifetime
{
    private static readonly DateTime PaymentDate = new(DateTime.UtcNow.Year, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly string _serverConnection = Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable) ?? string.Empty;
    private readonly string _databaseName = $"uv_numbering_{Guid.NewGuid():N}";
    private string _connection = string.Empty;
    private PostgresApplicationFactory? _factory;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        await using (NpgsqlConnection server = new(_serverConnection))
        {
            await server.OpenAsync();
            await using NpgsqlCommand create = new($"CREATE DATABASE \"{_databaseName}\"", server);
            await create.ExecuteNonQueryAsync();
        }

        _connection = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _databaseName, MaxPoolSize = 40 }.ToString();
        await using (AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_connection).Options, TimeProvider.System))
            await db.Database.MigrateAsync();

        _factory = new PostgresApplicationFactory(_connection);
    }

    public async Task DisposeAsync()
    {
        if (_factory != null)
            await _factory.DisposeAsync();

        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        NpgsqlConnection.ClearAllPools();
        await using NpgsqlConnection server = new(_serverConnection);
        await server.OpenAsync();
        await using NpgsqlCommand drop = new($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", server);
        await drop.ExecuteNonQueryAsync();
    }

    [PostgresFact]
    public async Task BookingNumbers_TwoTenantsBookingAtTheSameTime_EachGetsItsOwnGapFreeSequence()
    {
        // Arrange
        Guid other = await CreateTenantAsync();
        List<(Guid TenantId, Guid IncomeId)> incomes = [];
        foreach (Guid tenantId in new[] { TenantEntity.DefaultId, other })
            incomes.AddRange((await SeedPaidIncomesAsync(tenantId, 12)).Select(id => (tenantId, id)));

        // Act
        List<Exception> failures = await RunConcurrentlyAsync(incomes.Select<(Guid TenantId, Guid IncomeId), Func<Task>>(x =>
            () => AssignIncomeNumberAsync(x.TenantId, x.IncomeId)));

        // Assert
        failures.ShouldBeEmpty();
        foreach (Guid tenantId in new[] { TenantEntity.DefaultId, other })
            (await SequencesAsync(tenantId, BookingKind.INCOME)).ShouldBe(Enumerable.Range(1, 12));
    }

    [PostgresFact]
    public async Task BookingNumbers_ManyParallelPaymentsInOneTenant_GetNoGapAndNoDuplicate()
    {
        // Arrange
        List<Guid> incomes = await SeedPaidIncomesAsync(TenantEntity.DefaultId, 40);
        List<Guid> receipts = await SeedPaidReceiptsAsync(TenantEntity.DefaultId, 20);

        // Act
        IEnumerable<Func<Task>> work = incomes.Select<Guid, Func<Task>>(id => () => AssignIncomeNumberAsync(TenantEntity.DefaultId, id))
            .Concat(receipts.Select<Guid, Func<Task>>(id => () => AssignReceiptNumberAsync(TenantEntity.DefaultId, id)));
        List<Exception> failures = await RunConcurrentlyAsync(work);

        // Assert
        failures.ShouldBeEmpty();
        (await SequencesAsync(TenantEntity.DefaultId, BookingKind.INCOME)).ShouldBe(Enumerable.Range(1, 40));
        (await SequencesAsync(TenantEntity.DefaultId, BookingKind.EXPENSE)).ShouldBe(Enumerable.Range(1, 20));
    }

    [PostgresFact]
    public async Task BookingNumbers_AssigningTheSamePaymentTwiceAtTheSameTime_KeepsOneNumber()
    {
        // Arrange
        Guid incomeId = (await SeedPaidIncomesAsync(TenantEntity.DefaultId, 1)).Single();

        // Act
        List<Exception> failures = await RunConcurrentlyAsync(Enumerable.Range(0, 8)
            .Select<int, Func<Task>>(_ => () => AssignIncomeNumberAsync(TenantEntity.DefaultId, incomeId)));

        // Assert
        failures.ShouldBeEmpty();
        (await SequencesAsync(TenantEntity.DefaultId, BookingKind.INCOME)).ShouldBe([1]);
    }

    [PostgresFact]
    public async Task Acknowledgements_ManyParallelIssuesInOneTenant_GetNoGapAndNoDuplicate()
    {
        // Arrange
        List<Guid> incomes = await SeedPaidIncomesAsync(TenantEntity.DefaultId, 30);

        // Act
        List<Exception> failures = await RunConcurrentlyAsync(incomes.Select<Guid, Func<Task>>(id =>
            () => IssueAcknowledgementAsync(TenantEntity.DefaultId, id)));

        // Assert
        failures.ShouldBeEmpty();
        (await AcknowledgementSequencesAsync(TenantEntity.DefaultId)).ShouldBe(Enumerable.Range(1, 30));
    }

    [PostgresFact]
    public async Task Acknowledgements_TwoTenantsIssuingAtTheSameTime_EachGetsItsOwnGapFreeSequence()
    {
        // Arrange
        Guid other = await CreateTenantAsync();
        List<(Guid TenantId, Guid IncomeId)> incomes = [];
        foreach (Guid tenantId in new[] { TenantEntity.DefaultId, other })
            incomes.AddRange((await SeedPaidIncomesAsync(tenantId, 10)).Select(id => (tenantId, id)));

        // Act
        List<Exception> failures = await RunConcurrentlyAsync(incomes.Select<(Guid TenantId, Guid IncomeId), Func<Task>>(x =>
            () => IssueAcknowledgementAsync(x.TenantId, x.IncomeId)));

        // Assert
        failures.ShouldBeEmpty();
        foreach (Guid tenantId in new[] { TenantEntity.DefaultId, other })
            (await AcknowledgementSequencesAsync(tenantId)).ShouldBe(Enumerable.Range(1, 10));
    }

    [PostgresFact]
    public async Task Acknowledgements_IssuingTheSameIncomeTwiceAtTheSameTime_KeepsOneAcknowledgement()
    {
        // Arrange
        Guid incomeId = (await SeedPaidIncomesAsync(TenantEntity.DefaultId, 1)).Single();

        // Act
        List<Exception> failures = await RunConcurrentlyAsync(Enumerable.Range(0, 8)
            .Select<int, Func<Task>>(_ => () => IssueAcknowledgementAsync(TenantEntity.DefaultId, incomeId)));

        // Assert
        failures.ShouldBeEmpty();
        (await AcknowledgementSequencesAsync(TenantEntity.DefaultId)).ShouldBe([1]);
    }

    [PostgresFact]
    public async Task MemberNumbers_ManyParallelCreationsInOneTenant_GetNoGapAndNoDuplicate()
    {
        // Arrange
        Guid categoryId = await SeedReferenceDataAsync(TenantEntity.DefaultId);

        // Act
        List<Exception> failures = await RunConcurrentlyAsync(Enumerable.Range(0, 25)
            .Select<int, Func<Task>>(i => () => CreateMemberAsync(TenantEntity.DefaultId, categoryId, i)));

        // Assert
        failures.ShouldBeEmpty();
        (await MemberNumbersAsync(TenantEntity.DefaultId)).ShouldBe(Enumerable.Range(1, 25));
    }

    [PostgresFact]
    public async Task MemberNumbers_TwoTenantsCreatingAtTheSameTime_EachStartsAtOne()
    {
        // Arrange
        Guid other = await CreateTenantAsync();
        Guid categoryA = await SeedReferenceDataAsync(TenantEntity.DefaultId);
        Guid categoryB = await SeedReferenceDataAsync(other);

        // Act
        List<Exception> failures = await RunConcurrentlyAsync(Enumerable.Range(0, 10).SelectMany(i => new Func<Task>[]
        {
            () => CreateMemberAsync(TenantEntity.DefaultId, categoryA, i),
            () => CreateMemberAsync(other, categoryB, i)
        }));

        // Assert
        failures.ShouldBeEmpty();
        (await MemberNumbersAsync(TenantEntity.DefaultId)).ShouldBe(Enumerable.Range(1, 10));
        (await MemberNumbersAsync(other)).ShouldBe(Enumerable.Range(1, 10));
    }

    private IServiceScope TenantScope(Guid tenantId)
    {
        return _factory!.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
    }

    private async Task<Guid> CreateTenantAsync()
    {
        Guid tenantId = Guid.NewGuid();
        await using NpgsqlConnection npgsql = new(_connection);
        await npgsql.OpenAsync();
        await using NpgsqlCommand command = new(
            $"INSERT INTO \"Tenants\" (id, created_at, name) VALUES ('{tenantId}', now(), 'Other')", npgsql);
        await command.ExecuteNonQueryAsync();
        return tenantId;
    }

    private async Task<Guid> SeedReferenceDataAsync(Guid tenantId)
    {
        using IServiceScope scope = TenantScope(tenantId);
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        await scope.ServiceProvider.GetRequiredService<IReferenceDataSeeder>().SeedAsync(repo);
        return (await repo.Query<MemberCategoryEntity>().FirstAsync()).Id;
    }

    private async Task<List<Guid>> SeedPaidIncomesAsync(Guid tenantId, int count)
    {
        using IServiceScope scope = TenantScope(tenantId);
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        IncomeCategoryEntity category = new() { Id = Guid.NewGuid(), Name = "Spenden" };
        repo.Add(category);
        List<Guid> ids = [];
        for (int i = 0; i < count; i++)
        {
            IncomeEntity income = new()
            {
                Id = Guid.NewGuid(),
                CategoryId = category.Id,
                Payer = $"Spender {i}",
                Amount = 10 + i,
                IncomeDate = PaymentDate,
                Paid = DateTimeOffset.UtcNow,
                PaymentDate = PaymentDate
            };
            repo.Add(income);
            ids.Add(income.Id);
        }

        await repo.SaveChangesAsync();
        return ids;
    }

    private async Task<List<Guid>> SeedPaidReceiptsAsync(Guid tenantId, int count)
    {
        using IServiceScope scope = TenantScope(tenantId);
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        UserEntity user = new()
        {
            Id = Guid.NewGuid(),
            Username = $"user-{Guid.NewGuid():N}",
            PasswordHash = "hash",
            SecurityStamp = "stamp",
            Role = UserRole.ADMIN
        };
        repo.Add(user);
        List<Guid> ids = [];
        for (int i = 0; i < count; i++)
        {
            ReceiptEntity receipt = new()
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Amount = 5 + i,
                ReceiptDate = PaymentDate,
                PaymentMethod = ReceiptPaymentMethod.CASH,
                Paid = DateTimeOffset.UtcNow,
                PaymentDate = PaymentDate
            };
            repo.Add(receipt);
            ids.Add(receipt.Id);
        }

        await repo.SaveChangesAsync();
        return ids;
    }

    private async Task AssignIncomeNumberAsync(Guid tenantId, Guid incomeId)
    {
        using IServiceScope scope = TenantScope(tenantId);
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        IncomeEntity income = await repo.Query<IncomeEntity>().FirstAsync(x => x.Id == incomeId);
        await scope.ServiceProvider.GetRequiredService<BookingNumberService>().TryAssignIncomeAsync(income, PaymentDate);
    }

    private async Task AssignReceiptNumberAsync(Guid tenantId, Guid receiptId)
    {
        using IServiceScope scope = TenantScope(tenantId);
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        ReceiptEntity receipt = await repo.Query<ReceiptEntity>().FirstAsync(x => x.Id == receiptId);
        await scope.ServiceProvider.GetRequiredService<BookingNumberService>().TryAssignReceiptAsync(receipt, PaymentDate);
    }

    private async Task IssueAcknowledgementAsync(Guid tenantId, Guid incomeId)
    {
        using IServiceScope scope = TenantScope(tenantId);
        AcknowledgementIssueResult result = await scope.ServiceProvider.GetRequiredService<AcknowledgementService>()
            .IssueAsync(IncomeSource.MANUAL, incomeId);
        result.Outcome.ShouldBeOneOf(AcknowledgementOutcome.ISSUED, AcknowledgementOutcome.EXISTING);
    }

    private async Task CreateMemberAsync(Guid tenantId, Guid categoryId, int index)
    {
        using IServiceScope scope = TenantScope(tenantId);
        MemberCreationResult result = await scope.ServiceProvider.GetRequiredService<MemberService>().CreateMemberAsync(new MemberCreationInput
        {
            FirstName = "Max",
            LastName = $"Mustermann {index}",
            Email = $"member-{index}-{tenantId:N}@example.org",
            Birthday = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero),
            StartOfStudies = new DateTimeOffset(2020, 10, 1, 0, 0, 0, TimeSpan.Zero),
            EntryDate = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
            CountryCode = "DE",
            MemberCategoryId = categoryId
        });
        result.Status.ShouldBe(MemberCreationStatus.SUCCESS);
    }

    private async Task<List<int>> SequencesAsync(Guid tenantId, BookingKind kind)
    {
        using IServiceScope scope = TenantScope(tenantId);
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        return await repo.Query<BookingNumberEntity>().Where(x => x.Kind == kind).OrderBy(x => x.Sequence)
            .Select(x => x.Sequence).ToListAsync();
    }

    private async Task<List<int>> AcknowledgementSequencesAsync(Guid tenantId)
    {
        using IServiceScope scope = TenantScope(tenantId);
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        return await repo.Query<PaymentAcknowledgementEntity>().OrderBy(x => x.Sequence).Select(x => x.Sequence).ToListAsync();
    }

    private async Task<List<int>> MemberNumbersAsync(Guid tenantId)
    {
        using IServiceScope scope = TenantScope(tenantId);
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        return await repo.Query<MemberEntity>().OrderBy(x => x.MemberNumber).Select(x => x.MemberNumber).ToListAsync();
    }

    private static async Task<List<Exception>> RunConcurrentlyAsync(IEnumerable<Func<Task>> work)
    {
        TaskCompletionSource start = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<Task<Exception?>> tasks = work.Select(async Task<Exception?> (action) =>
        {
            await start.Task;
            try
            {
                await action();
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }).ToList();

        start.SetResult();
        Exception?[] results = await Task.WhenAll(tasks);
        return results.OfType<Exception>().ToList();
    }
}
