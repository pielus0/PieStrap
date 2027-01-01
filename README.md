<p align="center">
  <img src="src/PieStrap/Assets/PieStrap-Logo.svg" alt="PieStrap app icon" width="128">
</p>
<p align="center">
  <img src="assets/screenshots/logos.png" alt="The PieStrap logo in the Soft, Terminal, Dock, Glass, Karasu, Torii, Sakura, New Year and Puzzle designs" width="440">
</p>

<h1 align="center">PieStrap</h1>

<p align="center">A Windows launcher for Roblox that you can make your own, and that lets you choose which servers you stay on.</p>

<p align="center">
  <a href="https://github.com/pielus0/PieStrap/releases/latest/download/PieStrap-Setup.exe"><b>Download PieStrap</b></a> ·
  <a href="https://piestrap.pages.dev">Website</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="ui-history/README.md">Interface history</a>
</p>

<p align="center">
  <img src="assets/screenshots/demo.gif" alt="PieStrap switching between designs, showing saved clips, searching for a setting and comparing ping per country" width="80%">
</p>
<p align="center"><sub>Switch designs, save clips, press Ctrl+F to find a setting, see your closest region. All images show sample data.</sub></p>

## Why PieStrap

### Make it yours

- Pick one of ten designs. Six have moving backgrounds, such as crows under a red moon or a pagoda in falling blossoms.
- Use your own picture, GIF or video as the background. It pauses while you play, so it doesn't cost you FPS.
- Press Customize to change a design's colors, corners, font, spacing, menu, logo and launch button, and see each change right away. You can also edit its file by hand.
- Round the window's corners and choose where its buttons go.
- Share a design as a single file, or drag one onto PieStrap to preview and add it.
- Try the designs in the setup before you install anything.

<p align="center">
  <img src="assets/screenshots/designs.png" alt="The Torii, Sakura and New Year designs" width="100%">
</p>

### Control your servers

- Search a game's open servers and join the one you want. You can turn on countries to see where each server is before you join.
- See the servers you joined, with country flag, join times and player count, and rejoin them.
- Block a server. If you land on it again, PieStrap closes Roblox and moves you to another one.
- See which countries give you the lowest ping, measured while you play, and get told when a server is much slower than usual.
- Pick Europe, Asia or the Americas, and PieStrap switches away from a first server outside that region.

<p align="center">
  <img src="assets/screenshots/servers.png" alt="PieStrap Servers page listing a game's servers with country, players and expected ping" width="70%">
</p>

### Get connected

- Test whether Roblox is reachable from your network and see what kind of error you get.
- Optionally start [GoodbyeDPI, Cloudflare WARP, SplitWire-Turkey or Zapret](#connection-tools-optional) from the Connection page.

### Save the good moments

- Press a shortcut after something good happens and the last 15, 30 or 60 seconds are saved as a video with Roblox's sound.
- Add your friends on Discord or any other app to the sound, and set how loud each part is.
- Add your microphone if you want, and test it and set its volume before you play.
- Watch, trim and delete your clips inside PieStrap. Trimming saves a new clip without losing quality.

Clips are off by default. Recording needs a graphics card with an H.264 video encoder.

### Step away without worrying

- Roblox goes silent when you switch to another window and gets its sound back when you return. Your music keeps playing.
- Roblox's FPS can drop while it is in the background, so your other apps get more power. It comes back when you return.
- Anti-AFK turns the camera slightly every 15 minutes so a short break doesn't get you removed from the game. You set a limit of 1, 2 or 4 hours and can turn it off per game.

All of these are off by default. Anti-AFK only sends a normal key press, but some games forbid it, so use it at your own risk.

### Switch accounts

- Save up to five accounts and open Roblox signed in to the one you pick.
- The launch button on Home shows the selected account and opens Roblox with it.

### Know how your games run

- Give each game its own FastFlag profile, account, crosshair and Anti-AFK choice from one window.
- See which profile gives you the most FPS in each game, measured while you play.
- Track playtime and average FPS per game, compare with last week, and get a short summary when a new week starts.

### Keep your music close

- Control Spotify, Apple Music, SoundCloud or YouTube Music from an overlay that takes on the platform's color.

<p align="center">
  <img src="assets/screenshots/music-overlay.png" alt="PieStrap music overlay with Spotify, Apple Music, SoundCloud, and YouTube Music" width="60%">
</p>

## Also included

- Downloads and verifies the official Roblox client, and gets Roblox Studio without a trip to the website.
- Back up your settings, stats and designs to one file. Accounts are left out.
- FastFlag settings cards and an advanced editor with JSON import and export.
- A crosshair and screen colors that work on top of the game, with their own settings for each game.
- Sky, cursor, death sound, font and content pack mods, with ready-made ones to pick from. Roblox's rules don't allow changing game files, so these are off by default and put your account at risk.
- Recent games, favorites and desktop shortcuts.
- Discord status with the game's picture, your own text and games you can hide.
- Break reminders and a tray menu.
- Search for any setting with Ctrl+F.
- English and Turkish interfaces.

## Install

1. Run [PieStrap-Setup.exe](https://github.com/pielus0/PieStrap/releases/latest/download/PieStrap-Setup.exe). You need Windows 10 (build 19041) or later, x64. The setup isn't code-signed, so Windows may show a warning first.
2. To verify it, compare `Get-FileHash .\PieStrap-Setup.exe -Algorithm SHA256` with `SHA256SUMS.txt` from the [release](https://github.com/pielus0/PieStrap/releases/latest).
3. Press **Play**, or launch a game from the Roblox website.

<p align="center">
  <img src="assets/screenshots/setup.png" alt="PieStrap Setup with a live preview of the Sakura design" width="65%">
</p>

## Good to know

### Server features

- PieStrap has to be running with activity tracking on. Region filtering also needs server location lookup.
- Roblox can still place you on a blocked server. PieStrap switches after you connect, at most 3 times in 2 minutes, and Roblox may ignore the server it asks for.
- PieStrap does not switch servers while several clients are open.
- Server history resets when PieStrap starts. Blocked servers are kept.

### Connection tools (optional)

PieStrap does not bundle any of these. Use one at a time. Bypassing blocks may carry legal risk where you live, so check your local law.

**GoodbyeDPI.** If you choose to install it, the official [ValdikSS/GoodbyeDPI](https://github.com/ValdikSS/GoodbyeDPI) 0.2.3rc3 release is downloaded, checked against a fixed SHA-256 and installed as a Windows service.

- It needs administrator approval, loads the WinDivert network driver and may trigger antivirus warnings.
- It starts with Windows and affects all internet traffic.
- The presets send your DNS queries to Yandex DNS (77.88.8.8).
- The Turkey presets come from [GoodbyeDPI-Turkey](https://github.com/cagritaskn/GoodbyeDPI-Turkey).
- The General preset is experimental, and no preset gets around every block.
- **Uninstalling PieStrap does not remove the service.** Press **Remove** on the Connection page first.

**Cloudflare WARP.** The official package is downloaded from Cloudflare, checked against a fixed SHA-256 and installed after you accept Cloudflare's terms. Your traffic, or only your DNS queries if you pick that option, then goes through Cloudflare. Remove it from the Windows list of installed apps.

**[SplitWire-Turkey](https://github.com/cagritaskn/SplitWire-Turkey).** A separate app with its own window. PieStrap opens its download page, or the app itself once it is installed. It includes tools that antivirus programs may flag.

**[Zapret](https://github.com/bol-van/zapret-win-bundle).** For advanced users. PieStrap doesn't download or configure it; it opens the official page and can start or stop a Zapret service you installed. Windows Defender or another antivirus may block its files, so using it is your choice.

## Privacy and security

PieStrap is not affiliated with Roblox Corporation. It does not inject code into the client or tamper with anti-cheat. Mods change local content files, and FastFlags are limited to Roblox's allowlist.

- At startup, and every few hours while open, it asks GitHub whether a newer version exists. You can turn this off in Settings.
- PieStrap asks once whether it may count you as a user. You can change your answer in Settings. If you agree, it sends an "opened" signal at most once a day to a small Cloudflare server, which only keeps daily and monthly totals. **No user information is collected:** your username, accounts and games are not sent, and your IP address is not saved. The server code is in [`server/usage-count`](server/usage-count).
- Discord status is off by default. When on, PieStrap passes only what you chose to show to the Discord app on your PC. If the game's picture is on, Discord loads it from Roblox's public address.
- Passwords and cookie values are not extracted. A saved account keeps its browser session in its own folder under `%LOCALAPPDATA%\PieStrap\Accounts` until you remove it. To open the app with that account, PieStrap asks Roblox for a one-time sign-in ticket, the same kind the website uses, and passes it to Roblox. The ticket is not saved.
- If you save accounts, PieStrap reads the username from the Roblox app's local settings file to show which account the launch button opens. PieStrap doesn't send it anywhere for this.
- Game names and icons are requested from Roblox using the public place ID. If you save accounts, their usernames are sent to Roblox to get the avatar pictures. You can turn both off in Settings. The address of the picture server is looked up through Google or Cloudflare DNS (DNS-over-HTTPS), so one of them sees that lookup.
- Server history uses Roblox logs and Roblox's public server list. Location lookup is off by default; when on, ipinfo.io receives the server's IP address and flags come from flagcdn.com.
- Showing a server's country before you join is off by default. When on, PieStrap asks Roblox for the server's address through your saved account's session, using a request Roblox doesn't document and identifying it as the Roblox app, then looks up the address on ipinfo.io. Requests are spaced out, but Roblox could still limit an account that uses it a lot.
- Ping is measured by sending small ICMP packets toward the game server. If the server does not answer, the last router on the way is timed instead, so values marked ~ are approximate. Only the country and ping are saved, not the IP address.
- Clips record only the Roblox window and its sound, plus the apps you pick and your microphone if you turn it on. The last seconds stay in memory until you press the shortcut, then the clip is saved in `Videos\PieStrap`. Clips are not uploaded anywhere.
- FPS is read from Windows frame events through the bundled PresentMon.
- Settings, history and logs stay in `%LOCALAPPDATA%\PieStrap`.
- Diagnostic ZIPs are saved in `Documents\PieStrap Reports`. A Roblox log is included only if you select it, and may contain a user ID or server IP.

The full list is in the [privacy policy](PRIVACY.md).

## Code signing policy

PieStrap is not code-signed yet, so Windows may show a warning. The [code signing policy](CODE_SIGNING.md) explains how releases are built, who approves them and how to check a download.

## Build from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The first build also downloads WiX 5.0.2.

```powershell
./build.ps1                         # app and setup wizard, output in dist/
./build.ps1 -FrameworkDependent     # smaller app, needs .NET 10 Desktop Runtime
dotnet test ./tests/PieStrap.Tests/PieStrap.Tests.csproj
```

See [CONTRIBUTING.md](CONTRIBUTING.md) to contribute, and report security issues privately as described in [SECURITY.md](SECURITY.md).

## License

PieStrap is licensed under [GPL-3.0-only](LICENSE). The bundled PresentMon keeps its [MIT license](src/PieStrap/Assets/PresentMon/LICENSE.txt) and Intel copyright notice. Clip recording uses the Vortice and SharpGen libraries under the [MIT license](src/PieStrap/Assets/Vortice/LICENSE.txt). Roblox and its logos belong to their owners.
