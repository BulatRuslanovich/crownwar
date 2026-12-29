using System.Net.WebSockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Warcrown.Online;
using Warcrown.Relay;

await RelayApplication.Build(args).RunAsync();

namespace Warcrown.Relay
{
    public static class RelayApplication
    {
        public static WebApplication Build(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            if (string.IsNullOrEmpty(builder.Configuration["urls"]) && string.IsNullOrEmpty(builder.Configuration["HTTP_PORTS"]))
                builder.WebHost.UseUrls("http://127.0.0.1:5080");

            builder.WebHost.ConfigureKestrel(options =>
            {
                options.AddServerHeader = false;
                options.Limits.MaxConcurrentConnections = 512;
                options.Limits.MaxConcurrentUpgradedConnections = 256;
                options.Limits.MaxRequestBodySize = 0;
            });

            builder.Services.AddSingleton<RoomRegistry>();
            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.AddFixedWindowLimiter("connections", limit =>
                {
                    limit.PermitLimit = 120;
                    limit.Window = TimeSpan.FromMinutes(1);
                    limit.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
                    limit.QueueLimit = 0;
                });
            });

            var app = builder.Build();
            app.UseRateLimiter();
            app.UseWebSockets();
            app.MapGet("/healthz", () => Results.Text("ok"));
            app.MapGet("/ws", OpenSocket).RequireRateLimiting("connections");
            return app;
        }

        private static async Task OpenSocket(HttpContext context, RoomRegistry rooms, IHostApplicationLifetime lifetime)
        {
            var sockets = context.WebSockets;
            if (!sockets.IsWebSocketRequest || context.Request.Headers.ContainsKey("Origin") ||
                context.Request.QueryString.HasValue || !sockets.WebSocketRequestedProtocols.Contains(RelayPacket.Protocol))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            using var socket = await sockets.AcceptWebSocketAsync(RelayPacket.Protocol);

            try
            {
                await new Participant(socket, rooms).RunAsync(context.RequestAborted, lifetime.ApplicationStopping);
            }
            catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException)
            {
                // A closed socket, timed-out peer or host shutdown all release the seat in RunAsync.
            }
        }
    }
}
