namespace UniVerein.IntegrationTests.Infrastructure;

internal class EndpointCase
{
    public required string Method { get; init; }
    public required string Path { get; init; }
    public string Body { get; init; } = "{}";
    public override string ToString() => $"{Method} {Path}";
}
