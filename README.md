<p align="center">
  <img src="src/PieStrap/Assets/PieStrap-Logo.svg" alt="PieStrap app icon" width="128">
</p>

# PieStrap

**PieStrap** is an independent Windows launcher that downloads, verifies, and starts the official Roblox client. It brings installation, FastFlag settings, recently played experiences, and session tools together in one WPF desktop app.

> PieStrap is not developed, published, or supported by Roblox Corporation. It does not modify the Roblox client, inject code into it, or interfere with anti-cheat systems.

## Screenshots

<p align="center">
  <img src="assets/screenshots/home.png" alt="PieStrap home page" width="49%">
  <img src="assets/screenshots/fastflags.png" alt="PieStrap FastFlags settings" width="49%">
</p>
<p align="center">
  <img src="assets/screenshots/music-overlay.png" alt="PieStrap music overlay with Spotify, Apple Music, SoundCloud, and YouTube Music" width="88%">
</p>

## New in 0.4.1

- **Preferred server region:** choose Europe, Asia, or Americas. If the first server after Roblox starts is outside that region, PieStrap closes Roblox and tries another one, up to 3 times in 2 minutes. This needs server location lookup and activity tracking.
- When switching servers, PieStrap prefers ones you have joined before, then ones with a lower reported ping. The ping is an average for players in that server, not yours.
- Redesigned About page.

## New in 0.4.0

- **Server history:** open **Servers** on a favorite game to see the servers you joined, with country flag, first and last join time, join count, and player count, and rejoin one.
- **Server blocklist:** block a server, and if you land on it again PieStrap closes Roblox and moves you to another public server.
- Redesigned settings page and FastFlag editor, and more complete English translations.
- Favorite game names and icons now refresh at startup, so they follow game updates.
- The built-in per-game FastFlag profiles are no longer added. Unmodified copies are removed.

The blocklist cannot stop Roblox from placing you on a blocked server; PieStrap switches after you connect. It only works while PieStrap is running with activity tracking enabled, does not switch when several clients are open, and depends on Roblox honoring the requested server. History is cleared each time PieStrap starts; blocked servers are kept.

## Features

- Finds the current Roblox version, downloads required packages, verifies them against the manifest's MD5 values, and extracts them to a local version folder.
- Checks GitHub for a newer PieStrap release on startup and opens its release page when you choose **Download**.
- Can register `roblox-player:` and `roblox:` links to open with PieStrap. The previous handler is backed up and restored when PieStrap is unregistered.
- Can optionally allow multiple Roblox clients at once by holding Roblox's single-instance mutex. Roblox does not officially support this; use it at your own risk.
- Manages supported FastFlags through settings cards or an advanced editor, with profiles, search, JSON import/export, and automatic saving.
- Lists recently played experiences from Roblox logs, with options to join, pin favorites, and create desktop shortcuts.
- Shows download progress, the installed version, live game status, and a local session summary. Its playtime page breaks this week's and all-time playtime down by game; data stays on the computer.
- Shows each favorite game's average FPS when activity tracking and the FPS overlay are enabled and samples are available; the FPS line stays hidden otherwise.
- Offers an optional break reminder during Roblox sessions, with 1, 1.5, 2, or 3 hour intervals.
- Displays current physical RAM usage and available memory in the header, with the indicator color changing as free memory gets low.
- Follows Spotify, Apple Music, SoundCloud, or YouTube Music through Windows media sessions. Choose a source from an animated selector with app icons; the selected app can show album-art notifications and an optional playback overlay with controls.
- Adds a PieStrap notification-area menu that changes with Roblox's state. It shows the current experience and live session time while playing, and total play time while Roblox is closed; it also shows FastFlag and memory summaries. The menu closes when you click outside it or press Esc.
- Can show the Roblox server country in this menu when activity tracking and server location lookup are enabled and a location is available.
- Shows a short branded startup animation when PieStrap is opened from the desktop, then transitions into the main window.
- Uses animated transitions when switching app pages, with refreshed app branding and corrected English translations.
- Includes a Discord Rich Presence preview and optional integrations such as an FPS/ping display, server location, and experience names and icons. Some features are off by default.
- Provides a Roblox Studio launch menu beside **Play** and an optional setup choice that opens Roblox's official Studio download page after installation.
- Creates a diagnostic ZIP with the PieStrap version, Windows details, and recent app log. You can choose whether to include the latest Roblox log.

## Installation and use

1. Download and run [PieStrap-Setup.exe](https://github.com/pielus0/PieStrap/releases/latest/download/PieStrap-Setup.exe).
2. To verify the download, get `SHA256SUMS.txt` from the same [release](https://github.com/pielus0/PieStrap/releases/latest), then compare its hash with `Get-FileHash .\PieStrap-Setup.exe -Algorithm SHA256`.
3. Open PieStrap after installation. The protocol registration needed to launch Roblox links from a browser is configured by the installer. If needed, you can also register it with `PieStrap.exe --register`.
4. Click **Play** in PieStrap or launch an experience from the Roblox website. Use the arrow beside **Play** to open Studio or its official download page. The client may need to download its packages the first time.
5. Change settings and FastFlags in the app. Changes are saved locally.

To remove PieStrap's protocol registration, run `PieStrap.exe --unregister`. This restores the previous link handler. Starting the app without arguments opens its main window.

## Requirements

- Windows 10 (build 19041) or later, x64
- Internet access to download Roblox client packages and use online features such as experience information
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build the project

The default `PieStrap.exe` build includes the .NET runtime. The framework-dependent build requires the .NET 10 Desktop Runtime on the target machine.

## Build and test

Open PowerShell in this directory (the repository root):

```powershell
# Single-file app with .NET included, plus the setup wizard
./build.ps1

# Smaller app; .NET 10 Desktop Runtime must be installed on the target machine
./build.ps1 -FrameworkDependent

# Source archive without build output folders
./build.ps1 -SourceZip

# Tests
dotnet test ./tests/PieStrap.Tests/PieStrap.Tests.csproj
```

The default build requires the .NET 10 SDK and downloads WiX Toolset 5.0.2 to a temporary tools folder. Internet access is therefore needed the first time the installer is packaged. `-FrameworkDependent` creates only the app; it does not create the setup wizard.

| Output | Description |
| --- | --- |
| `publish/PieStrap.exe` | Single-file app with the .NET runtime included |
| `dist/PieStrap-Setup.exe` | Windows setup wizard containing the app |
| `dist/SHA256SUMS.txt` | SHA-256 checksum for the setup file |
| `publish-fd/PieStrap.exe` | Smaller app created with `-FrameworkDependent` |
| `dist/PieStrap-src-<version>.zip` | Source archive created with `-SourceZip` |

The `<Version>` field in `src/PieStrap/PieStrap.csproj` is the single source of the app version. If `publish/PieStrap.exe` is running during a build, the new app is written to a folder such as `publish-next`.

The GitHub Actions workflow runs tests on pushes to `main`, pull requests, and manual runs. On Windows, it builds the app and setup wizard and publishes them with the setup checksum in an artifact named `PieStrap`.

## Privacy and security

- On startup, PieStrap requests public release metadata from GitHub to check for app updates; no account details are included in the request.
- Client packages are checked against the MD5 values in the Roblox manifest. ZIP paths are validated to prevent extraction outside the target folder.
- If the WebView2 installer needs to run, its Windows Authenticode signature is checked and must be from Microsoft.
- "Add account" opens an in-app Roblox sign-in window. PieStrap reads the public username to identify the signed-in account; WebView2 keeps that account's browser session in a separate profile under `%LocalAppData%\PieStrap\Accounts` until you remove the account. PieStrap does not extract passwords or cookie values, and does not modify Roblox client files.
- Client packages are downloaded from Roblox infrastructure. When experience names and icons are enabled, only the public place ID is sent to Roblox API endpoints; no session cookie or account information is sent.
- Server location lookup is off by default. If enabled, ipinfo.io is used to estimate location from the server's IP address, and flag images are loaded from flagcdn.com by country code.
- With activity tracking enabled, server IDs are read from Roblox logs and stored locally, and Roblox's public server list is queried for player counts and for another server to join.
- Diagnostic ZIPs are saved under `Documents\PieStrap Reports`; the app log masks the Windows username. The latest Roblox log is included only if you select its checkbox and may contain a user ID or server IP address.
- Per-game playtime and session history are stored locally. Break reminders require notifications to be enabled and are off by default.
- Track details and available album art from the selected music app are read from the local Windows media session and displayed locally by PieStrap.
- The FPS/ping display is off by default. FPS is read from Windows ETW frame events through the bundled PresentMon; no screenshots are taken.
- FastFlags are restricted to Roblox's allowlist. Since Roblox may change the list, compare `FastFlagService.AllowedFlags` with the current list periodically.

## Data locations

App data is stored under the current Windows user's `%LOCALAPPDATA%\PieStrap` folder. Roblox versions are in `Versions`, logs in `logs`, and experience/icon cache in `cache`. Settings, per-game playtime, session history, and FastFlag profiles are stored locally as JSON. WebView2 account profiles are stored separately in `Accounts`. Existing FStrap data is moved there automatically the first time PieStrap starts.

## Contributing and security

See [CONTRIBUTING.md](CONTRIBUTING.md) for development setup and pull request guidelines. Report security issues privately as described in [SECURITY.md](SECURITY.md); do not post vulnerability details in public issues.

## Project structure

```text
src/PieStrap/        WPF desktop app and services
installer/         WiX package and WPF setup wizard
tests/             Automated tests
assets/            App and installer assets
.github/workflows/ CI build and artifact workflow
build.ps1          Local build and packaging script
CONTRIBUTING.md    Contribution and pull request guidelines
SECURITY.md        Private vulnerability reporting policy
CHANGELOG.md       User-facing release history
```

## License and trademarks

PieStrap is licensed under the GNU General Public License v3.0 only (GPL-3.0-only); see [`LICENSE`](LICENSE) for the full terms. The bundled PresentMon component retains its separate MIT license and Intel copyright notice in `src/PieStrap/Assets/PresentMon/LICENSE.txt`. Roblox and its logos are trademarks of their respective owners. PieStrap is an independent project.
