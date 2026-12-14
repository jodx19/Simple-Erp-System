using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SimpleERP.Hubs
{
    // Only authenticated JWT users may connect; new-order broadcasts go to the
    // management group (Admin/Manager) instead of every connected client.
    [Authorize]
    public class OrderHub : Hub
    {
        public const string ManagementGroup = "orders:management";

        public override async Task OnConnectedAsync()
        {
            var user = Context.User;

            if (user?.IsInRole("Admin") == true || user?.IsInRole("Manager") == true)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, ManagementGroup);
            }

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, ManagementGroup);
            await base.OnDisconnectedAsync(exception);
        }
    }
}
