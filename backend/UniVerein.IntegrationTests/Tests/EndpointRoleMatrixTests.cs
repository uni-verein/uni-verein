using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Shouldly;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class EndpointRoleMatrixTests : IntegrationTestBase
{
    private static readonly Regex RouteParameter = new(@"\{\*{0,2}(?<name>\w+)(?::(?<constraint>[^}?=]+))?(?:=[^}]*)?\??\}", RegexOptions.Compiled);

    public EndpointRoleMatrixTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    public static TheoryData<string> Rows()
    {
        TheoryData<string> data = [];
        foreach (string key in EndpointRoleMatrix.Rules.Keys)
            data.Add(key);

        return data;
    }

    [Fact]
    public void TheMatrix_ListsEveryEndpointExactlyAsItIsDeclared()
    {
        // Arrange
        IReadOnlyList<EndpointDescriptor> endpoints = EndpointInventory.Read(Factory.Services);

        // Act
        Dictionary<string, EndpointRule> declared = endpoints.ToDictionary(x => x.Key, x => x.ToRule());

        // Assert
        List<string> missing = declared.Where(x => EndpointRoleMatrix.Rules.GetValueOrDefault(x.Key) != x.Value)
            .Select(x => x.Value.ToEntry(x.Key))
            .ToList();
        List<string> obsolete = EndpointRoleMatrix.Rules.Keys.Except(declared.Keys).ToList();
        (missing.Count + obsolete.Count).ShouldBe(0, Describe(missing, obsolete));
        declared.Count.ShouldBeGreaterThan(100);
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task Endpoint_AllowsAndDeniesEveryRoleAsTheMatrixSays(string key)
    {
        // Arrange
        EndpointRule rule = EndpointRoleMatrix.Rules[key];
        UserRole?[] principals = [null, .. EndpointDescriptor.AllRoles.Cast<UserRole?>()];
        List<string> failures = [];

        // Act
        foreach (UserRole? principal in principals)
        {
            HttpClient client = principal == null ? CreateClient() : CreateClient(principal.Value);
            using HttpResponseMessage response = await SendAsync(client, key);
            int status = (int)response.StatusCode;
            string who = principal?.ToString() ?? "anonymous";

            if (rule.Allows(principal))
            {
                if (status is 401 or 403)
                    failures.Add($"{who} should be allowed but got {status}");
            }
            else
            {
                int expected = principal == null ? 401 : 403;
                if (status != expected)
                    failures.Add($"{who} should be denied with {expected} but got {status}");
            }
        }

        // Assert
        failures.ShouldBeEmpty(key);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string key)
    {
        HttpResponseMessage response = await client.SendAsync(CreateRequest(key, multipart: false));
        if (response.StatusCode != HttpStatusCode.UnsupportedMediaType)
            return response;

        response.Dispose();
        return await client.SendAsync(CreateRequest(key, multipart: true));
    }

    private static HttpRequestMessage CreateRequest(string key, bool multipart)
    {
        string[] target = key.Split(' ', 2);
        string method = target[0] == "ANY" ? "GET" : target[0];
        HttpRequestMessage request = new(new HttpMethod(method), FillRoute(target[1]));
        if (method is "POST" or "PUT" or "PATCH")
            request.Content = multipart
                ? new MultipartFormDataContent { { new ByteArrayContent([]), "file", "empty.bin" } }
                : new StringContent("{}", Encoding.UTF8, "application/json");

        return request;
    }

    private static string FillRoute(string route)
    {
        return RouteParameter.Replace(route, match =>
        {
            string constraint = match.Groups["constraint"].Value;
            if (constraint.Contains("guid"))
                return Guid.NewGuid().ToString();

            return constraint.Contains("int") || constraint.Contains("long") ? "1" : "x";
        });
    }

    private static string Describe(List<string> missing, List<string> obsolete)
    {
        StringBuilder message = new($"{nameof(EndpointRoleMatrix)} differs from the declared endpoints. Review the access of every listed endpoint, then edit the matrix.");
        foreach (string row in missing)
            message.AppendLine().Append("  add or change: ").Append(row);

        foreach (string row in obsolete)
            message.AppendLine().Append("  remove: ").Append(row);

        return message.ToString();
    }
}
