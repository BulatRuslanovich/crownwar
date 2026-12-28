<h1 align="center">
  <img src="Assets/UI/title.png" alt="Warcrown" width="350">
</h1>

<p align="center">
  A medieval real-time strategy game for up to four players.<br>
  <strong>Windows</strong> · Single-player &amp; LAN · English &amp; Russian
</p>

<p align="center">
  <a href="#play">Play</a> ·
  <a href="#lan-multiplayer">LAN multiplayer</a> ·
  <a href="#controls">Controls</a> ·
  <a href="#build-from-source">Build from source</a> ·
  <a href="#windows-release">Windows release</a>
</p>

![Warcrown gameplay showing a blue castle, its garrison and siege engines beside a river](.github/assets/warcrown.png)

A river can keep cavalry away from your gold mines. It won't stop a dragon. In **Warcrown**, every map gives you a different stretch of land to defend and a choice about where to spend your next hundred gold.

## Play

If you have the Windows ZIP, extract the entire archive and run **Warcrown.exe**. Keep the executable, `Warcrown.pck` and the `data_warcrown_windows_x86_64` folder together. The game includes the .NET runtime.

| Mode | Objective |
| --- | --- |
| **Battle** | Destroy the opposing castles. When a castle falls, its army disbands. The last team standing wins. |
| **Defense** | Join forces with other players to protect the central citadel. See how many waves of the horde you can survive. |

### Your first battle

1. Choose one to three AI opponents and a difficulty. Leave **Map seed** blank for a new map, or enter `123` to explore the terrain in the screenshot.
2. Press **M** and place a mine on a gold deposit. Watch your net income as you recruit troops. Soldiers draw pay even when they're idle.
3. Build barracks with **B**. Send infantry against cavalry, keep archers behind them, and use crossbowmen against heavy infantry.
4. Scout the route to an enemy castle before sending in siege engines. Keep a few archers at home to intercept flying units.

### Growing your kingdom

Finished barracks and money invested in buildings turn a wooden outpost into a stone keep and then a royal castle. Houses, market stalls, workers and lights follow that growth. The village is decorative. Soldiers can cross it, and you can build over it.

After two barracks, choose a doctrine in the castle. **Raid** favours speed and cheap recruits, **Fortress** favours heavy troops and siege warfare, and **Crown** builds 15% faster, cuts new recruits’ upkeep by 10% and adds one gold per second per fort. Crown unlocks spearmen, standard bearers, engineers and royal guards.

- An enemy hit blocks demolition for 12 seconds. An undamaged site refunds 75% when cancelled, a completed building 30%. Damage reduces the refund.
- Razing an enemy building pays 30% of its investment. A finished mine also gives up 8% of its remaining deposit, capped at 25 gold.
- With an empty treasury and a deficit, the time between attacks grows by 5%, 10% and 15% after 30, 60 and 120 seconds. Restore income or get gold from a teammate to recover morale at twice the rate.

## LAN multiplayer

Open **Network game → Host a game**. Other players on the same network can select the lobby or enter the host's IP address and click **Join**.

In **Battle**, assign teams and fill empty seats with bots. **Defense** is cooperative and uses human players only. Chat, pick a colour and check the map. The host can swap starts or hide them for a random draw. A majority of human players can vote for a new map. Everyone must mark themselves ready before the host starts a three-second countdown. Changing the setup clears ready checks.

| Preset | Rules |
| --- | --- |
| Classic | Standard match settings |
| Blitz | Smaller map, 300 extra gold and 30% less time to build and train |
| Great War | Larger map, 20 extra army slots per player and more fort sites in Battle |
| Dark Ages | Two minutes of daylight, five minutes of night |
| Battle Royale | Every player for themselves, no treaties. Battle only |
| Siege | Two teams. The host’s castles have double health and must hold for 15 minutes. Attackers start with 400 extra gold. Battle only |
| Sandbox | Set starting gold, extra army slots and upkeep for everyone |

**Team play.** Press **P** and choose a teammate. Send 50–1,000 gold instantly for a 10% fee, or ship the full amount by caravan. Enemies can intercept it and take half. You can also request gold, send selected troops to defend an ally or lend control for 90 seconds. Their owner still pays upkeep and can recall them early. Towers and catapults can be placed near allied soldiers. With both armies nearby these defences go up 25% faster.

**On a slow connection**, a dashed route, translucent formations, target markers, construction sites and queued recruits show pending orders. Reserved gold is marked next to the treasury until the simulation resolves each order. Hold **Tab** to see ping, jitter, input delay and reconnection status.

Use **Refresh** to query nearby hosts and the last eight successfully joined IPv4 addresses. **Recent** fills the address field for manual connections, including VPNs that block broadcast. The list shows mode, human seats, bots and approximate query latency. A missing ping means the query got no reply. Direct joining may still work.

Warcrown uses UDP `47800` for gameplay, `47801` for announcements and `47802` for active discovery and ping. If a lobby is missing, check these ports and try the host IP directly. All players need the same game version, simulation revision, network protocol and [rules file](Data/rules.json). Finish or resume an interrupted match with the original build before updating. Network saves replay commands and require the same simulation revision.

After a disconnect during play, the client tries to return to the same match up to four times. **Back** cancels the retries. The host must still be running or resume the same save.

## Controls

| Action | Input |
| --- | --- |
| Select troops | Left-click or drag a box. Hold **Shift** to change the selection. |
| Select units of one type on screen | Double-click a unit |
| Select your entire army | **Ctrl + A** |
| Save or recall a group | **Ctrl + 1–9** to save, **1–9** to recall, double-tap to center the camera |
| Move or disengage | Right-click the ground |
| Attack a target | Right-click an enemy |
| Attack while moving | **Ctrl + right-click** the ground |
| Build | **M** Mine · **B** Barracks · **T** Tower · **V** Watchtower · **C** Catapult |
| Upgrade or demolish | **U** or **Delete** with a building selected |
| Pan and zoom | **WASD**, arrow keys or middle-mouse drag · Scroll to zoom |
| Jump to an attack | **Space** |
| Chat | **Enter** for everyone · **Shift + Enter** for teammates · **Esc** to close |
| Diplomacy and allied support | **P** |
| Show standings or pause | Hold **Tab** for standings · **Esc** to pause |

## Build from source

Use **Godot 4.7.2 .NET** and the **.NET 10 SDK** for the full solution. The game and simulation target .NET 8. The test project targets .NET 10.

From the repository root, build the solution and run the simulation tests.

```sh
dotnet build warcrown.sln
dotnet test tests/Warcrown.Sim.Tests
```

Open [project.godot](project.godot) in the .NET edition of Godot and press **F5**.

### Windows release

Install the matching **4.7.2 .NET export templates** in Godot. From the repository root, run the [release script](tools/build-release.ps1) in PowerShell.

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\build-release.ps1
```

Use `-Godot "D:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe"` if Godot is installed elsewhere. Add `-SkipTests` for a quick local export.

The script replaces `build\windows`, exports **Warcrown.exe** there and packages the folder as `build\Warcrown-<version>-windows.zip`. Share the ZIP with other players.

### Inside the project

The simulation runs at **20 ticks per second**. In LAN matches, each machine runs the same simulation and exchanges player commands. Godot renders the world between ticks.

| Path | Contents |
| --- | --- |
| [sim/Warcrown.Sim](sim/Warcrown.Sim/) | Godot-independent C# simulation, map generation, pathfinding and AI |
| [Scripts](Scripts/) and [Scenes](Scenes/) | Rendering, input, interface, audio and networking |
| [Data/rules.json](Data/rules.json) | Unit stats, building costs, income and combat rules |
| [tests/Warcrown.Sim.Tests](tests/Warcrown.Sim.Tests/) | NUnit tests, replay checks, benchmarks and balance simulations |
| [Scripts/Dev](Scripts/Dev/) | Pixel art generation, demo scenarios and profiling tools |

[Detailed technical reference in Russian](docs/reference.ru.md)
