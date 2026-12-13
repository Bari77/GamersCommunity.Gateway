using Gateway.Realtime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Gateway.Hubs;

/// <summary>
/// Looking-for-group feed of one game, open to visitors. The game is named in the URL:
/// <c>/hubs/lfg?game={microservice id}</c>.
/// </summary>
[AllowAnonymous]
public sealed class LfgHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var game = Context.GetHttpContext()?.Request.Query["game"].ToString();
        if (string.IsNullOrWhiteSpace(game))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Lfg(game));
        await base.OnConnectedAsync();
    }
}
