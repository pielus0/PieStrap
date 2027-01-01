<p align="center">
  <img src="src/PieStrap/Assets/PieStrap-Logo.svg" alt="PieStrap app icon" width="120">
</p>

<h1 align="center">PieStrap</h1>

<p align="center">A free Windows launcher for Roblox. Give it your own look, choose which servers you join and save your best moments.</p>

<p align="center">
  <a href="https://github.com/pielus0/PieStrap/releases/latest/download/PieStrap-Setup.exe"><b>Download for Windows</b></a> ·
  <a href="https://piestrap.pages.dev">Website</a> ·
  <a href="CHANGELOG.md">What's new</a> ·
  <a href="https://github.com/pielus0/PieStrap/issues">Report a problem</a>
</p>

<p align="center">
  <img src="assets/screenshots/demo.gif" alt="PieStrap changing designs, picking a server, trimming a clip, editing the Discord status and showing weekly stats" width="100%">
</p>
<p align="center"><sub>All images show sample data.</sub></p>

## Install

1. Download and run [PieStrap-Setup.exe](https://github.com/pielus0/PieStrap/releases/latest/download/PieStrap-Setup.exe). You can try the designs in the setup before anything is installed.
2. Press **Launch Roblox**. If Roblox isn't installed yet, PieStrap downloads the official client.

You need 64-bit Windows 10 (build 19041) or Windows 11. The setup isn't code-signed yet, so Windows may show a warning. See [Is it safe?](#is-it-safe)

## What you can do

### Make it look like yours

<p align="center">
  <img src="assets/screenshots/designs.png" alt="The Karasu, Torii and New Year designs" width="100%">
</p>

- Pick one of ten designs. Six have moving backgrounds.
- Use your own picture, GIF or video as the background. It pauses while you play.
- Change the colors, font, spacing, menu, logo and launch button, and see each change right away.
- Round the window's corners and choose where its buttons go.
- Share your design as a single file.

<p align="center">
  <img src="assets/screenshots/logos.png" alt="The logos of nine designs" width="440">
</p>

### Choose your servers and keep the good moments

<p align="center">
  <img src="assets/screenshots/servers-and-clips.png" alt="The server list with countries and ping, and the clip trimmer" width="100%">
</p>

- **Servers:** see a game's open servers with their country and expected ping, and join the one you want. Block a server and PieStrap moves you if you land on it again.
- **Ping:** find out which countries are fastest for you, measured while you play. Prefer Europe, Asia or the Americas if you like.
- **Clips:** press a shortcut and the last 15, 30 or 60 seconds become a video with sound. Add your microphone or your friends on Discord, then trim the clip without losing quality.

### While you play, and while you don't

- **Settings for each game:** its own FastFlag profile, account, crosshair and screen colors.
- **Stats:** playtime and average FPS per game and per week, and which profile runs best.
- **Discord status:** the game's picture, your own text, and games you'd rather hide.
- **Music overlay:** control Spotify, Apple Music, SoundCloud or YouTube Music on top of the game.
- **In the background:** mute Roblox and lower its FPS while you're in another window. Both go back to normal when you return.
- **Accounts:** save up to five and open Roblox with the one you pick.

There is more: recent games and favorites, desktop shortcuts, a FastFlag editor, a connection test, break reminders, Roblox Studio installation, and backup of your settings to one file. Press <kbd>Ctrl</kbd>+<kbd>F</kbd> in PieStrap to find anything. The app is in English and Turkish.

## Is it safe?

- **Open source.** You can read all of PieStrap's code here. Releases are built by GitHub from that code, and you can [check a download yourself](CODE_SIGNING.md#check-a-download).
- **Scanned.** Each release is checked on VirusTotal and the result is on the [website](https://piestrap.pages.dev/#safe).
- **Private.** No ads or analytics. PieStrap asks once whether it may count you as a user, and sends no user information either way. The [privacy policy](PRIVACY.md) lists everything it connects to.
- **Your password stays yours.** You sign in on Roblox's own page, and saved sessions stay on your computer.

PieStrap isn't made or approved by Roblox. It doesn't inject code into the client or touch its anti-cheat, and FastFlags are limited to Roblox's allowlist. Two optional features can still put your account at risk, and both are off until you turn them on:

- **Mods** (sky, cursor, sounds, fonts) change Roblox's files, which its rules don't allow.
- **Anti-AFK** presses a camera key every 15 minutes so a short break doesn't get you removed. Some games forbid it.

## Good to know

<details>
<summary><b>How server features work, and their limits</b></summary>

- PieStrap has to be running with activity tracking on. Region filtering also needs server location lookup.
- Roblox can still place you on a blocked server. PieStrap switches after you connect, at most 3 times in 2 minutes, and Roblox may ignore the server it asks for.
- Seeing a server's country before you join is off by default. It asks Roblox through your saved account with a request Roblox doesn't document, so heavy use could get the account limited.
- Ping values marked ~ are estimates. If a server doesn't answer, the last router on the way is measured instead.
- The servers you joined are kept for 14 days, and blocked ones until you unblock them. Roblox may have closed an older server by the time you go back.

</details>

<details>
<summary><b>What clips need</b></summary>

- Clips are off by default. Recording needs a graphics card with an H.264 video encoder.
- Only the Roblox window and the sound you chose are recorded. The last seconds stay in memory until you press the shortcut, then the clip is saved in `Videos\PieStrap`.

</details>

<details>
<summary><b>Connection tools for blocked networks (optional)</b></summary>

If Roblox is blocked on your network, the Connection page can start one of these tools. PieStrap doesn't bundle them. Use one at a time. Getting around blocks may carry legal risk where you live, so check your local law.

**GoodbyeDPI.** If you choose to install it, the official [ValdikSS/GoodbyeDPI](https://github.com/ValdikSS/GoodbyeDPI) 0.2.3rc3 release is downloaded, checked against a fixed SHA-256 and installed as a Windows service.

- It needs administrator approval, loads the WinDivert network driver and may trigger antivirus warnings.
- It starts with Windows and affects all internet traffic.
- The presets send your DNS queries to Yandex DNS (77.88.8.8). The Turkey presets come from [GoodbyeDPI-Turkey](https://github.com/cagritaskn/GoodbyeDPI-Turkey).
- No preset gets around every block.
- **Uninstalling PieStrap does not remove the service.** Press **Remove** on the Connection page first.

**Cloudflare WARP.** The official package is downloaded from Cloudflare, checked against a fixed SHA-256 and installed after you accept Cloudflare's terms. Your traffic, or only your DNS queries if you pick that option, then goes through Cloudflare. Remove it from the Windows list of installed apps.

**[SplitWire-Turkey](https://github.com/cagritaskn/SplitWire-Turkey).** A separate app. PieStrap opens its download page, or the app once it is installed. It includes tools that antivirus programs may flag.

**[Zapret](https://github.com/bol-van/zapret-win-bundle).** For advanced users. PieStrap opens its official page and can start or stop a Zapret service you installed. Antivirus programs may block its files.

</details>

<details>
<summary><b>Removing PieStrap</b></summary>

Uninstall it from the Windows list of installed apps. It asks whether to delete your settings too, and gives Roblox links back to Roblox. If you installed GoodbyeDPI through PieStrap, remove it on the Connection page first.

</details>

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The first build also downloads WiX 5.0.2.

```powershell
./build.ps1                         # app and setup, output in publish/ and dist/
./build.ps1 -FrameworkDependent     # smaller app, needs the .NET 10 Desktop Runtime
dotnet test ./tests/PieStrap.Tests/PieStrap.Tests.csproj
```

Ideas, bug reports and pull requests are welcome. Start with [CONTRIBUTING.md](CONTRIBUTING.md), and report security problems as described in [SECURITY.md](SECURITY.md). You can also see [how the interface changed](ui-history/README.md) since the first version.

## Code signing policy

PieStrap is not code-signed yet. The [code signing policy](CODE_SIGNING.md) explains how releases are built and who approves them.

## License

[GPL-3.0-only](LICENSE). FPS is measured with Intel PresentMon ([MIT](src/PieStrap/Assets/PresentMon/LICENSE.txt)), and clips use the Vortice and SharpGen libraries ([MIT](src/PieStrap/Assets/Vortice/LICENSE.txt)). Roblox and its logos belong to their owners. PieStrap is not affiliated with Roblox Corporation.
