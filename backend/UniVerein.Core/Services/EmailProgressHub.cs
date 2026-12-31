using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using UniVerein.Api.Extensions;
using UniVerein.Api.Tenancy;

namespace UniVerein.Api.Services;

[Authorize]
public class EmailProgressHub : Hub
{
    private readonly HubConnectionTenants _connections;

    public EmailProgressHub(HubConnectionTenants connections)
    {
        _connections = connections;
    }

    public override async Task OnConnectedAsync()
    {
        TenantResolution? resolution = Context.GetHttpContext()?.GetTenantResolution();
        if (resolution == null)
        {
            Context.Abort();
            return;
        }

        _connections.Register(Context.ConnectionId, resolution.TenantId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(System.Exception? exception)
    {
        _connections.Remove(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
