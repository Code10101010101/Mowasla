using Microsoft.AspNetCore.SignalR;

namespace DatabaseProj.mowasLa.Hubs
{
    public class LocationHub : Hub
    {
        // Driver sends their location
        public async Task UpdateDriverLocation(int driverId, double latitude, double longitude, int rideId)
        {
            // Broadcast to all passengers watching this ride
            await Clients.Group($"ride_{rideId}").SendAsync("DriverLocationUpdated", new
            {
                driverId = driverId,
                latitude = latitude,
                longitude = longitude,
                timestamp = DateTime.Now
            });
        }

        // Passenger joins a ride group to receive updates
        public async Task JoinRide(int rideId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"ride_{rideId}");
        }

        // Driver joins to send updates
        public async Task StartDriving(int driverId, int rideId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"ride_{rideId}");
            await Clients.Group($"ride_{rideId}").SendAsync("DriverStarted", driverId);
        }

        // Notify when driver is close (within 1km)
        public async Task NotifyNearby(int rideId)
        {
            await Clients.Group($"ride_{rideId}").SendAsync("DriverNearby", "Your driver is less than 1 km away!");
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            await base.OnDisconnectedAsync(exception);
        }
    }
}