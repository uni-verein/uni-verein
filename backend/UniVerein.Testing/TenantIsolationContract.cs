using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UniVerein.Api.Tenancy;
using Xunit;

namespace UniVerein.Testing;

public abstract class TenantIsolationContract<TEntryPoint>
    where TEntryPoint : class
{
    private static readonly byte[] MinimalPdfBytes = Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF");

    private readonly TestTenantHosts _hosts = new();

    protected virtual IReadOnlyCollection<string> ExemptListRoutes => [];

    protected virtual void ConfigureServices(IServiceCollection services)
    {
    }

    protected virtual Task<string> ProvisionTenantAsync(IServiceProvider services, Guid tenantId, string name)
    {
        string host = $"{name.ToLowerInvariant()}-{tenantId:N}.example.test";
        _hosts.Add(host, tenantId);
        return Task.FromResult(host);
    }

    private protected TenantContractHost CreateHost(WebApplicationFactory<TEntryPoint> factory)
    {
        return TenantContractHost.Create(factory, _hosts, ConfigureServices, ProvisionTenantAsync);
    }

    private protected async Task<List<string>> CollectViolationsAsync(TenantContractHost host, string check)
    {
        ContractWorld world = await ContractWorld.CreateAsync(host);
        return check switch
        {
            TenantIsolationChecks.ForeignIds => await ForeignIdViolationsAsync(world),
            TenantIsolationChecks.Lists => await ListViolationsAsync(world),
            TenantIsolationChecks.AuditLog => await AuditLogViolationsAsync(world),
            TenantIsolationChecks.Receipts => await ReceiptViolationsAsync(world),
            TenantIsolationChecks.Hub => await HubViolationsAsync(world),
            _ => throw new ArgumentOutOfRangeException(nameof(check), check, null)
        };
    }

    private static async Task<List<string>> ForeignIdViolationsAsync(ContractWorld world)
    {
        // Arrange
        List<string> violations = [];
        HttpClient client = world.Host.ClientFor(world.Own);
        Dictionary<string, Guid> ids = new(world.OtherIds) { ["ownMember"] = world.OwnIds["ownMember"] };
        Dictionary<string, string> before = await SnapshotOtherAsync(world);
        before.Count(x => x.Value.Length > 0).ShouldBeGreaterThan(15);

        // Act & Assert
        foreach (EndpointCase endpoint in ForeignIdCases.All)
        {
            HttpResponseMessage response = await client.SendAsync(Request(endpoint, ids));
            if (!endpoint.Accepts(response.StatusCode))
                violations.Add($"{endpoint} answered {(int)response.StatusCode} instead of 404: {await response.Content.ReadAsStringAsync()}");
        }

        Dictionary<string, Guid> ownIds = new(ids);
        foreach ((string key, Guid id) in world.OwnIds)
            ownIds[key] = id;
        foreach (EndpointCase endpoint in ForeignIdCases.All.Where(x => x.RejectedAsInvalid))
        {
            HttpResponseMessage response = await client.SendAsync(Request(endpoint, ownIds));
            if (!response.IsSuccessStatusCode)
                violations.Add($"{endpoint} with ids of the own tenant answered {(int)response.StatusCode}, the rejection above proves nothing: {await response.Content.ReadAsStringAsync()}");
        }

        Dictionary<string, string> after = await SnapshotOtherAsync(world);
        violations.AddRange(before.Where(x => after[x.Key] != x.Value)
            .Select(x => $"The requests changed the {x.Key} rows of the other tenant."));
        return violations;
    }

    private static async Task<Dictionary<string, string>> SnapshotOtherAsync(ContractWorld world)
    {
        Dictionary<string, string> snapshot = [];
        await world.Host.WithTenantContext(world.Other.TenantId,
            async db => snapshot = await TenantDataSnapshot.ReadAsync(db, world.Other.TenantId));
        return snapshot;
    }

    private static HttpRequestMessage Request(EndpointCase endpoint, Dictionary<string, Guid> ids)
    {
        HttpRequestMessage request = new(new HttpMethod(endpoint.Method), ForeignIdCases.Fill(endpoint.Path, ids));
        if (endpoint.Method is "POST" or "PUT" or "PATCH")
            request.Content = new StringContent(ForeignIdCases.Fill(endpoint.Body, ids), Encoding.UTF8, "application/json");
        return request;
    }

    private protected async Task<List<string>> ListViolationsAsync(ContractWorld world)
    {
        // Arrange
        List<string> violations = [];
        HttpClient client = world.Host.ClientFor(world.Own);
        List<EndpointDescriptor> lists = world.Host.Endpoints()
            .Where(x => TenantIsolationCoverage.IsListSweep(x) &&
                        !TenantIsolationCoverage.Exempt.ContainsKey(TenantIsolationCoverage.Key(x.Method, x.Route)) &&
                        !ExemptListRoutes.Contains(x.Route))
            .ToList();
        lists.Count.ShouldBeGreaterThan(30);

        // Act & Assert
        foreach (EndpointDescriptor endpoint in lists)
        {
            HttpResponseMessage response = await client.GetAsync(endpoint.Route + RequiredQuery(endpoint.Route));
            string body = Readable(await response.Content.ReadAsByteArrayAsync());
            if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
                violations.Add($"GET {endpoint.Route} answered {(int)response.StatusCode}");

            violations.AddRange(world.OtherMarkers
                .Where(marker => body.Contains(marker, StringComparison.OrdinalIgnoreCase))
                .Select(marker => $"GET {endpoint.Route} shows '{marker}' of the other tenant"));
        }

        string members = await (await client.GetAsync("/members")).Content.ReadAsStringAsync();
        if (!members.Contains(ContractWorld.OwnMarker))
            violations.Add("GET /members does not show the own member, the check proves nothing");
        return violations;
    }

    private static string RequiredQuery(string route)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return route switch
        {
            "/calendar/events" => $"?from={Uri.EscapeDataString(now.AddDays(-1).ToString("O"))}&to={Uri.EscapeDataString(now.AddDays(30).ToString("O"))}",
            "/finance/eur" => $"?year={now.Year}",
            _ => string.Empty
        };
    }

    private static string Readable(byte[] content)
    {
        if (content is not [0x50, 0x4B, 0x03, 0x04, ..])
            return Encoding.UTF8.GetString(content);

        using ZipArchive archive = new(new MemoryStream(content), ZipArchiveMode.Read);
        StringBuilder text = new();
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using StreamReader reader = new(entry.Open(), Encoding.UTF8);
            text.AppendLine(reader.ReadToEnd());
        }

        return text.ToString();
    }

    private static async Task<List<string>> AuditLogViolationsAsync(ContractWorld world)
    {
        // Arrange
        List<string> violations = [];
        string own = $"audit-own-{world.Own.TenantId:N}";
        string other = $"audit-other-{world.Other.TenantId:N}";
        await world.AddAuditLogAsync(world.Own, own);
        await world.AddAuditLogAsync(world.Other, other);

        // Act
        string ownLog = await (await world.Host.ClientFor(world.Own).GetAsync("/audit?offset=0&limit=100")).Content.ReadAsStringAsync();
        string otherLog = await (await world.Host.ClientFor(world.Other).GetAsync("/audit?offset=0&limit=100")).Content.ReadAsStringAsync();

        // Assert
        if (!ownLog.Contains(own))
            violations.Add("The audit log does not show the own entry");
        if (ownLog.Contains(other))
            violations.Add("The audit log shows an entry of the other tenant");
        if (!otherLog.Contains(other))
            violations.Add("The audit log of the other tenant does not show its own entry");
        if (otherLog.Contains(own))
            violations.Add("The audit log of the other tenant shows an entry of the first tenant");
        return violations;
    }

    private static async Task<List<string>> ReceiptViolationsAsync(ContractWorld world)
    {
        // Arrange
        List<string> violations = [];
        HttpClient other = world.Host.ClientFor(world.Other);
        HttpClient own = world.Host.ClientFor(world.Own);

        using MultipartFormDataContent content = new()
        {
            { new StringContent("10.00"), "amount" },
            { new StringContent(DateTime.UtcNow.ToString("O")), "receiptDate" }
        };
        ByteArrayContent file = new(MinimalPdfBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "files", "receipt.pdf");
        HttpResponseMessage created = await other.PostAsync("/receipts", content);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        using JsonDocument receipt = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        string receiptId = receipt.RootElement.GetProperty("id").GetString()!;
        string fileId = receipt.RootElement.GetProperty("files")[0].GetProperty("id").GetString()!;

        // Act & Assert
        if ((await other.GetAsync($"/receipts/{receiptId}")).StatusCode != HttpStatusCode.OK)
            violations.Add("The owner cannot read the receipt, the check proves nothing");
        if ((await other.GetAsync($"/receipts/{receiptId}/files/{fileId}")).StatusCode != HttpStatusCode.OK)
            violations.Add("The owner cannot read the receipt file, the check proves nothing");

        foreach (string url in new[] { $"/receipts/{receiptId}", $"/receipts/{receiptId}/files/{fileId}" })
        {
            HttpResponseMessage response = await own.GetAsync(url);
            if (response.StatusCode != HttpStatusCode.NotFound)
                violations.Add($"GET {url} answered {(int)response.StatusCode} instead of 404 for another tenant");
        }

        string list = await (await own.GetAsync("/receipts")).Content.ReadAsStringAsync();
        if (list.Contains(receiptId, StringComparison.OrdinalIgnoreCase))
            violations.Add("The receipt list of another tenant shows the receipt");

        using MultipartFormDataContent withForeignCategory = new()
        {
            { new StringContent("10.00"), "amount" },
            { new StringContent(DateTime.UtcNow.ToString("O")), "receiptDate" },
            { new StringContent(world.OtherIds["receiptCategory"].ToString()), "categoryId" }
        };
        HttpResponseMessage foreignCategory = await own.PostAsync("/receipts", withForeignCategory);
        if (foreignCategory.IsSuccessStatusCode)
            violations.Add("A receipt can be created with the category of another tenant");
        return violations;
    }

    private static async Task<List<string>> HubViolationsAsync(ContractWorld world)
    {
        // Arrange
        List<string> violations = [];
        HubConnectionTenants connections = world.Host.Services.GetRequiredService<HubConnectionTenants>();
        await using HubConnection own = BuildHub(world, world.Own);
        await using HubConnection other = BuildHub(world, world.Other);

        // Act
        await own.StartAsync();
        await other.StartAsync();

        await WaitForRegistrationAsync(connections, own.ConnectionId!, world.Own.TenantId);
        await WaitForRegistrationAsync(connections, other.ConnectionId!, world.Other.TenantId);

        // Assert
        if (!connections.IsAllowed(own.ConnectionId!, world.Own.TenantId))
            violations.Add("A hub connection is not usable by its own tenant");
        if (connections.IsAllowed(own.ConnectionId!, world.Other.TenantId))
            violations.Add("A hub connection of one tenant is usable by another tenant");
        if (connections.IsAllowed(other.ConnectionId!, world.Own.TenantId))
            violations.Add("A hub connection of the other tenant is usable by the first tenant");
        return violations;
    }

    private static async Task WaitForRegistrationAsync(HubConnectionTenants connections, string connectionId, Guid tenantId)
    {
        for (int attempt = 0; attempt < 100 && !connections.IsAllowed(connectionId, tenantId); attempt++)
            await Task.Delay(50);
    }

    private static HubConnection BuildHub(ContractWorld world, ContractTenant tenant)
    {
        string token = world.Host.TokenFor(tenant);
        return new HubConnectionBuilder()
            .WithUrl($"http://{tenant.Host}/emailProgress", options =>
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
                options.HttpMessageHandlerFactory = _ => world.Host.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.Headers.Add("Authorization", $"Bearer {token}");
            })
            .Build();
    }
}
