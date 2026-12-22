using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Web;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using SmtpServer;
using SmtpServer.Storage;

namespace UniVerein.IntegrationTests.Infrastructure;

public class AccountMailInbox : IAsyncDisposable
{
    private readonly SmtpServer.SmtpServer _server;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<MimeMessage> _messages = new();

    private AccountMailInbox(int port)
    {
        Port = port;
        ISmtpServerOptions options = new SmtpServerOptionsBuilder().ServerName("localhost").Port(port).Build();
        ServiceProvider services = new ServiceCollection()
            .AddSingleton<IMessageStore>(new TestMessageStore(_messages))
            .BuildServiceProvider();
        _server = new SmtpServer.SmtpServer(options, services);
    }

    public int Port { get; }

    public IReadOnlyList<MimeMessage> Messages
    {
        get
        {
            lock (_messages)
                return _messages.ToList();
        }
    }

    public static async Task<AccountMailInbox> StartAsync()
    {
        TcpListener probe = new(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        AccountMailInbox inbox = new(port);
        Task start = inbox._server.StartAsync(inbox._cts.Token);
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (true)
        {
            if (start.IsFaulted)
                throw new InvalidOperationException("The test SMTP server did not start.", start.Exception);

            try
            {
                using TcpClient client = new();
                await client.ConnectAsync("127.0.0.1", port);
                return inbox;
            }
            catch (SocketException) when (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(50);
            }
        }
    }

    public async Task<IReadOnlyList<MimeMessage>> WaitForMailsAsync(int count, int timeoutMilliseconds = 10_000)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (Messages.Count < count && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(50);

        await Task.Delay(150);
        return Messages;
    }

    public async Task<int> CountAfterGracePeriodAsync(int graceMilliseconds = 1200)
    {
        await Task.Delay(graceMilliseconds);
        return Messages.Count;
    }

    public static (Guid UserId, string Token, string Link) ParseLink(MimeMessage message)
    {
        string body = message.HtmlBody ?? string.Empty;
        Match match = Regex.Match(body, "href=\"([^\"]+)\"");
        if (!match.Success)
            throw new InvalidOperationException("The mail has no link.");

        string link = WebUtility.HtmlDecode(match.Groups[1].Value);
        Uri uri = new(link);
        System.Collections.Specialized.NameValueCollection query = HttpUtility.ParseQueryString(uri.Query);
        return (Guid.Parse(query["user"]!), query["token"]!, link);
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        _cts.Dispose();
    }
}
