using Shouldly;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class TenantIsolationCoverageTests : IntegrationTestBase
{
    public TenantIsolationCoverageTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    [Fact]
    public void EveryEndpoint_HasATenantIsolationCaseOrAReasonWhyNot()
    {
        // Arrange
        IReadOnlyList<EndpointDescriptor> endpoints = EndpointInventory.Read(Factory.Services);

        // Act
        List<string> uncovered = endpoints
            .Where(x => !TenantIsolationCoverage.IsListSweep(x) &&
                        !TenantIsolationCoverage.HasForeignIdCase(x) &&
                        !TenantIsolationCoverage.Exempt.ContainsKey(TenantIsolationCoverage.Key(x.Method, x.Route)))
            .Select(x => TenantIsolationCoverage.Key(x.Method, x.Route))
            .ToList();

        // Assert
        uncovered.ShouldBeEmpty("Add a case to ForeignIdCases or an entry with a reason to TenantIsolationCoverage.Exempt.");
    }

    [Fact]
    public void TheExemptList_HoldsNoObsoleteOrDoubleCoveredEntries()
    {
        // Arrange
        IReadOnlyList<EndpointDescriptor> endpoints = EndpointInventory.Read(Factory.Services);
        HashSet<string> declared = endpoints.Select(x => TenantIsolationCoverage.Key(x.Method, x.Route)).ToHashSet();

        // Act
        List<string> obsolete = TenantIsolationCoverage.Exempt.Keys.Where(key => !declared.Contains(key)).ToList();
        List<string> doubled = endpoints
            .Where(x => TenantIsolationCoverage.Exempt.ContainsKey(TenantIsolationCoverage.Key(x.Method, x.Route)) &&
                        (TenantIsolationCoverage.IsListSweep(x) || TenantIsolationCoverage.HasForeignIdCase(x)))
            .Select(x => TenantIsolationCoverage.Key(x.Method, x.Route))
            .ToList();

        // Assert
        obsolete.ShouldBeEmpty();
        doubled.ShouldBeEmpty();
    }

    [Fact]
    public void EveryForeignIdCase_TargetsAnExistingEndpoint()
    {
        // Arrange
        HashSet<(string Method, string Shape)> declared = EndpointInventory.Read(Factory.Services)
            .Select(x => (x.Method, TenantIsolationCoverage.Shape(x.Route)))
            .ToHashSet();

        // Act
        List<string> unknown = ForeignIdCases.All
            .Where(x => !declared.Contains((x.Method, TenantIsolationCoverage.Shape(x.Path))))
            .Select(x => x.ToString())
            .Distinct()
            .ToList();

        // Assert
        unknown.ShouldBeEmpty();
    }
}
