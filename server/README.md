# Warcrown room server

One Windows build can connect to many deployments. The host chooses the service and shares a private invitation. Everyone in the room uses the same server.

## Choosing the relay

The game uses the first configured source in this list.

1. A full invitation or the address entered in **Network game → Internet → Server**. Select **Default** to clear a manual choice.
2. The `WARCROWN_RELAY` environment variable.
3. A one-line `warcrown-server.txt` next to the EXE, or in the repository root when using the editor.
4. The HTTPS file specified by `network/warcrown/server_file_url` in [project.godot](../project.godot). The official build reads it on first use and caches it for one day. If a refresh fails it keeps the last valid address. No player name, room code or return key is sent to this URL.

For a new deployment, put your own WSS address, such as `wss://play.example.org/ws`, in the text file. Public servers use WSS. Plain WS is available only on loopback. Your players can also paste a complete invitation without configuring anything else.

The [release script](../tools/build-release.ps1) accepts `-Relay wss://play.example.org/ws`. This creates a separate `warcrown-server.txt` with its own checksum. Upload that file next to the EXE and ZIP in your release. Forks can change `server_file_url` to their own HTTPS URL or clear it for manual configuration. The relay domain is independent of the executable.

## Local development

From the repository root, run the following commands with the .NET 10 SDK.

```sh
dotnet test tests/Warcrown.Relay.Tests -c Release
dotnet run --project server/Warcrown.Relay -- --urls http://127.0.0.1:5080
```

Open [the local health check](http://127.0.0.1:5080/healthz) and look for `ok`. In two copies of the game, set the server to `ws://127.0.0.1:5080/ws`. Create a room in the first copy and paste its invitation into the second. Use separate OS profiles to test returning to a saved match.

For a debug build of the game you can also use Godot from the repository root. Start the host, read the code from the `[room]` line, then start the guest in a second terminal with that code.

```sh
godot --headless --path . -- --net-host --net-relay=ws://127.0.0.1:5080/ws --net-log
godot --headless --path . -- --net-join=ABCDE-FGHJK --net-relay=ws://127.0.0.1:5080/ws --net-log
```

## Hosting with Docker and Caddy

Use a domain you control and point its DNS to your server. Only the reverse proxy needs public access on TCP 80 and 443. The [Compose project](compose.yaml) keeps the relay on the private `warcrown_web` network. It runs without a database and stores no game files.

1. From this directory, build and start the relay.

   ```sh
   docker compose up -d --build --wait
   docker compose ps
   ```

2. Attach your Caddy container to `warcrown_web` as an external network in its Compose project. Retain its existing networks. Use the same Docker engine for both services.

   ```yaml
   services:
     gateway:
       networks: [default, warcrown]
   networks:
     warcrown:
       external: true
       name: warcrown_web
   ```

3. Add a site to the Caddy configuration, replacing `play.example.org` with your hostname. To import the [Caddyfile template](Caddyfile) directly, set `WARCROWN_DOMAIN` in the **Caddy container** to your hostname.

   ```caddyfile
   play.example.org {
       reverse_proxy warcrown-relay:8080 {
           stream_close_delay 4h
       }
   }
   ```

4. Validate and reload Caddy. From another network, check `https://play.example.org/healthz` and create a room using `wss://play.example.org/ws`. A plain HTTP request to `/ws` returns 400. A successful health check alone does not test a WebSocket upgrade.

The [stream_close_delay](https://caddyserver.com/docs/caddyfile/directives/reverse_proxy#streaming) setting gives existing WebSocket connections up to four hours to finish after a Caddy configuration reload. Restarting the proxy or relay still disconnects players.

To run the room tests against **your own** deployment, set `WARCROWN_TEST_RELAY` to the WSS address for that invocation. The suite creates temporary private rooms. Malformed input and HTTP checks run only on a local test instance. Leave the variable unset for builds and releases.

```sh
WARCROWN_TEST_RELAY=wss://play.example.org/ws dotnet test tests/Warcrown.Relay.Tests -c Release
```

## What happens during a match

- The relay holds private rooms of up to four people in memory. Only the host exchanges game packets with each guest. Players initiate outbound connections. The LAN option continues to use ENet independently.
- The host runs the lobby and coordinates the simulation. Each game client processes the same frames. The relay forwards chat and game messages, so use a server you trust. TLS protects the link to the server. It does not hide messages from the operator.
- The invitation is for joining a room. The host save and each guest's return key are private. Never publish `netmatch.save` or `rejoin.cfg`. A guest must use the same local profile and server to reclaim their faction.
- If the host leaves or the relay restarts, the room closes. The host can resume the saved game on the same server to reopen the same code. Schedule server upgrades between games.
- Run a single relay instance per address. The registry is local to the process. Multiple independent replicas behind a load balancer would split rooms.

## Service checks

Use `docker compose logs --tail=80 warcrown-relay` to inspect startup and server errors. A disconnect releases a seat. The server limits packet size, queue length and connection rate. No room list, saved games, login service or administration endpoints are exposed.

The [shared .NET 8 library](Warcrown.Online/) contains address parsing, the wire format and the client. The [ASP.NET Core service](Warcrown.Relay/) owns room membership and routing. Protocol changes must be tested with both the Windows client and the relay before rollout.
