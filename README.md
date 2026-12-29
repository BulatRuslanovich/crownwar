<p align="center">
  <img src="Assets/UI/title.png" alt="Warcrown" width="344">
</p>

<p align="center">
  <strong>English</strong> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  Medieval real-time strategy for 1–4 players<br>
  <strong>Single player · Online rooms · LAN · Co-op defense</strong>
</p>

<p align="center">
  <a href="https://github.com/BulatRuslanovich/crownwar/releases/latest/download/Warcrown.exe"><img src=".github/assets/download.svg" width="304" alt="Download Warcrown.exe for Windows x64"></a>
</p>

<p align="center">
  <a href="https://github.com/BulatRuslanovich/crownwar/releases/latest/download/Warcrown.exe"><strong>Download EXE</strong></a> · <a href="https://github.com/BulatRuslanovich/crownwar/releases/latest/download/Warcrown-windows-x64.zip">ZIP</a> · <a href="https://github.com/BulatRuslanovich/crownwar/releases/latest/download/SHA256SUMS.txt">SHA-256</a> · <a href="https://github.com/BulatRuslanovich/crownwar/releases">Releases</a>
</p>

![Two armies and their dragons meet beneath the walls of a royal castle between two rivers](.github/assets/warcrown.png)

## Play on Windows

[**Get Warcrown.exe**](https://github.com/BulatRuslanovich/crownwar/releases/latest/download/Warcrown.exe) and run it. The game, assets and .NET runtime are bundled in one file. If you prefer the [smaller ZIP](https://github.com/BulatRuslanovich/crownwar/releases/latest/download/Warcrown-windows-x64.zip), extract the same EXE before playing. English and Russian are available in **Settings**.

| Mode | Solo | Online or over LAN |
| --- | --- | --- |
| **Battle** | Pick 1–3 opponents and a difficulty. Bring down their castles before they reach yours. | Build teams, play everyone for themselves or hold the line in a 15-minute siege. |
| **Defense** | Prepare for four minutes, then defend the central citadel against waves of the horde. | Up to four players share the defense. The team's score is the number of waves defeated. |

## Your first battle

1. Choose **Battle**. Try map seed `123` with three opponents for the riverside start below. Leave it blank for a fresh map.
2. Place a mine on gold with **M** and build barracks with **B**. Watch your income as the army grows. Soldiers collect pay even while idle.
3. Put infantry in front of archers and scout the river crossings. Keep someone at home to intercept dragons.
4. Finish two barracks, select your castle and pick a doctrine. **Raid** favours speed, **Fortress** makes troops tougher and **Crown** rewards building and holding forts.

<p align="center">
  <a href=".github/assets/kingdom-en.png"><img width="49%" src=".github/assets/kingdom-en.png" alt="Choosing a doctrine at the castle, with the build bar and minimap"></a>
  <a href=".github/assets/bluehour.png"><img width="49%" src=".github/assets/bluehour.png" alt="Lanterns light the road to the castle at night as fireflies appear in the woods"></a>
</p>

**Found a map you like?** Press **Esc** and click the map seed to copy it. **Restart** in single player keeps the same map, even on a random start. To recreate it later, use the same mode, player count and seed.

<details>
<summary><strong>Castle growth, gold and morale</strong></summary>

Your outpost grows into a keep and then a royal castle as you finish barracks and invest in buildings. Houses, market stalls and workers are decorative. You can walk or build on village ground.

- **Crown** gives 15% faster construction, 10% lower upkeep for new recruits and one extra gold per second per fort. It unlocks spearmen, standard bearers, engineers and royal guards.
- **Demolition** returns 75% for an undamaged construction site or 30% for a finished building. Damage reduces the refund. An enemy hit blocks demolition for 12 seconds.
- **Raiding** an enemy building pays 30% of its investment when it falls. A finished mine also gives up 8% of its remaining deposit, capped at 25 gold.
- **Morale** falls when the treasury is empty and income is negative. The time between attacks grows by 5%, 10% and 15% after 30, 60 and 120 seconds. Restore income or get gold from a teammate to recover morale at twice the rate.

</details>

## Play with friends

Use the **same game version** on every PC. Starting with Warcrown 1.3.0 you can play across networks with a room code. No account, VPN or port forwarding is required.

1. The host opens **Network game → Internet → Create room** and clicks **Copy invite** below the lobby title.
2. Friends open **Network game → Internet** and choose **Paste → Join**. They can also type the ten-character code without the hyphen.
3. Choose colours, teams and starting positions. Everyone clicks **Ready**, then the host starts a three-second countdown.

<p align="center">
  <a href=".github/assets/internet-en.png"><img width="49%" src=".github/assets/internet-en.png" alt="Join by room code or invitation"></a>
  <a href=".github/assets/lobby-en.png"><img width="49%" src=".github/assets/lobby-en.png" alt="Private lobby with teams and starting positions"></a>
</p>

**On the same network**, open **Network game → Local network → Host a game**. Friends choose a lobby or enter the host's IP address. This mode works offline.

Press **P** to send gold, dispatch a caravan or lend a squad to a teammate. Hold **Tab** to check connection quality. Pending orders appear on the map while the game waits for confirmation.

<details>
<summary><strong>Seven lobby presets and team tactics</strong></summary>

| Preset | Rules |
| --- | --- |
| Classic | Standard match settings |
| Blitz | Smaller map, 300 extra gold and 30% less time to build and train |
| Great War | Larger map, 20 extra army slots per player and more fort sites in Battle |
| Dark Ages | Two minutes of daylight, five minutes of night |
| Battle Royale | Every player for themselves, no treaties. Battle only |
| Siege | The host's team holds double-strength castles for 15 minutes. Attackers start with 400 extra gold. Battle only |
| Sandbox | Set starting gold, extra army slots and upkeep for everyone |

Send 50–1,000 gold instantly for a 10% fee, or ship the full amount by caravan. Enemies can intercept it and take half. You can also request gold or lend troops for 90 seconds. Their owner still pays upkeep and can recall them early. Towers and catapults go up 25% faster when both armies are nearby.

</details>

<details>
<summary><strong>Finding a lobby and resuming a match</strong></summary>

**Online**, a full invitation includes the server address. A room code uses your selected server. With **Automatic**, the first connection reads the [server address from the latest release](https://github.com/BulatRuslanovich/crownwar/releases/latest/download/warcrown-server.txt). Share invitations only with your group.

**Hosting your own server?** Click the server name to change it, or put a single line such as `wss://play.example.org/ws` in `warcrown-server.txt` next to the EXE. The same EXE works with different servers. See the [hosting guide](server/README.md).

**On LAN**, **Refresh** queries nearby hosts and your last eight successful IPv4 connections. **Recent** lets you reuse an address. If a lobby is missing or your VPN blocks broadcasts, try the host's IP directly. Warcrown uses UDP `47800` for gameplay, `47801` for announcements and `47802` for discovery and ping.

A client retries a dropped connection up to four times. **Back** cancels the retries. If the host exited, they can choose the same connection mode under **Network game** and resume the match. The online room keeps its code. Guests should rejoin from the same Windows profile. The key in `rejoin.cfg` is tied to that room and server. The host's save lives in `%APPDATA%\Godot\app_userdata\Warcrown\netmatch.save`.

Use the same build on all PCs. Version 1.3.0 can resume a 1.2.0 network save with matching rules. The save replays commands against the original simulation and [rules](Data/rules.json).

</details>

## Controls

| Action | Input |
| --- | --- |
| Select | Left-click or drag a box. Hold **Shift** to change the selection. Double-click to select one type on screen. |
| Select your army | **Ctrl + A** |
| Save, add to or recall a group | **Ctrl + 1–9**, **Shift + 1–9**, **1–9**. Double-tap to centre the camera. |
| Move or attack | Right-click the ground or an enemy. **Ctrl + right-click** to attack along the way. |
| Build | **M** mine · **B** barracks · **T** tower · **V** watchtower · **C** catapult |
| Upgrade or demolish | **U** or **Delete** with a building selected |
| Pan and zoom | **WASD**, arrow keys or middle-mouse drag · Scroll to zoom |
| Jump to your castle or the last attack | **Home** or **Space** |
| Chat, team chat, diplomacy | **Enter** · **Shift + Enter** · **P** |
| Standings, pause, fullscreen | Hold **Tab** · **Esc** · **F11** |

## Build from source

Use **Godot 4.7.2 .NET** and the **.NET 10 SDK**. The game and [simulation](sim/Warcrown.Sim/) target .NET 8. The [room server](server/README.md) and [tests](tests/) target .NET 10.

```sh
dotnet build warcrown.sln
dotnet test tests/Warcrown.Sim.Tests -c Release
dotnet test tests/Warcrown.Relay.Tests -c Release
```

Open [project.godot](project.godot) in the .NET editor and press **F5**. The simulation runs at 20 ticks per second. In multiplayer matches each PC processes the same commands. [Godot](Scripts/) draws the world between ticks.

<details>
<summary><strong>Export a portable Windows x64 build</strong></summary>

Install the matching 4.7.2 .NET export templates and run the [release script](tools/build-release.ps1) from the repository root.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\build-release.ps1
```

Pass `-Godot "D:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe"` or set `GODOT4` to select the editor. The script runs the tests, navigates the menu, starts the exported game and verifies the archived EXE against its SHA-256 hash. Outputs go to `build\release`. Pass `-Relay wss://play.example.org/ws` to generate an optional server address file as a separate release asset. Use `-SkipTests` for a local export without the simulation, room and menu tests.

</details>

[Technical reference (RU)](docs/reference.ru.md) · [Performance tests (RU)](docs/performance.ru.md) · [Balance (RU)](docs/balance.ru.md) · [Sound credits](Assets/Sounds/CREDITS.md) · [Font licence](Assets/Fonts/PressStart2P-OFL.txt)
