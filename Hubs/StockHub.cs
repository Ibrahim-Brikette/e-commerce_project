using Microsoft.AspNetCore.SignalR;

namespace e_commerce.Hubs;

// Real-time channel at /hubs/stock (SignalR, built into ASP.NET Core).
// A page calls Watch([variantIds]) and then receives "stock" messages for those variants:
// another customer started checking out the last unit, the hold ended, the item sold out...
// Visitors can watch too: the messages contain no personal data.
public class StockHub : Hub
{
    private const int MaxWatched = 100;

    public static string GroupFor(Guid variantId) => "variant:" + variantId;

    public async Task Watch(List<Guid> variantIds)
    {
        foreach (var id in (variantIds ?? new List<Guid>()).Distinct().Take(MaxWatched))
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(id));
    }
}
