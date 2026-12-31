using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetArchTest.Rules;
using Shouldly;
using UniVerein.Api;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class TenantArchitectureTests : IntegrationTestBase
{
    private static readonly Assembly HostAssembly = typeof(Program).Assembly;
    private static readonly Assembly CoreAssembly = typeof(TenantContext).Assembly;
    private static readonly Assembly AbstractionsAssembly = typeof(ITenantContext).Assembly;
    private static readonly Assembly DalAssembly = typeof(AppDbContext).Assembly;
    private static readonly Type[] TenantStateTypes = [typeof(TenantContext), typeof(ITenantContext), typeof(TenantRepository)];

    public TenantArchitectureTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    [Fact]
    public void TheApiAssembly_NeverTouchesTheDbContextDirectly()
    {
        // Act
        TestResult result = Types.InAssemblies([HostAssembly, CoreAssembly, AbstractionsAssembly])
            .That().DoNotResideInNamespace("UniVerein.Api.Migrations")
            .ShouldNot().HaveDependencyOn(typeof(AppDbContext).FullName!)
            .GetResult();
        int usersOfTheRepository = Types.InAssembly(CoreAssembly).That().HaveDependencyOn(typeof(TenantRepository).FullName!).GetTypes().Count();

        // Assert
        result.FailingTypeNames.ShouldBeNull();
        usersOfTheRepository.ShouldBeGreaterThan(20);
    }

    [Fact]
    public void TheDbContext_IsNeverCreatedWithNewOutsideTheDataLayerSetup()
    {
        // Arrange
        string[] allowed = [nameof(DatabaseAdministration), "DataServiceCollectionExtensions", "DesignTimeDbContextFactory"];
        List<string> creators = [];
        CreatesDbContext(typeof(TenantArchitectureTests).GetMethod(nameof(CreateDbContextForTheScannerCheck), BindingFlags.NonPublic | BindingFlags.Static)!)
            .ShouldBeTrue("The scanner must recognise a creation of the DbContext.");

        // Act
        foreach (Assembly assembly in new[] { HostAssembly, CoreAssembly, AbstractionsAssembly, DalAssembly })
            foreach (Type type in assembly.GetTypes().Where(t => !allowed.Contains(t.Name) && t.Namespace?.Contains("Migrations") != true))
                foreach (MethodBase method in type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                             .OfType<MethodBase>())
                    if (CreatesDbContext(method))
                        creators.Add($"{type.FullName}.{method.Name}");

        // Assert
        creators.ShouldBeEmpty();
    }

    [Fact]
    public void ControllersAndServices_NeverReadTheTenantContextDirectly()
    {
        // Act
        TestResult result = Types.InAssembly(CoreAssembly)
            .That().ResideInNamespace("UniVerein.Api.Controllers")
            .ShouldNot().HaveDependencyOnAny(typeof(TenantContext).FullName!, typeof(ITenantContext).FullName!)
            .GetResult();

        // Assert
        result.FailingTypeNames.ShouldBeNull();
    }

    [Fact]
    public void NoStaticMutableTenantStateExists()
    {
        // Act
        List<string> fields = [];
        foreach (Assembly assembly in new[] { HostAssembly, CoreAssembly, AbstractionsAssembly, DalAssembly })
            foreach (Type type in assembly.GetTypes().Where(t => !IsCompilerGenerated(t)))
                foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.IsLiteral || IsCompilerGenerated(field))
                        continue;

                    bool holdsTenantState = TenantStateTypes.Any(t => t.IsAssignableFrom(field.FieldType)) || IsAsyncLocal(field.FieldType);
                    bool mutableTenantValue = !field.IsInitOnly && (field.FieldType == typeof(TenantResolution) ||
                                                                   field.Name.Contains("tenant", StringComparison.OrdinalIgnoreCase) ||
                                                                   field.GetCustomAttribute<ThreadStaticAttribute>() != null);
                    if (holdsTenantState || mutableTenantValue)
                        fields.Add($"{type.FullName}.{field.Name}");
                }

        // Assert
        fields.ShouldBeEmpty();
    }

    [Fact]
    public void TheTenantContext_IsOnlyReachableThroughScopedServices()
    {
        // Arrange
        using Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> strict = Factory.WithWebHostBuilder(builder =>
            builder.UseDefaultServiceProvider(options =>
            {
                options.ValidateScopes = true;
                options.ValidateOnBuild = true;
            }));

        // Act
        Action build = () => _ = strict.Services;

        // Assert
        build.ShouldNotThrow();
        using IServiceScope scope = strict.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<TenantContext>());
        using IServiceScope other = strict.Services.CreateScope();
        other.ServiceProvider.GetRequiredService<TenantContext>().ShouldNotBeSameAs(scope.ServiceProvider.GetRequiredService<TenantContext>());
        Should.Throw<InvalidOperationException>(() => strict.Services.GetRequiredService<TenantContext>());
    }

    private static AppDbContext CreateDbContextForTheScannerCheck()
    {
        return new AppDbContext(null!, TimeProvider.System);
    }

    private static bool IsAsyncLocal(Type type)
    {
        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(AsyncLocal<>);
    }

    private static bool IsCompilerGenerated(MemberInfo member)
    {
        return member.GetCustomAttribute<CompilerGeneratedAttribute>() != null ||
               (member is Type type && type.DeclaringType != null && IsCompilerGenerated(type.DeclaringType));
    }

    private static bool CreatesDbContext(MethodBase method)
    {
        byte[]? il;
        try
        {
            il = method.GetMethodBody()?.GetILAsByteArray();
        }
        catch (Exception)
        {
            return false;
        }

        if (il == null)
            return false;

        for (int i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] != OpCodes.Newobj.Value)
                continue;

            try
            {
                if (method.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1), method.DeclaringType?.GenericTypeArguments, null) is ConstructorInfo ctor &&
                    ctor.DeclaringType == typeof(AppDbContext))
                    return true;
            }
            catch (Exception)
            {
            }
        }

        return false;
    }
}
