using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class ForEachTenantTests : IntegrationTestBase
{
    public ForEachTenantTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    private IServiceScopeFactory ScopeFactory => Factory.Services.GetRequiredService<IServiceScopeFactory>();

    private static Guid TenantOf(IServiceProvider services) => services.GetRequiredService<ITenantContext>().TenantId;

    [Fact]
    public async Task ByDefault_TheTenantsRunOneAfterTheOther()
    {
        // Arrange
        await CreateTenantAsync();
        await CreateTenantAsync();
        int running = 0;
        List<int> runningAtStart = [];

        // Act
        await ScopeFactory.ForEachTenantAsync(async _ =>
        {
            runningAtStart.Add(Interlocked.Increment(ref running));
            await Task.Delay(20);
            Interlocked.Decrement(ref running);
        });

        // Assert
        runningAtStart.Count.ShouldBeGreaterThanOrEqualTo(3);
        runningAtStart.ShouldAllBe(x => x == 1);
    }

    [Fact]
    public async Task WithADegreeOfParallelism_TenantsRunAtTheSameTimeInTheirOwnScope()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        TaskCompletionSource bothRunning = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<Guid> seen = [];

        // Act
        await ScopeFactory.ForEachTenantAsync(async services =>
        {
            Guid tenantId = TenantOf(services);
            lock (seen)
            {
                seen.Add(tenantId);
                if (seen.Count == 2)
                    bothRunning.SetResult();
            }

            await bothRunning.Task.WaitAsync(TimeSpan.FromSeconds(10));
            TenantOf(services).ShouldBe(tenantId);
        }, maxDegreeOfParallelism: 2);

        // Assert
        seen.ShouldBe([TenantEntity.DefaultId, otherTenant], ignoreOrder: true);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AFailingTenant_DoesNotBlockTheOthers(int degree)
    {
        // Arrange
        await CreateTenantAsync();
        await CreateTenantAsync();
        List<Guid> succeeded = [];

        // Act
        InvalidOperationException error = await Should.ThrowAsync<InvalidOperationException>(() =>
            ScopeFactory.ForEachTenantAsync(services =>
            {
                if (TenantOf(services) == TenantEntity.DefaultId)
                    throw new InvalidOperationException("broken tenant");

                lock (succeeded)
                    succeeded.Add(TenantOf(services));
                return Task.CompletedTask;
            }, maxDegreeOfParallelism: degree));

        // Assert
        error.Message.ShouldBe("broken tenant");
        succeeded.Count.ShouldBe(2);
    }

    [Fact]
    public async Task SeveralFailingTenants_AreReportedTogether()
    {
        // Arrange
        await CreateTenantAsync();

        // Act
        AggregateException error = await Should.ThrowAsync<AggregateException>(() =>
            ScopeFactory.ForEachTenantAsync(_ => throw new InvalidOperationException("broken tenant")));

        // Assert
        error.InnerExceptions.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ADegreeBelowOne_IsRejected()
    {
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() =>
            ScopeFactory.ForEachTenantAsync(_ => Task.CompletedTask, maxDegreeOfParallelism: 0));
    }
}
